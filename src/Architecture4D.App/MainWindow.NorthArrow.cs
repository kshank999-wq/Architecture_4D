using Architecture4D.App.Views;
using Architecture4D.Core.Preferences;
using Architecture4D.Core.Sheets;

namespace Architecture4D.App;

/// <summary>NORTHARROW: the office's north arrow - one of the six styles Civil Survey 4D offers too - and the company name in its middle.</summary>
public partial class MainWindow
{
    /// <summary>NORTHARROW - the dialog; NORTHARROW style [company name] - set them.</summary>
    private void NorthArrow(string[] args)
    {
        if (args.Length == 0)
        {
            if (new NorthArrowWindow(this).ShowDialog() == true)
            {
                var p = OfficePreferences.Current;
                Log($"North arrow: {NorthArrows.Describe(p.Style)}" + (p.CompanyName.Length > 0 ? $", with {p.CompanyName} in the middle." : "."));
            }
            return;
        }
        if (!Enum.TryParse<NorthArrowStyle>(args[0], true, out var style))
        {
            Log("NORTHARROW: " + string.Join(", ", Enum.GetNames<NorthArrowStyle>()) + ", then the company name.");
            return;
        }
        var prefs = OfficePreferences.Current;
        prefs.NorthArrowStyle = style.ToString();
        if (args.Length > 1) prefs.CompanyName = string.Join(' ', args.Skip(1));
        if (SmokeFolder == null) prefs.Save();
        Log($"North arrow: {NorthArrows.Describe(style)}" + (prefs.CompanyName.Length > 0 ? $", with {prefs.CompanyName} in the middle." : "."));
    }
}
