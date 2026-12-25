using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Architecture4D.Core.Units;

namespace Architecture4D.Core.Parameters;

/// <summary>What a parameter holds. Lengths are feet; angles are degrees.</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ParamKind { Length, Angle, Number, Integer, Boolean, Text, Material, Area, Volume }

/// <summary>
/// One parameter of a family, type or system element.
/// A parameter with a <see cref="Formula"/> is computed and cannot be overridden, as in Revit.
/// </summary>
public sealed class ParameterDef
{
    public string Name { get; set; } = "";
    public ParamKind Kind { get; set; } = ParamKind.Length;
    /// <summary>True for a type parameter (shared by every instance of the type), false for instance.</summary>
    public bool IsType { get; set; }
    /// <summary>Default value as typed: <c>3'</c>, <c>36"</c>, <c>true</c>, <c>Oak</c>, <c>2</c>.</summary>
    public string? Default { get; set; }
    public string? Formula { get; set; }
    public string Group { get; set; } = "Dimensions";
    public double? Min { get; set; }
    public double? Max { get; set; }
    public string? Description { get; set; }

    public ParameterDef() { }
    public ParameterDef(string name, ParamKind kind, string? @default = null, bool isType = false,
                        string? formula = null, string group = "Dimensions", double? min = null, double? max = null)
    {
        Name = name; Kind = kind; Default = @default; IsType = isType; Formula = formula; Group = group; Min = min; Max = max;
    }

    /// <summary>Converts a typed or stored value to the parameter's kind.</summary>
    public object Coerce(object? raw)
    {
        switch (Kind)
        {
            case ParamKind.Text:
            case ParamKind.Material:
                return raw switch { null => "", JsonElement je => je.ToString(), _ => raw.ToString() ?? "" };
            case ParamKind.Boolean:
                return raw switch
                {
                    bool b => b,
                    double d => Math.Abs(d) > 1e-12,
                    JsonElement { ValueKind: JsonValueKind.True } => true,
                    JsonElement { ValueKind: JsonValueKind.False } => false,
                    JsonElement je => ParseBool(je.ToString()),
                    string s => ParseBool(s),
                    _ => false,
                };
            default:
                double v = raw switch
                {
                    double d => d,
                    int i => i,
                    long l => l,
                    float f => f,
                    bool b => b ? 1 : 0,
                    JsonElement { ValueKind: JsonValueKind.Number } je => je.GetDouble(),
                    JsonElement je => ParseNumber(je.ToString()),
                    string s => ParseNumber(s),
                    null => 0,
                    _ => throw new FormulaException($"{Name}: '{raw}' is not a number"),
                };
                return Kind == ParamKind.Integer ? Math.Round(v) : v;
        }
    }

    private static bool ParseBool(string s) =>
        s.Trim().ToLowerInvariant() is "true" or "yes" or "1" or "y" or "on";

    private double ParseNumber(string s)
    {
        if (Kind == ParamKind.Length)
        {
            // a stored or default length is unambiguous feet unless it carries units
            if (Length.TryParse(s, UnitSystem.Imperial, out double ft)) return ft;
        }
        else if (double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double d)) return d;
        // anything else is allowed to be a small constant formula: "36\" - 2*1.5\""
        try { return Parameters.Formula.Parse(s).EvaluateNumber(_ => null); }
        catch (FormulaException) { throw new FormulaException($"{Name}: '{s}' is not a {Kind.ToString().ToLowerInvariant()}"); }
    }

    public string Format(object value, UnitSystem units) => Kind switch
    {
        ParamKind.Length => Length.Format(Convert.ToDouble(value, CultureInfo.InvariantCulture), units),
        ParamKind.Angle => Convert.ToDouble(value, CultureInfo.InvariantCulture).ToString("0.##", CultureInfo.InvariantCulture) + "°",
        ParamKind.Area => units == UnitSystem.Metric
            ? (Convert.ToDouble(value) / (Length.FeetPerMetre * Length.FeetPerMetre)).ToString("0.00", CultureInfo.InvariantCulture) + " m²"
            : Convert.ToDouble(value).ToString("0.00", CultureInfo.InvariantCulture) + " SF",
        ParamKind.Volume => units == UnitSystem.Metric
            ? (Convert.ToDouble(value) / Math.Pow(Length.FeetPerMetre, 3)).ToString("0.000", CultureInfo.InvariantCulture) + " m³"
            : Convert.ToDouble(value).ToString("0.00", CultureInfo.InvariantCulture) + " CF",
        ParamKind.Boolean => (bool)value ? "Yes" : "No",
        ParamKind.Integer => Convert.ToDouble(value).ToString("0", CultureInfo.InvariantCulture),
        ParamKind.Number => Convert.ToDouble(value).ToString("0.###", CultureInfo.InvariantCulture),
        _ => value.ToString() ?? "",
    };
}

