using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

using Architecture4D.Core.Sheets;
using Architecture4D.Core.Sheets.Shared;
using Point = System.Windows.Point;
using Rect = System.Windows.Rect;
using Size = System.Windows.Size;
using Color = System.Windows.Media.Color;
using SPoint = Architecture4D.Core.Sheets.Shared.Point;
using SRect = Architecture4D.Core.Sheets.Shared.Rect;

namespace Architecture4D.App.Views;

/// <summary>
/// The sheet template library: one file per template in the Sheets library folder, so a template designed
/// once is there for every job, and an office that points everybody's Sheets folder at the same place
/// shares them.
///
/// Each file is an ordinary standards file holding one template and the custom fields it places, so it can
/// also be brought into a job with IMPORTSTANDARDS.
/// </summary>
public static class SheetLibrary
{
    public const string Extension = ".cs4dsheet";

    /// <summary>
    /// Where office templates are kept: Civil Survey 4D's own library folder (Documents\Civil Survey 4D\Library\Sheets),
    /// so both programs share one library (docs/SHARED-FEATURES.md); Architecture 4D's own folder when Civil's is not there.
    /// </summary>
    public static string Folder
    {
        get
        {
            string docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            string civil = Path.Combine(docs, "Civil Survey 4D", "Library", "Sheets");
            return Directory.Exists(civil) ? civil : Path.Combine(docs, "Architecture 4D", "Library", "Sheets");
        }
    }

    private static string Ready(string folder)
    {
        try { Directory.CreateDirectory(folder); return folder; } catch { return ""; }
    }

    /// <summary>Read every template in the folder. Bad files are skipped and named.</summary>
    public static List<string> Load()
    {
        var problems = new List<string>();

        SheetTemplates.Library.Clear();
        SmartFields.Library.Clear();

        string folder = Folder;

        if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder)) return problems;

        foreach (string path in Directory.EnumerateFiles(folder, "*" + Extension).OrderBy(p => p))
        {
            try
            {
                var template = Standards.ReadTemplate(File.ReadAllText(path), out var fields);

                if (template == null) { problems.Add(Path.GetFileName(path) + " holds no template"); continue; }

                template.FromLibrary = true;
                template.OfTheProject = false;

                SheetTemplates.Library.RemoveAll(
                    t => string.Equals(t.Id, template.Id, StringComparison.OrdinalIgnoreCase));
                SheetTemplates.Library.Add(template);

                foreach (var f in fields)
                {
                    SmartFields.Library.RemoveAll(
                        x => string.Equals(x.Key, f.Key, StringComparison.OrdinalIgnoreCase));
                    SmartFields.Library.Add(f);
                }
            }
            catch (Exception e)
            {
                problems.Add($"{Path.GetFileName(path)}: {e.Message}");
            }
        }

        SheetTemplates.Notify();
        return problems;
    }

    /// <summary>Where a template of this id is kept.</summary>
    public static string PathFor(string id)
    {
        string name = string.Concat(id.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
        return Path.Combine(Folder, name + Extension);
    }

    /// <summary>Write a template to the library, replacing one of the same id. Returns where it went.</summary>
    public static string Save(SheetTemplate template)
    {
        string folder = Ready(Folder);

        if (folder.Length == 0)
            throw new IOException($"The Sheets library folder ({Folder}) cannot be reached. " +
                                  "Check that the Documents folder can be written to.");

        string path = PathFor(template.Id);
        File.WriteAllText(path, Standards.WriteTemplate(template));

        var kept = template.Copy();
        kept.FromLibrary = true;
        kept.OfTheProject = false;

        SheetTemplates.Library.RemoveAll(t => string.Equals(t.Id, kept.Id, StringComparison.OrdinalIgnoreCase));
        SheetTemplates.Library.Add(kept);

        foreach (string key in template.Asks)
            if (SmartFields.Project.FirstOrDefault(
                    f => string.Equals(f.Key, key, StringComparison.OrdinalIgnoreCase)) is { } custom &&
                !SmartFields.Standard.Any(f => string.Equals(f.Key, key, StringComparison.OrdinalIgnoreCase)))
            {
                SmartFields.Library.RemoveAll(f => string.Equals(f.Key, key, StringComparison.OrdinalIgnoreCase));
                SmartFields.Library.Add(custom.Copy());
            }

        SheetTemplates.Notify();
        return path;
    }

    /// <summary>Take a template out of the library folder.</summary>
    public static bool Delete(string id)
    {
        string path = PathFor(id);
        bool had = File.Exists(path);

        if (had) File.Delete(path);

        SheetTemplates.Library.RemoveAll(t => string.Equals(t.Id, id, StringComparison.OrdinalIgnoreCase));
        SheetTemplates.Notify();
        return had;
    }
}
