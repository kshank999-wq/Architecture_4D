using System.Globalization;
using System.Text;

namespace Architecture4D.Core.Interop.Ifc;

/// <summary>A reference to another instance (#123).</summary>
public readonly record struct StepRef(int Id);
/// <summary>An enumeration value (.METRE.); booleans are .T. and .F.</summary>
public readonly record struct StepEnum(string Value);
/// <summary>A typed value inside a select (IFCLENGTHMEASURE(2.5)).</summary>
public sealed record StepTyped(string Type, object? Value);

/// <summary>One instance of the data section: #id = TYPE(arguments).</summary>
public sealed class StepEntity
{
    public int Id { get; init; }
    public string Type { get; init; } = "";
    /// <summary>The arguments: string, double, StepRef, StepEnum, StepTyped, List&lt;object?&gt;, or null for $ and *.</summary>
    public List<object?> Args { get; init; } = new();
    public override string ToString() => $"#{Id}={Type}";
}

/// <summary>
/// An ISO 10303-21 (STEP physical file) reader, the format every IFC file is written in: a header,
/// then a data section of numbered instances. Strings are decoded (\X2\...\X0\ and '' escapes).
/// Nothing is interpreted here; see <see cref="IfcImport"/>.
/// </summary>
public sealed class StepFile
{
    public Dictionary<int, StepEntity> Entities { get; } = new();
    public string Schema { get; private set; } = "";

    public StepEntity? this[int id] => Entities.TryGetValue(id, out var e) ? e : null;
    public StepEntity? Get(object? arg) => arg is StepRef r ? this[r.Id] : null;
    public IEnumerable<StepEntity> OfType(string type) => Entities.Values.Where(e => e.Type == type);

    public static StepFile Parse(string text)
    {
        var f = new StepFile();
        int i = 0, n = text.Length;
        // the schema, from the header
        int fs = text.IndexOf("FILE_SCHEMA", StringComparison.OrdinalIgnoreCase);
        if (fs >= 0)
        {
            int q1 = text.IndexOf('\'', fs), q2 = q1 >= 0 ? text.IndexOf('\'', q1 + 1) : -1;
            if (q1 >= 0 && q2 > q1) f.Schema = text[(q1 + 1)..q2].ToUpperInvariant();
        }
        int data = text.IndexOf("DATA;", StringComparison.OrdinalIgnoreCase);
        if (data < 0) throw new InvalidDataException("not an IFC file: it has no DATA section");
        i = data + 5;
        while (i < n)
        {
            SkipSpace(text, ref i);
            if (i >= n) break;
            if (text[i] != '#')
            {
                if (string.Compare(text, i, "ENDSEC", 0, 6, StringComparison.OrdinalIgnoreCase) == 0) break;
                i++;
                continue;
            }
            i++;
            int idStart = i;
            while (i < n && char.IsDigit(text[i])) i++;
            int id = int.Parse(text.AsSpan(idStart, i - idStart), CultureInfo.InvariantCulture);
            SkipSpace(text, ref i);
            if (i >= n || text[i] != '=') continue;
            i++;
            SkipSpace(text, ref i);
            int tStart = i;
            while (i < n && (char.IsLetterOrDigit(text[i]) || text[i] == '_')) i++;
            string type = text[tStart..i].ToUpperInvariant();
            SkipSpace(text, ref i);
            if (i >= n || text[i] != '(') continue;
            var args = (List<object?>)ReadValue(text, ref i)!;
            f.Entities[id] = new StepEntity { Id = id, Type = type, Args = args };
            // to the end of the instance
            while (i < n && text[i] != ';') i++;
            i++;
        }
        return f;
    }

    private static void SkipSpace(string s, ref int i)
    {
        while (i < s.Length)
        {
            if (char.IsWhiteSpace(s[i])) { i++; continue; }
            if (s[i] == '/' && i + 1 < s.Length && s[i + 1] == '*')
            {
                int end = s.IndexOf("*/", i + 2, StringComparison.Ordinal);
                i = end < 0 ? s.Length : end + 2;
                continue;
            }
            break;
        }
    }