/// <summary>A problem found while resolving parameters, worded for the user.</summary>
public sealed record ParamIssue(string Parameter, string Message);

/// <summary>The resolved values of a parameter set, with whatever went wrong.</summary>
public sealed class ResolvedParameters
{
    public Dictionary<string, object> Values { get; } = new(StringComparer.OrdinalIgnoreCase);
    public List<ParamIssue> Issues { get; } = new();
    public bool IsValid => Issues.Count == 0;

    public double Num(string name) => Values.TryGetValue(name, out var v)
        ? Formula.ToNumber(v, name)
        : throw new KeyNotFoundException($"no parameter '{name}'");
    public double Num(string name, double fallback) => Values.TryGetValue(name, out var v) ? Formula.ToNumber(v, name) : fallback;
    public bool Flag(string name, bool fallback = false) => Values.TryGetValue(name, out var v) ? Formula.ToBool(v) : fallback;
    public string Text(string name, string fallback = "") => Values.TryGetValue(name, out var v) ? v.ToString() ?? fallback : fallback;
    public object? Get(string name) => Values.TryGetValue(name, out var v) ? v : null;
}

/// <summary>
/// Resolves a family's parameters: instance value over type value over default, then formulas in
/// dependency order. Circular formulas and out-of-range values are reported, never guessed at; any
/// parameter that fails keeps its last good value when one is supplied (CORE-03).
/// </summary>
public static class ParameterResolver
{
    public static ResolvedParameters Resolve(
        IReadOnlyList<ParameterDef> defs,
        IReadOnlyDictionary<string, object?>? typeValues,
        IReadOnlyDictionary<string, object?>? instanceValues,
        ResolvedParameters? lastGood = null,
        IReadOnlyDictionary<string, object>? context = null)
    {
        var r = new ResolvedParameters();
        var byName = defs.ToDictionary(d => d.Name, StringComparer.OrdinalIgnoreCase);
        if (context != null)
            foreach (var (k, v) in context) r.Values[k] = v;

        // 1. plain values
        foreach (var d in defs.Where(d => string.IsNullOrWhiteSpace(d.Formula)))
        {
            object? raw = d.Default;
            if (typeValues != null && typeValues.TryGetValue(d.Name, out var tv) && tv != null) raw = tv;
            if (!d.IsType && instanceValues != null && instanceValues.TryGetValue(d.Name, out var iv) && iv != null) raw = iv;
            try { r.Values[d.Name] = d.Coerce(raw); }
            catch (FormulaException e)
            {
                r.Issues.Add(new ParamIssue(d.Name, e.Message));
                r.Values[d.Name] = lastGood?.Get(d.Name) ?? d.Coerce(d.Default);
            }
        }

        // 2. formulas, in dependency order
        var formulas = new Dictionary<string, Formula>(StringComparer.OrdinalIgnoreCase);
        foreach (var d in defs.Where(d => !string.IsNullOrWhiteSpace(d.Formula)))
        {
            try { formulas[d.Name] = Formula.Parse(d.Formula!); }
            catch (FormulaException e) { r.Issues.Add(new ParamIssue(d.Name, e.Message)); }
        }
        var deps = formulas.ToDictionary(
            kv => kv.Key,
            kv => kv.Value.References().Where(formulas.ContainsKey).ToList(),
            StringComparer.OrdinalIgnoreCase);
        var order = TopologicalOrder(deps, out var cycles);
        foreach (var cyc in cycles)
            foreach (var name in cyc)
                r.Issues.Add(new ParamIssue(name, "circular formula: " + string.Join(" → ", cyc.Append(cyc[0]))));
        var failed = new HashSet<string>(cycles.SelectMany(c => c), StringComparer.OrdinalIgnoreCase);
        failed.UnionWith(defs.Where(d => !string.IsNullOrWhiteSpace(d.Formula) && !formulas.ContainsKey(d.Name)).Select(d => d.Name));

        foreach (var name in order)
        {
            var d = byName[name];
            if (failed.Contains(name)) continue;
            if (deps[name].Any(failed.Contains))
            {
                failed.Add(name);
                r.Issues.Add(new ParamIssue(name, "depends on a parameter that could not be worked out"));
                continue;
            }
            try
            {
                var v = formulas[name].Evaluate(n => r.Values.TryGetValue(n, out var x) ? x : null);
                r.Values[name] = d.Coerce(v);
            }
            catch (FormulaException e)
            {
                failed.Add(name);
                r.Issues.Add(new ParamIssue(name, e.Message));
            }
        }
        foreach (var name in failed)
        {
            var d = byName[name];
            r.Values[name] = lastGood?.Get(name) ?? SafeDefault(d);
        }

        // 3. limits
        foreach (var d in defs)
        {
            if (!r.Values.TryGetValue(d.Name, out var v) || v is not double x) continue;
            if (d.Min is { } lo && x < lo - 1e-9)
                r.Issues.Add(new ParamIssue(d.Name, $"{d.Format(x, UnitSystem.Imperial)} is below the minimum {d.Format(lo, UnitSystem.Imperial)}"));
            if (d.Max is { } hi && x > hi + 1e-9)
                r.Issues.Add(new ParamIssue(d.Name, $"{d.Format(x, UnitSystem.Imperial)} is above the maximum {d.Format(hi, UnitSystem.Imperial)}"));
        }
        return r;
    }

