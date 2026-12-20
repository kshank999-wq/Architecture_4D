using System.Text;

namespace Architecture4D.Core.Licensing;

/// <summary>
/// Licence keys: whether what somebody typed is a key at all, checked with no network.
///
/// A port of <c>src/lib/license-key.ts</c> in the website repository, which makes the keys. The two
/// must agree character for character, and <c>tests/Architecture4D.CoreTests</c> checks this one
/// against keys the website generated.
///
/// Format: <c>AR4D-XXXXX-XXXXX-XXXXX-XXXXX</c>, from a 29-character alphabet, the last character a
/// check character: a weighted sum mod 29 (prime) that comes to zero. That is what makes ONE wrong
/// character, or two neighbours swapped, always fail — so a key mistyped on a laptop in a site hut
/// with no signal is reported as mistyped at once, not after a thirty-second timeout.
///
/// I L 1 → J, O 0 → Q, U → V and S → 5 are forgiven on the way in: those are the characters people
/// actually confuse reading a key aloud.
/// </summary>
public static class LicenseKey
{
    /// <summary>Prime, and that is load-bearing. See the website's license-key.ts.</summary>
    private const string Alphabet = "23456789ABCDEFGHJKMNPQRTVWXYZ";
    private const int Mod = 29;
    private const int GroupLength = 5;
    private const int BodyLength = 20; // 19 random + 1 check
    private const string Prefix = "AR4D";
    private const int CheckWeight = 1;

    private static readonly Dictionary<char, char> Forgive = new()
    {
        ['I'] = 'J', ['L'] = 'J', ['1'] = 'J',
        ['O'] = 'Q', ['0'] = 'Q',
        ['U'] = 'V',
        ['S'] = '5',
    };

    /// <summary>Is this a key at all? Says nothing about whether it was ever sold.</summary>
    public static bool IsWellFormed(string? key)
    {
        string? body = Normalise(key);
        return body is not null && CheckChar(body[..^1]) == body[^1];
    }

    /// <summary>
    /// The canonical form of what was typed (<c>AR4D-</c> and four dashed groups), or null if it is not
    /// a key. Case, dashes and spaces are ignored; a wrong NUMBER of characters is not guessed at.
    /// </summary>
    public static string? Canonical(string? key)
    {
        string? body = Normalise(key);
        if (body is null) return null;
        var parts = new List<string> { Prefix };
        for (int i = 0; i < body.Length; i += GroupLength) parts.Add(body.Substring(i, GroupLength));
        return string.Join("-", parts);
    }

    private static string? Normalise(string? key)
    {
        var typed = new StringBuilder();
        foreach (char c in (key ?? "").ToUpperInvariant())
            if (!char.IsWhiteSpace(c) && c != '-') typed.Append(c);

        string t = typed.ToString();
        if (t.StartsWith(Prefix, StringComparison.Ordinal)) t = t[Prefix.Length..];

        var body = new StringBuilder(t.Length);
        foreach (char c in t) body.Append(Forgive.TryGetValue(c, out char f) ? f : c);

        if (body.Length != BodyLength) return null;
        foreach (char c in body.ToString())
            if (Alphabet.IndexOf(c) < 0) return null;
        return body.ToString();
    }

    private static char CheckChar(string body)
    {
        int sum = 0;
        for (int i = 0; i < body.Length; i++) sum += Alphabet.IndexOf(body[i]) * (i + 2);
        int c = ((-sum % Mod) + Mod) % Mod * ModInverse(CheckWeight, Mod);
        return Alphabet[c % Mod];
    }

    private static int ModInverse(int a, int p)
    {
        int result = 1;
        int b = ((a % p) + p) % p;
        int exp = p - 2;
        while (exp > 0)
        {
            if ((exp & 1) == 1) result = result * b % p;
            b = b * b % p;
            exp >>= 1;
        }
        return result;
    }
}
