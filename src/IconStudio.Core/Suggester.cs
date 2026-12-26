using System.Text.RegularExpressions;

namespace IconStudio.Core;

public sealed record Suggestion(IconSpec Spec, IReadOnlyList<Motif> Photos, InstalledApp? App, Motif? Existing, string? Number, string Reason, Motif? Content = null);

/// <summary>Schlägt zu jedem Ordner ein passendes Motiv samt Stil vor.</summary>
public static partial class Suggester
{
    [GeneratedRegex(@"(?<![\p{L}])[\p{L}]*(buch|heft|band|comic|roman|notizblock|mitschrift|mitschriften|notebook)(?![\p{L}])|(?<![\p{L}])(book|volume|vol)(?![\p{L}])", RegexOptions.IgnoreCase)]
    private static partial Regex Book();
    [GeneratedRegex(@"(?<![\p{L}])(buch|heft|band|comic|teil|kapitel|book|volume|vol|nr|ausgabe)[\s._\-]*(\d{1,3})(?!\d)", RegexOptions.IgnoreCase)]
    private static partial Regex Numbered();
    [GeneratedRegex(@"(?<!\d)(\d{1,3})(?!\d)")]
    private static partial Regex AnyNumber();

    // Reihenfolge zählt: das erste passende Wort gewinnt. Lange Wörter dürfen auch in Zusammensetzungen stecken.
    static readonly (SymbolKind Kind, string[] Words)[] Keywords =
    [
        (SymbolKind.Archiv, ["archiv", "archive", "alt", "alte", "alter", "altes", "old", "backup", "backups", "sicherung", "sicherungen", "ablage", "papierkorb"]),
        (SymbolKind.Downloads, ["download", "downloads", "heruntergeladen"]),
        (SymbolKind.Musik, ["musik", "music", "songs", "song", "lieder", "audio", "alben", "playlist", "playlists", "podcast", "podcasts", "müzik"]),
        (SymbolKind.Videos, ["video", "videos", "filme", "film", "movies", "serien", "clips", "aufnahmen"]),
        (SymbolKind.Bilder, ["bilder", "bild", "fotos", "foto", "photos", "photo", "pictures", "images", "screenshots", "urlaub", "galerie", "album", "resimler"]),
        (SymbolKind.Bauen, ["bau", "bauen", "build", "builds", "baudateien", "quellcode", "source", "src", "code", "werkzeuge", "werkzeug", "tools", "entwicklung", "werkstatt", "projekte", "projects"]),
        (SymbolKind.Dokumente, ["dokumente", "dokument", "documents", "docs", "unterlagen", "rechnungen", "rechnung", "verträge", "vertrag", "bewerbung", "bewerbungen", "steuer", "steuern", "briefe", "formulare", "schule", "büro", "belege"])
    ];

    public static SymbolKind? FromName(string name)
    {
        var words = Regex.Split(name.ToLowerInvariant(), @"[^\p{L}]+").Where(w => w.Length > 0).ToArray();
        foreach (var (kind, keys) in Keywords)
            if (words.Any(keys.Contains)) return kind;
        foreach (var (kind, keys) in Keywords)
            if (words.Any(w => keys.Any(k => k.Length >= 5 && w.Length > k.Length && w.Contains(k)))) return kind;
        return null;
    }

    public static bool IsBook(string name) => Book().IsMatch(name);

    public static string? NumberOf(string name)
    {
        var m = Numbered().Match(name);
        if (m.Success) return m.Groups[2].Value.TrimStart('0') is { Length: > 0 } n ? n : "0";
        if (!IsBook(name)) return null;
        m = AnyNumber().Match(name);
        return m.Success ? m.Groups[1].Value.TrimStart('0') is { Length: > 0 } k ? k : "0" : null;
    }