    private static object SafeDefault(ParameterDef d)
    {
        try { return d.Coerce(d.Default); } catch (FormulaException) { return d.Coerce(null); }
    }

    /// <summary>
    /// Kahn's algorithm over name → names it reads. Nodes left over sit on or behind a cycle;
    /// the cycles themselves are extracted so the message can name them.
    /// </summary>
    public static List<string> TopologicalOrder(Dictionary<string, List<string>> deps, out List<List<string>> cycles)
    {
        var indeg = deps.Keys.ToDictionary(k => k, _ => 0, StringComparer.OrdinalIgnoreCase);
        var users = deps.Keys.ToDictionary(k => k, _ => new List<string>(), StringComparer.OrdinalIgnoreCase);
        foreach (var (k, ds) in deps)
            foreach (var d in ds.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (!indeg.ContainsKey(d)) continue;
                indeg[k]++;
                users[d].Add(k);
            }
        var q = new Queue<string>(indeg.Where(kv => kv.Value == 0).Select(kv => kv.Key).OrderBy(s => s, StringComparer.Ordinal));
        var order = new List<string>();
        while (q.Count > 0)
        {
            var n = q.Dequeue();
            order.Add(n);
            foreach (var u in users[n]) if (--indeg[u] == 0) q.Enqueue(u);
        }
        cycles = new List<List<string>>();
        var left = new HashSet<string>(indeg.Where(kv => kv.Value > 0).Select(kv => kv.Key), StringComparer.OrdinalIgnoreCase);
        var reported = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var start in left.OrderBy(s => s, StringComparer.Ordinal))
        {
            if (reported.Contains(start)) continue;
            // walk dependencies inside the leftover set until a node repeats
            var path = new List<string>(); var seen = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var cur = start;
            while (cur != null && !seen.ContainsKey(cur))
            {
                seen[cur] = path.Count; path.Add(cur);
                cur = deps[cur].FirstOrDefault(left.Contains);
            }
            if (cur != null)
            {
                var cyc = path.Skip(seen[cur]).ToList();
                if (!cyc.Any(reported.Contains)) { cycles.Add(cyc); reported.UnionWith(cyc); }
            }
        }
        // nodes merely downstream of a cycle are appended so the caller still visits them (and fails them)
        order.AddRange(left.Where(n => !reported.Contains(n)).OrderBy(s => s, StringComparer.Ordinal));
        return order;
    }
}