    private static object? ReadValue(string s, ref int i)
    {
        SkipSpace(s, ref i);
        char c = s[i];
        switch (c)
        {
            case '(':
            {
                i++;
                var list = new List<object?>();
                SkipSpace(s, ref i);
                if (s[i] == ')') { i++; return list; }
                while (true)
                {
                    list.Add(ReadValue(s, ref i));
                    SkipSpace(s, ref i);
                    if (s[i] == ',') { i++; continue; }
                    if (s[i] == ')') { i++; break; }
                    i++; // tolerate junk
                }
                return list;
            }
            case '\'':
            {
                i++;
                var sb = new StringBuilder();
                while (i < s.Length)
                {
                    if (s[i] == '\'')
                    {
                        if (i + 1 < s.Length && s[i + 1] == '\'') { sb.Append('\''); i += 2; continue; }
                        i++;
                        break;
                    }
                    sb.Append(s[i++]);
                }
                return Decode(sb.ToString());
            }
            case '#':
            {
                i++;
                int st = i;
                while (i < s.Length && char.IsDigit(s[i])) i++;
                return new StepRef(int.Parse(s.AsSpan(st, i - st), CultureInfo.InvariantCulture));
            }
            case '$': i++; return null;
            case '*': i++; return null;
            case '.':
            {
                int end = s.IndexOf('.', i + 1);
                var v = s[(i + 1)..end];
                i = end + 1;
                return new StepEnum(v.ToUpperInvariant());
            }
            case '"':
            {
                // binary: kept as text
                int end = s.IndexOf('"', i + 1);
                var v = s[(i + 1)..end];
                i = end + 1;
                return v;
            }
            default:
                if (char.IsLetter(c))
                {
                    int st = i;
                    while (i < s.Length && (char.IsLetterOrDigit(s[i]) || s[i] == '_')) i++;
                    string type = s[st..i].ToUpperInvariant();
                    SkipSpace(s, ref i);
                    var inner = (List<object?>)ReadValue(s, ref i)!;
                    return new StepTyped(type, inner.Count == 1 ? inner[0] : inner);
                }
                {
                    int st = i;
                    while (i < s.Length && (char.IsDigit(s[i]) || s[i] is '-' or '+' or '.' or 'E' or 'e')) i++;
                    return double.TryParse(s.AsSpan(st, i - st), NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : 0.0;
                }
        }
    }

    /// <summary>STEP string escapes: \X2\00E9\X0\ (UTF-16 hex), \X\E9 (ISO 8859-1), \S\ (high half).</summary>
    public static string Decode(string s)
    {
        if (!s.Contains('\\')) return s;
        var sb = new StringBuilder();
        for (int i = 0; i < s.Length; i++)
        {
            if (s[i] != '\\') { sb.Append(s[i]); continue; }
            if (s.AsSpan(i).StartsWith("\\X2\\"))
            {
                int end = s.IndexOf("\\X0\\", i + 4, StringComparison.Ordinal);
                if (end < 0) break;
                var hex = s[(i + 4)..end];
                for (int k = 0; k + 4 <= hex.Length; k += 4) sb.Append((char)Convert.ToInt32(hex.Substring(k, 4), 16));
                i = end + 3;
                continue;
            }
            if (s.AsSpan(i).StartsWith("\\X\\") && i + 5 <= s.Length)
            {
                sb.Append((char)Convert.ToInt32(s.Substring(i + 3, 2), 16));
                i += 4;
                continue;
            }
            if (s.AsSpan(i).StartsWith("\\S\\") && i + 3 < s.Length)
            {
                sb.Append((char)(s[i + 3] + 128));
                i += 3;
                continue;
            }
            if (s.AsSpan(i).StartsWith("\\\\")) { sb.Append('\\'); i++; continue; }
            sb.Append(s[i]);
        }
        return sb.ToString();
    }

    // ------------------------------------------------------------------ argument helpers
    public static double Num(object? a) => a switch
    {
        double d => d,
        StepTyped t => Num(t.Value),
        _ => 0,
    };

    public static double? NumOrNull(object? a) => a switch
    {
        double d => d,
        StepTyped t => NumOrNull(t.Value),
        _ => null,
    };

    public static string? Str(object? a) => a switch
    {
        string s => s,
        StepTyped t => Str(t.Value),
        StepEnum e => e.Value,
        _ => null,
    };

    public static List<object?> List(object? a) => a as List<object?> ?? new List<object?>();
}
