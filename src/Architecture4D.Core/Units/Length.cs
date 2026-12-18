using System.Globalization;
using System.Text.RegularExpressions;

namespace Architecture4D.Core.Units;

/// <summary>How lengths are shown and typed. The model itself is always in feet (see docs/ARCHITECTURE.md).</summary>
public enum UnitSystem
{
    /// <summary>Feet and fractional inches: 10'-6 1/2".</summary>
    Imperial,
    /// <summary>Millimetres for building dimensions, metres for levels.</summary>
    Metric,
}

/// <summary>
/// Canonical lengths are feet, like Civil Survey 4D (docs/UNITS.md there): one number for a length
/// everywhere inside the program, converted only on the way to the screen and back. That keeps the
/// two programs' coordinates identical without a scale factor in the link.
/// </summary>
public static partial class Length
{
    public const double FeetPerMetre = 3.280839895013123;
    public const double FeetPerInch = 1.0 / 12.0;
    public const double FeetPerMm = FeetPerMetre / 1000.0;

    public static double FromInches(double inches) => inches / 12.0;
    public static double FromMm(double mm) => mm * FeetPerMm;
    public static double FromMetres(double m) => m * FeetPerMetre;
    public static double ToMetres(double feet) => feet / FeetPerMetre;
    public static double ToMm(double feet) => feet / FeetPerMm;
    public static double ToInches(double feet) => feet * 12.0;

    /// <summary>Formats a length for display. Imperial rounds to the nearest 1/<paramref name="denominator"/> inch.</summary>
    public static string Format(double feet, UnitSystem system, int denominator = 16)
    {
        if (system == UnitSystem.Metric)
            return ToMm(feet).ToString("0", CultureInfo.InvariantCulture) + " mm";

        bool neg = feet < 0;
        double totalInches = Math.Round(Math.Abs(feet) * 12.0 * denominator) / denominator;
        int ft = (int)Math.Floor(totalInches / 12.0 + 1e-9);
        double inches = totalInches - ft * 12.0;
        int whole = (int)Math.Floor(inches + 1e-9);
        int num = (int)Math.Round((inches - whole) * denominator);
        int den = denominator;
        while (num > 0 && num % 2 == 0 && den % 2 == 0) { num /= 2; den /= 2; }
        string frac = num > 0 ? $" {num}/{den}" : "";
        string s = ft > 0 ? $"{ft}'-{whole}{frac}\"" : whole == 0 && num > 0 ? $"{num}/{den}\"" : $"{whole}{frac}\"";
        return neg ? "-" + s : s;
    }

    [GeneratedRegex(@"^\s*(?:(?<ft>-?\d+(?:\.\d+)?)\s*'\s*-?\s*)?(?:(?<in>\d+(?:\.\d+)?)?\s*(?:(?<num>\d+)\s*/\s*(?<den>\d+))?\s*""?)?\s*$")]
    private static partial Regex FeetInches();

    /// <summary>
    /// Reads a typed length: 10'-6", 10' 6 1/2", 42", 42in, 3.5ft, 1200mm, 1.2m, 120cm.
    /// A bare number is taken in the project's units (feet for imperial, millimetres for metric).
    /// </summary>
    public static bool TryParse(string text, UnitSystem system, out double feet)
    {
        feet = 0;
        if (string.IsNullOrWhiteSpace(text)) return false;
        var t = text.Trim().ToLowerInvariant();

        var unitMatch = Regex.Match(t, @"^(-?\d+(?:\.\d+)?)\s*(mm|cm|m|in|ft)$");
        if (unitMatch.Success)
        {
            double v = double.Parse(unitMatch.Groups[1].Value, CultureInfo.InvariantCulture);
            feet = unitMatch.Groups[2].Value switch
            {
                "mm" => FromMm(v), "cm" => FromMm(v * 10), "m" => FromMetres(v),
                "in" => FromInches(v), _ => v,
            };
            return true;
        }
        if (double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out double bare))
        {
            feet = system == UnitSystem.Metric ? FromMm(bare) : bare;
            return true;
        }
        if (!t.Contains('\'') && !t.Contains('"')) return false;
        var m = FeetInches().Match(t);
        if (!m.Success) return false;
        double f = m.Groups["ft"].Success ? double.Parse(m.Groups["ft"].Value, CultureInfo.InvariantCulture) : 0;
        double i = m.Groups["in"].Success ? double.Parse(m.Groups["in"].Value, CultureInfo.InvariantCulture) : 0;
        if (m.Groups["num"].Success)
        {
            double den = double.Parse(m.Groups["den"].Value, CultureInfo.InvariantCulture);
            if (den == 0) return false;
            i += double.Parse(m.Groups["num"].Value, CultureInfo.InvariantCulture) / den;
        }
        feet = f < 0 ? f - i / 12.0 : f + i / 12.0;
        return true;
    }
}