    public static Suggestion Suggest(string folder, FolderState state, IReadOnlyList<InstalledApp> apps)
    {
        var name = Path.GetFileName(folder.TrimEnd('\\'));
        var files = Files(folder, 600);
        var photos = Photos(files, 12);
        if (photos.Count == 0) photos = Photos(FirstLevel(folder), 6);
        var app = AppCatalog.Match(name, apps);
        var number = NumberOf(name);
        var book = IsBook(name);
        var content = Content.Describe(folder);

        if (state is { IsApplied: true, Backup.Spec: { } spec })
            return new Suggestion(spec, photos, app, state.Existing, spec.Number ?? number, "Bereits mit Icon Studio gestaltet", content);
        if (state.Existing != null)
            return new Suggestion(new IconSpec(state.Existing, IconStyle.Original, Number: number), photos, app, state.Existing, number, "Hat schon ein eigenes Icon", content);

        var byName = FromName(name);
        Motif motif; IconStyle style; string why;
        if (book)
        {
            motif = photos.FirstOrDefault() ?? new Motif(MotifKind.Symbol, SymbolKind.Dokumente);
            style = IconStyle.Ringbuch; why = "Heft oder Buch erkannt";
        }
        else if (app != null) { motif = app.ToMotif(); style = IconStyle.AppLogo; why = "Programm erkannt"; }
        else if (byName is SymbolKind.Archiv or SymbolKind.Downloads)
        {
            // Hier sagt der Zweck mehr als der bunte Inhalt.
            motif = new Motif(MotifKind.Symbol, byName.Value); style = IconStyle.Schlicht; why = "Am Namen erkannt";
        }
        else if (content is { } c && c != new Motif(MotifKind.Symbol, SymbolKind.Ordner))
        {
            motif = c; style = c.Kind == MotifKind.Foto ? IconStyle.Foto : IconStyle.Schlicht;
            why = c.Kind switch { MotifKind.Inhalt => "Zeigt, was drin ist: " + c.Label, MotifKind.Foto => "Nur Bilder drin", _ => "Drin ist vor allem: " + Labels.Name(c.Symbol) };
        }
        else if (byName is { } k) { motif = new Motif(MotifKind.Symbol, k); style = IconStyle.Schlicht; why = "Am Namen erkannt"; }
        else if (content != null) { motif = content; style = IconStyle.Schlicht; why = "Enthält nur leere Ordner"; }
        else { motif = new Motif(MotifKind.Symbol); style = IconStyle.Schlicht; why = "Noch nichts Erkennbares drin"; }
        return new Suggestion(new IconSpec(motif, style, Number: number, Label: book ? null : Labels.For(motif)), photos, app, null, number, why, content);
    }

    internal static List<FileInfo> Files(string dir, int max)
    {
        try
        {
            return new DirectoryInfo(dir).EnumerateFiles("*", new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.Hidden | FileAttributes.System })
                .Take(max).ToList();
        }
        catch { return []; }
    }

    static List<FileInfo> FirstLevel(string dir)
    {
        try
        {
            return new DirectoryInfo(dir).EnumerateDirectories("*", new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReparsePoint })
                .Take(12).SelectMany(d => Files(d.FullName, 60)).ToList();
        }
        catch { return []; }
    }

    internal static List<Motif> Photos(List<FileInfo> files, int max)
    {
        // Dateien, die nur in der Cloud liegen, nicht anfassen: Das Öffnen würde einen Download auslösen.
        const FileAttributes cloud = (FileAttributes)0x00400000 | (FileAttributes)0x00040000 | FileAttributes.Offline;
        return files.Where(f => MotifLoader.ImageExtensions.Contains(f.Extension.ToLowerInvariant()) && (f.Attributes & cloud) == 0 && f.Length is > 8_000 and < 80_000_000)
            .OrderByDescending(f => Regex.IsMatch(f.Name, @"^(cover|folder|titel|front|vorschau|poster)", RegexOptions.IgnoreCase))
            .ThenBy(f => Regex.IsMatch(f.Name, @"screenshot|bildschirmfoto|thumb", RegexOptions.IgnoreCase))
            .ThenByDescending(f => f.Length)
            .Take(max).Select(f => new Motif(MotifKind.Foto, Path: f.FullName, Label: f.Name)).ToList();
    }
}
