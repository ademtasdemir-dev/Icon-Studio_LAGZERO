namespace IconStudio.Core;

/// <summary>Schaut nach, was in einem Ordner und seinen Unterordnern liegt, und macht daraus ein Motiv.</summary>
public static class Content
{
    /// <summary>Ein kleines Bild im Sammelmotiv: eine Dateisorte, bei Bildern mit echtem Foto.</summary>
    public sealed record Part(SymbolKind Kind, string? Photo);

    public static Motif Collage(IEnumerable<Part> parts)
    {
        var l = parts.Take(3).ToList();
        // Als Text abgelegt, damit zwei gleiche Motive auch als gleich gelten und sich speichern lassen.
        return new Motif(MotifKind.Inhalt, Path: string.Join("\n", l.Select(p => $"{p.Kind}|{p.Photo}")),
            Label: string.Join(", ", l.Select(p => Labels.Name(p.Kind)).Distinct()));
    }

    public static List<Part> Parts(Motif m) => (m.Path ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l =>
    {
        var i = l.IndexOf('|');
        return new Part(Enum.TryParse<SymbolKind>(i < 0 ? l : l[..i], out var k) ? k : SymbolKind.Allgemein, i < 0 || i == l.Length - 1 ? null : l[(i + 1)..]);
    }).ToList();

    static readonly Dictionary<string, SymbolKind> Extensions = Build();

    static Dictionary<string, SymbolKind> Build()
    {
        var d = new Dictionary<string, SymbolKind>(StringComparer.OrdinalIgnoreCase);
        void Add(SymbolKind k, string s) { foreach (var e in s.Split(' ')) d["." + e] = k; }
        Add(SymbolKind.Bilder, "jpg jpeg png gif bmp webp heic tif tiff svg psd raw cr2 nef arw avif");
        Add(SymbolKind.Musik, "mp3 wav flac m4a ogg aac wma opus mid");
        Add(SymbolKind.Videos, "mp4 mkv mov avi wmv webm m4v mpg mpeg");
        Add(SymbolKind.Pdf, "pdf");
        Add(SymbolKind.Word, "doc docx docm dotx odt rtf");
        Add(SymbolKind.Excel, "xls xlsx xlsm ods csv");
        Add(SymbolKind.Praesentation, "ppt pptx pps ppsx odp");
        Add(SymbolKind.Text, "txt md log");
        Add(SymbolKind.Dokumente, "epub mobi one pages");
        Add(SymbolKind.Archiv, "zip rar 7z tar gz iso");
        Add(SymbolKind.Programme, "exe msi msix apk appx");
        Add(SymbolKind.Code, "cs py js ts tsx jsx cpp c h java ps1 bat cmd sh sln csproj json xml yml yaml html css go rs php ino sql ipynb");
        Add(SymbolKind.Bauen, "blend stl step stp obj 3mf fbx dwg dxf f3d");
        return d;
    }

    sealed class Sum { public Dictionary<SymbolKind, int> N { get; } = []; public string? Photo; }

    static void Count(Sum s, List<FileInfo> files)
    {
        foreach (var f in files) if (Extensions.TryGetValue(f.Extension, out var k)) s.N[k] = s.N.GetValueOrDefault(k) + 1;
        s.Photo ??= Suggester.Photos(files, 1).FirstOrDefault()?.Path;
    }

    static List<DirectoryInfo> Dirs(string dir, int max)
    {
        try
        {
            return new DirectoryInfo(dir).EnumerateDirectories("*", new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReparsePoint })
                .Where(d => d.Name[0] != '.' && !SystemGuard.SkipNames.Contains(d.Name)).OrderBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase).Take(max).ToList();
        }
        catch { return []; }
    }

    static Sum Walk(string dir, int depth, ref int budget)
    {
        var s = new Sum();
        var files = Suggester.Files(dir, Math.Min(300, Math.Max(0, budget)));
        budget -= files.Count + 1;
        Count(s, files);
        if (depth > 0)
            foreach (var d in Dirs(dir, 30))
            {
                if (budget <= 0) break;
                var c = Walk(d.FullName, depth - 1, ref budget);
                foreach (var (k, n) in c.N) s.N[k] = s.N.GetValueOrDefault(k) + n;
                s.Photo ??= c.Photo;
            }
        return s;
    }

    /// <returns>Motiv zum Inhalt oder null, wenn nichts Erkennbares drin ist.</returns>
    public static Motif? Describe(string folder)
    {
        var own = new Sum();
        var files = Suggester.Files(folder, 1000);
        Count(own, files);
        // Einzelne Ausreißer (eine Textdatei zwischen hundert Fotos) sollen das Bild nicht verfälschen.
        var total = own.N.Values.Sum();
        var weight = own.N.Where(x => x.Value * 10 >= total).ToDictionary(x => x.Key, x => x.Value);
        var photos = new List<string>();

        var budget = 4000;
        var subs = Dirs(folder, 60);
        var subPhotos = 0;
        foreach (var d in subs)
        {
            if (budget <= 0) break;
            var s = Walk(d.FullName, 3, ref budget);
            if (s.N.Count == 0) continue;
            var top = s.N.MaxBy(x => x.Value).Key;
            weight[top] = weight.GetValueOrDefault(top) + s.N[top];
            if (top == SymbolKind.Bilder && s.Photo != null) { photos.Add(s.Photo); subPhotos++; }
        }
        if (own.Photo != null) photos.Insert(0, own.Photo);
        if (weight.Count == 0) return subs.Count > 0 ? new Motif(MotifKind.Symbol, SymbolKind.Ordner) : null;

        var kinds = weight.OrderByDescending(x => x.Value).ThenBy(x => x.Key).Select(x => x.Key).ToList();
        if (kinds.Count == 1)
        {
            if (kinds[0] != SymbolKind.Bilder || photos.Count == 0) return new Motif(MotifKind.Symbol, kinds[0]);
            return subPhotos > 0 && photos.Count > 1
                ? Collage(photos.Select(p => new Part(SymbolKind.Bilder, p)))
                : new Motif(MotifKind.Foto, Path: photos[0], Label: Path.GetFileName(photos[0]));
        }
        return Collage(kinds.Take(3).Select(k => new Part(k, k == SymbolKind.Bilder ? photos.FirstOrDefault() : null)));
    }
}

public static class Labels
{
    public static string Name(SymbolKind k) => k switch { SymbolKind.Pdf => "PDF", SymbolKind.Praesentation => "PowerPoint", SymbolKind.Bauen => "Bauen", _ => k.ToString() };

    /// <summary>Beschriftung, die ohne Zutun auf dem Icon steht. Blätter wie PDF tragen ihren Namen schon selbst.</summary>
    public static string? For(Motif m) => m.Kind switch
    {
        MotifKind.Foto => "Bilder",
        MotifKind.Inhalt => Content.Parts(m).All(p => p.Kind == SymbolKind.Bilder) ? "Bilder" : null,
        MotifKind.Symbol => m.Symbol switch
        {
            SymbolKind.Pdf or SymbolKind.Word or SymbolKind.Excel or SymbolKind.Praesentation or SymbolKind.Text or SymbolKind.Allgemein => null,
            _ => Name(m.Symbol)
        },
        _ => null
    };
}
