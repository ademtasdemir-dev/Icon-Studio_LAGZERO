using System.Text.RegularExpressions;

namespace IconStudio.Core;

public sealed record InstalledApp(string Name, string Id)
{
    public Motif ToMotif() => new(MotifKind.Programm, Path: Id, Label: Name);
}

/// <summary>Alle Programme aus dem Startmenü, klassische und Store-Apps.</summary>
public static partial class AppCatalog
{
    [GeneratedRegex(@"\b(uninstall|deinstall\w*|readme|help|hilfe|manual|handbuch|website|webseite|documentation|dokumentation|release notes|lizenz|license|faq|support)\b", RegexOptions.IgnoreCase)]
    private static partial Regex Noise();

    public static List<InstalledApp> Load()
    {
        var list = new List<InstalledApp>();
        try
        {
            var iid = typeof(Native.IShellItem).GUID;
            Native.SHCreateItemFromParsingName("shell:AppsFolder", IntPtr.Zero, ref iid, out var o);
            var bhid = new Guid("94f60519-2850-4924-aa5a-d15e84868039");
            var eid = typeof(Native.IEnumShellItems).GUID;
            ((Native.IShellItem)o).BindToHandler(IntPtr.Zero, ref bhid, ref eid, out var en);
            var e = (Native.IEnumShellItems)en;
            while (e.Next(1, out var it, out var got) == 0 && got == 1 && it != null)
            {
                try
                {
                    var name = Native.DisplayName(it, 0);
                    var id = Native.DisplayName(it, 0x80018001);
                    if (name.Length == 0 || id.Length == 0 || Noise().IsMatch(name)) continue;
                    if (id.StartsWith("http", StringComparison.OrdinalIgnoreCase)) continue;
                    list.Add(new InstalledApp(name, id));
                }
                catch { }
            }
        }
        catch { }
        return list.DistinctBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase)
                   .OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    // Allgemeine Wörter, die zwar App-Namen sind, als Ordnername aber etwas anderes meinen.
    static readonly HashSet<string> Generic = new(StringComparer.OrdinalIgnoreCase)
    {
        "fotos", "photos", "kamera", "camera", "karten", "maps", "uhr", "clock", "rechner", "calculator", "kalender", "calendar",
        "mail", "nachrichten", "news", "wetter", "weather", "musik", "music", "filme", "movies", "editor", "einstellungen", "settings",
        "kontakte", "contacts", "store", "spiele", "games", "home", "start", "tips", "tipps", "notizen", "notes", "projekt", "project",
        "windows", "microsoft", "system", "tools", "video", "videos", "bilder", "dokumente", "downloads", "test", "studio", "neu", "privat", "arbeit"
    };

    static string[] Words(string s) => Regex.Split(s.ToLowerInvariant(), @"[^\p{L}\p{Nd}+#]+").Where(w => w.Length > 0).ToArray();

    /// <summary>Passendes Programm zum Ordnernamen oder null. Lieber kein Treffer als ein falscher.</summary>
    public static InstalledApp? Match(string folder, IReadOnlyList<InstalledApp> apps)
    {
        var f = Words(folder);
        if (f.Length == 0 || (f.Length == 1 && (Generic.Contains(f[0]) || f[0].Length < 3))) return null;
        InstalledApp? best = null;
        var score = 0;
        foreach (var a in apps)
        {
            var w = Words(a.Name);
            if (w.Length == 0) continue;
            var s = 0;
            if (w.SequenceEqual(f)) s = 100;
            else if (string.Concat(w) == string.Concat(f)) s = 95;
            else if (w.Length > f.Length && w.Take(f.Length).SequenceEqual(f)) s = 70 - w.Length;           // "Blender" -> "Blender 5.3"
            else if (Contains(f, Core(w))) s = 50 + Core(w).Length;                                        // "Blender Projekte" -> "Blender 5.3"
            if (s > score) { score = s; best = a; }
        }
        return best;

        static string[] Core(string[] w)
        {
            var c = w.TakeWhile(x => !char.IsDigit(x[0])).ToArray();
            return c.Length == 1 && (c[0].Length < 4 || Generic.Contains(c[0])) ? [] : c;
        }
        static bool Contains(string[] hay, string[] n) => n.Length > 0 && n.Length < hay.Length + 1 &&
            Enumerable.Range(0, hay.Length - n.Length + 1).Any(i => hay.Skip(i).Take(n.Length).SequenceEqual(n));
    }
}
