using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using IconStudio.Core;

// Aufruf: IconStudio.Tests <leerer Testordner>            -> alle Prüfungen
//         IconStudio.Tests sheet <testordner> <datei.png> -> Übersicht aller Stile und Motive
//         IconStudio.Tests demo <testordner>              -> neutrale Beispielordner
//         IconStudio.Tests appicon <datei.ico>            -> Programm-Icon
internal static class Program
{
    static int _ok, _bad;
    static void Check(bool ok, string what)
    {
        if (ok) _ok++; else { _bad++; Console.WriteLine("FEHLER  " + what); }
    }

    [STAThread]
    static int Main(string[] a)
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        if (a.Length == 0) { Console.WriteLine("Testordner angeben."); return 2; }
        switch (a[0])
        {
            case "appicon":
                File.WriteAllBytes(a[1], IcoWriter.Build(IconRenderer.IcoSizes.Select(IconRenderer.RenderAppIcon)));
                SavePng(IconRenderer.RenderAppIcon(256), Path.ChangeExtension(a[1], ".png"));
                return 0;
            case "demo": Demo(a[1]); return 0;
            case "sheet": Sheet(a[1], a[2]); return 0;
        }
        var root = Path.Combine(a[0], "Prüfung_" + Guid.NewGuid().ToString("N")[..6]);
        Directory.CreateDirectory(root);
        try
        {
            Names(); IniFormats(); Guard(root); Rendering(root); Suggestions(root); ApplyReset(root); Special(root);
        }
        finally { Wipe(root); }
        Console.WriteLine($"{_ok} bestanden, {_bad} Fehler");
        return _bad == 0 ? 0 : 1;
    }

    // ------------------------------------------------------------ Namen

    static void Names()
    {
        foreach (var (n, k) in new (string, SymbolKind?)[]
        {
            ("Musik", SymbolKind.Musik), ("Meine Downloads", SymbolKind.Downloads), ("Alte Fassung 2", SymbolKind.Archiv), ("Urlaubsvideos", SymbolKind.Videos),
            ("Bau-Dateien", SymbolKind.Bauen), ("Rechnungen_2025", SymbolKind.Dokumente), ("Bilder", SymbolKind.Bilder), ("Gehalt", null), ("xyz", null), ("Haltbar", null)
        }) Check(Suggester.FromName(n) == k, $"Name {n}: {Suggester.FromName(n)}");

        foreach (var (n, book, num) in new (string, bool, string?)[]
        {
            ("Buch 3 - Winter", true, "3"), ("Band_01", true, "1"), ("Tagebuch", true, null), ("Mathe Heft 12", true, "12"), ("Notizbuch 2026", true, null),
            ("Buchhaltung", false, null), ("Teil 4", false, "4"), ("Musikband", true, null), ("Urlaub 2024", false, null)
        }) { Check(Suggester.IsBook(n) == book, "Buch: " + n); Check(Suggester.NumberOf(n) == num, $"Nummer {n}: {Suggester.NumberOf(n)}"); }

        List<InstalledApp> apps = [new("Blender 5.3", "b"), new("OBS Studio", "o"), new("Fotos", "f"), new("Paint", "p"), new("Visual Studio Code", "v"), new("Visual Studio 2022", "w")];
        foreach (var (n, id) in new (string, string?)[] { ("Blender", "b"), ("Blender Projekte", "b"), ("OBS", "o"), ("Fotos", null), ("Paint", "p"), ("Visual Studio Code", "v"), ("Ob", null), ("Kochen", null), ("Malen", null) })
            Check(AppCatalog.Match(n, apps)?.Id == id, $"Programm zu {n}: {AppCatalog.Match(n, apps)?.Id}");
        var real = AppCatalog.Load();
        Check(real.Count > 5, "Programmliste: " + real.Count);
        Check(real.Take(10).All(p => MotifLoader.Load(p.ToMotif())?.Get(256) != null), "Programm-Logos laden");
    }

    static void IniFormats()
    {
        const string t = "[ViewState]\r\nMode=\r\nVid=\r\n[.ShellClassInfo]\r\nLocalizedResourceName=Übung\r\nIconFile=alt.ico\r\nIconIndex=2\r\n[Extra]\r\nA=1\r\n";
        System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);
        foreach (var e in new[] { System.Text.Encoding.Unicode, System.Text.Encoding.UTF8, System.Text.Encoding.GetEncoding(1252), System.Text.Encoding.BigEndianUnicode })
        {
            var i = DesktopIni.Parse([.. e.GetPreamble(), .. e.GetBytes(t)]);
            Check(i.Icon() is ("alt.ico", 2), "ini lesen " + e.WebName);
            i.SetIcon("neu.ico");
            var r = DesktopIni.Parse(i.ToBytes());
            Check(r.Icon() is ("neu.ico", 0) && r.Get("LocalizedResourceName") == "Übung" && r.Get("IconFile") == null, "ini schreiben " + e.WebName);
            Check(System.Text.Encoding.Unicode.GetString(r.ToBytes()).Contains("A=1") && System.Text.Encoding.Unicode.GetString(r.ToBytes()).Contains("[ViewState]"), "ini behält Fremdes " + e.WebName);
        }
        Check(DesktopIni.Parse("[.ShellClassInfo]\nIconResource=C:\\a, b\\x.ico,-5"u8.ToArray()).Icon() is (@"C:\a, b\x.ico", -5), "Komma im Pfad, negativer Index");
        Check(DesktopIni.Parse([]).Icon() == null, "leere ini");
    }

    static void Guard(string root)
    {
        string P(Environment.SpecialFolder f) => Environment.GetFolderPath(f);
        var user = P(Environment.SpecialFolder.UserProfile);
        foreach (var p in new[] { @"C:\", P(Environment.SpecialFolder.Windows), Path.Combine(P(Environment.SpecialFolder.Windows), "System32"), P(Environment.SpecialFolder.ProgramFiles),
            P(Environment.SpecialFolder.ProgramFilesX86), P(Environment.SpecialFolder.CommonApplicationData), user, Path.GetDirectoryName(user)!, Path.Combine(user, "AppData"),
            P(Environment.SpecialFolder.LocalApplicationData), Path.Combine(Path.GetDirectoryName(user)!, "Public"), @"C:\Windows\..\Windows\Temp", "c:/windows/fonts", Path.Combine(root, "gibtsnicht") })
            Check(SystemGuard.Check(p) != null, "Sperre fehlt: " + p);
        Check(SystemGuard.Check(root) == null, "Testordner fälschlich gesperrt");
        Check(SystemGuard.Check(P(Environment.SpecialFolder.MyPictures)) == null, "Bilder fälschlich gesperrt");
        // Verknüpfungspunkt auf einen Systemordner darf die Sperre nicht umgehen.
        var j = Path.Combine(root, "Sprung");
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd", $"/c mklink /J \"{j}\" C:\\Windows\\Temp") { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true })!.WaitForExit();
        Check(Directory.Exists(j) && SystemGuard.Check(j) != null, "Sperre über Verknüpfungspunkt umgangen");
        Directory.Delete(j);

        var tree = Path.Combine(root, "Baum");
        foreach (var s in new[] { @"A\A1\A2", "B", ".git\\x", "node_modules\\y" }) Directory.CreateDirectory(Path.Combine(tree, s));
        Directory.CreateDirectory(Path.Combine(tree, "Versteckt")); File.SetAttributes(Path.Combine(tree, "Versteckt"), FileAttributes.Hidden);
        var subs = SystemGuard.Subfolders(tree, 100).Select(Path.GetFileName).ToArray();
        Check(subs.Order().SequenceEqual(["A", "A1", "A2", "B"]), "Unterordner: " + string.Join(",", subs));
        Check(SystemGuard.Subfolders(tree, 2).Count() == 2, "Obergrenze Unterordner");
    }

    // ------------------------------------------------------------ Zeichnen

    static void Rendering(string root)
    {
        var pics = MakePictures(Path.Combine(root, "Bilder Test"));
        var app = AppCatalog.Load()[0].ToMotif();
        var motifs = Enum.GetValues<SymbolKind>().Select(k => new Motif(MotifKind.Symbol, k))
            .Append(new Motif(MotifKind.Foto, Path: pics.Wide)).Append(new Motif(MotifKind.EigenesBild, Path: pics.Logo)).Append(app)
            .Append(new Motif(MotifKind.Foto, Path: @"C:\fehlt.jpg"))
            .Append(Content.Collage([new(SymbolKind.Bilder, pics.Wide), new(SymbolKind.Pdf, null), new(SymbolKind.Word, null)]))
            .Append(Content.Collage([new(SymbolKind.Bilder, @"C:\fehlt.jpg"), new(SymbolKind.Musik, null)])).ToArray();
        // Das Ordner-Zeichen muss auf jedem Icon an derselben Stelle gleich aussehen.
        foreach (var size in new[] { 16, 32, 48, 256 })
        {
            var badge = Px(IconRenderer.RenderBadge(size));
            foreach (var st in Enum.GetValues<IconStyle>())
                foreach (var m in motifs)
                {
                    var px = Px(IconRenderer.Render(new IconSpec(m, st, Number: size == 48 ? null : "7", Label: "Programme"), size));
                    int diff = 0, solid = 0;
                    for (var i = 0; i < px.Length; i += 4)
                        if (badge[i + 3] == 255) { solid++; if (Math.Abs(px[i] - badge[i]) + Math.Abs(px[i + 1] - badge[i + 1]) + Math.Abs(px[i + 2] - badge[i + 2]) > 6) diff++; }
                    Check(solid > size * size / 20 && diff == 0, $"Ordner-Zeichen {st}/{m.Title}/{size}px weicht ab ({diff} von {solid})");
                }
        }
        var ico = IcoWriter.Build(IconRenderer.IcoSizes.Select(s => IconRenderer.Render(new IconSpec(motifs[0], IconStyle.Comic), s)));
        var dec = BitmapDecoder.Create(new MemoryStream(ico), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        Check(dec.Frames.Select(f => f.PixelWidth).Order().SequenceEqual(IconRenderer.IcoSizes), "ICO-Größen: " + string.Join(",", dec.Frames.Select(f => f.PixelWidth)));
        Check(ico.Length < 500_000, "ICO zu groß: " + ico.Length);

        var up = MotifLoader.LoadPhoto(pics.Rotated)!;
        Check(up.PixelHeight > up.PixelWidth, "EXIF-Drehung");
        File.Delete(pics.Wide);   // Datei darf nach dem Laden nicht gesperrt sein
        Check(!File.Exists(pics.Wide), "Foto gesperrt");
        var broken = Path.Combine(root, "kaputt.jpg"); File.WriteAllText(broken, new string('x', 20000));
        Check(MotifLoader.LoadPhoto(broken) == null, "Kaputtes Bild");
        Check(IconRenderer.Render(new IconSpec(new Motif(MotifKind.Foto, Path: broken), IconStyle.Foto), 64) != null, "Kaputtes Bild zeichnen");
    }

    static byte[] Px(BitmapSource s) { var b = new byte[s.PixelWidth * s.PixelHeight * 4]; s.CopyPixels(b, s.PixelWidth * 4, 0); return b; }

    static void Suggestions(string root)
    {
        var fi = new FolderIcons(Path.Combine(root, "Daten"));
        List<InstalledApp> apps = [new("Blender 5.3", "b")];
        string D(string n, params string[] files)
        {
            var p = Path.Combine(root, "Vorschlag", n); Directory.CreateDirectory(p);
            foreach (var f in files) File.WriteAllBytes(Path.Combine(p, f), new byte[100]);
            return p;
        }
        Suggestion S(string p) => Suggester.Suggest(p, fi.Read(p), apps);
        Check(S(D("Musik")).Spec is { Motif.Symbol: SymbolKind.Musik, Style: IconStyle.Schlicht }, "Vorschlag Musik");
        Check(S(D("Blender")).Spec is { Motif.Kind: MotifKind.Programm, Style: IconStyle.AppLogo }, "Vorschlag Programm");
        Check(S(D("Heft 4")).Spec is { Style: IconStyle.Ringbuch, Number: "4" }, "Vorschlag Heft");
        Check(S(D("Kram", "a.mp4", "b.mp4")).Spec is { Motif.Symbol: SymbolKind.Videos, Label: "Videos" }, "nur Videos");
        Check(S(D("Post", "a.pdf", "b.PDF")).Spec is { Motif: { Kind: MotifKind.Symbol, Symbol: SymbolKind.Pdf }, Label: null }, "nur PDF");
        Check(S(D("Schriftkram", "a.docx")).Spec.Motif.Symbol == SymbolKind.Word, "nur Word");
        var mix = S(D("Papiere", "a.pdf", "b.pdf", "c.docx", "d.xlsx", "e.unbekannt"));
        Check(mix.Spec.Motif.Kind == MotifKind.Inhalt && Content.Parts(mix.Spec.Motif).Select(p => p.Kind).SequenceEqual([SymbolKind.Pdf, SymbolKind.Word, SymbolKind.Excel]), "PDF, Word und Excel gemischt: " + mix.Reason);
        var many = Enumerable.Range(0, 30).Select(i => i + ".mp3").Append("liesmich.txt").ToArray();
        Check(S(D("Sammlung", many)).Spec.Motif is { Kind: MotifKind.Symbol, Symbol: SymbolKind.Musik }, "Ausreißer ignoriert");
        // Unterordner: Bilderordner mit mehreren Bilderordnern zeigt mehrere Fotos, gemischte zeigen je ein Bild pro Sorte
        foreach (var u in new[] { "Berge", "See", "Stadt" }) MakePictures(D(@"Bilder\" + u));
        var pic = S(Path.Combine(root, "Vorschlag", "Bilder"));
        Check(pic.Spec is { Motif.Kind: MotifKind.Inhalt, Label: "Bilder" } && Content.Parts(pic.Spec.Motif) is { Count: 3 } pp && pp.All(p => p.Photo != null) && pp.Distinct().Count() == 3, "Bilderordner mit Unterordnern");
        D(@"Haushalt\Quittungen\2026", "a.pdf"); D(@"Haushalt\Lieder", "a.mp3"); D(@"Haushalt\Leer");
        Check(Content.Parts(S(Path.Combine(root, "Vorschlag", "Haushalt")).Spec.Motif).Select(p => p.Kind).Order().SequenceEqual([SymbolKind.Musik, SymbolKind.Pdf]), "Unterordner über zwei Ebenen");
        D(@"Gerüst\A"); Check(S(Path.Combine(root, "Vorschlag", "Gerüst")).Spec.Motif.Symbol == SymbolKind.Ordner, "nur leere Unterordner");
        Check(S(D("Downloads", "a.pdf", "b.mp3")).Spec.Motif.Symbol == SymbolKind.Downloads, "Downloads nach Namen");
        Check(System.Text.Json.JsonSerializer.Deserialize<IconSpec>(System.Text.Json.JsonSerializer.Serialize(mix.Spec)) == mix.Spec, "Sammelmotiv speichern");
        Check(S(D("Leer")).Spec.Motif is { Kind: MotifKind.Symbol, Symbol: SymbolKind.Allgemein }, "Vorschlag leer");
        var ph = D("Sommer"); MakePictures(ph);
        Check(S(ph).Spec is { Motif.Kind: MotifKind.Foto, Style: IconStyle.Foto, Label: "Bilder" } && S(ph).Photos.Count == 3, "Vorschlag Foto: " + S(ph).Photos.Count);
    }

    // ------------------------------------------------------------ Anwenden und Zurücksetzen

    static string Snapshot(string d) => string.Join("\n", new DirectoryInfo(d).GetFiles("*", SearchOption.TopDirectoryOnly).OrderBy(f => f.Name)
        .Select(f => $"{f.Name}|{f.Attributes & ~FileAttributes.Archive}|{Convert.ToHexString(System.Security.Cryptography.MD5.HashData(File.ReadAllBytes(f.FullName)))}")) + "\n" + (File.GetAttributes(d) & (FileAttributes.ReadOnly | FileAttributes.System));

    static void ApplyReset(string root)
    {
        var fi = new FolderIcons(Path.Combine(root, "Daten"));
        var spec = new IconSpec(new Motif(MotifKind.Symbol, SymbolKind.Musik), IconStyle.Comic);
        var baseIco = IcoWriter.Build([IconRenderer.RenderSymbol(SymbolKind.Archiv, 48), IconRenderer.RenderSymbol(SymbolKind.Archiv, 256)]);

        // Vier Ausgangslagen: ohne alles, eigenes Icon, nur fremde Einträge, Schreibschutz am Ordner
        foreach (var kind in new[] { "Ohne", "Eigenes Icon", "Nur Ansicht", "Schreibschutz", "Umlaut äöü ß 100% & Co" })
        {
            var d = Path.Combine(root, "Anwenden", kind); Directory.CreateDirectory(d);
            File.WriteAllText(Path.Combine(d, "brief.txt"), "hallo");
            var ini = Path.Combine(d, "desktop.ini");
            if (kind == "Eigenes Icon")
            {
                File.WriteAllBytes(Path.Combine(d, "mein.ico"), baseIco); File.SetAttributes(Path.Combine(d, "mein.ico"), FileAttributes.Hidden);
                File.WriteAllText(ini, "[.ShellClassInfo]\r\nIconResource=mein.ico,0\r\nInfoTip=Hallo\r\n"); File.SetAttributes(ini, FileAttributes.Hidden | FileAttributes.System);
                File.SetAttributes(d, File.GetAttributes(d) | FileAttributes.ReadOnly);
            }
            if (kind == "Nur Ansicht") { File.WriteAllText(ini, "[ViewState]\r\nFolderType=Pictures\r\n"); File.SetAttributes(ini, FileAttributes.Hidden); }
            if (kind == "Schreibschutz") File.SetAttributes(d, File.GetAttributes(d) | FileAttributes.ReadOnly);
            var stamp = new DateTime(2024, 5, 6, 7, 8, 9, DateTimeKind.Utc); Directory.SetLastWriteTimeUtc(d, stamp);
            var before = Snapshot(d);
            var st = fi.Read(d);
            Check(st.Existing != null == (kind == "Eigenes Icon") && !st.IsApplied, kind + ": Ausgangslage erkannt");

            fi.Apply(d, spec);
            var own = Directory.GetFiles(d, "iconstudio_*.ico");
            Check(own.Length == 1 && (File.GetAttributes(own[0]) & FileAttributes.Hidden) != 0, kind + ": Icon-Datei");
            Check((File.GetAttributes(ini) & (FileAttributes.Hidden | FileAttributes.System)) == (FileAttributes.Hidden | FileAttributes.System), kind + ": desktop.ini versteckt");
            Check(Path.GetFileName(FolderIcons.ExplorerIconLocation(d)) == Path.GetFileName(own[0]), kind + ": Explorer zeigt " + FolderIcons.ExplorerIconLocation(d));
            Check(Directory.GetLastWriteTimeUtc(d) == stamp, kind + ": Änderungsdatum erhalten");
            Check(fi.Read(d) is { IsApplied: true, Backup.Spec: { } sp } && sp == spec, kind + ": Einstellungen gemerkt");
            if (kind == "Eigenes Icon") Check(DesktopIni.Read(ini).Get("InfoTip") == "Hallo" && fi.Read(d).Existing != null, kind + ": Fremdes bleibt, Original bekannt");

            // Zweites Anwenden: neuer Dateiname, alte Datei weg, Sicherung bleibt das Original
            fi.Apply(d, spec with { Style = IconStyle.Schlicht });
            var own2 = Directory.GetFiles(d, "iconstudio_*.ico");
            Check(own2.Length == 1 && own2[0] != own[0], kind + ": neuer Icon-Dateiname");
            Check(fi.Reset(d), kind + ": Zurücksetzen");
            Check(Snapshot(d) == before, kind + ": nicht exakt wiederhergestellt\n" + before + "\n--\n" + Snapshot(d));
            Check(Directory.GetLastWriteTimeUtc(d) == stamp, kind + ": Änderungsdatum nach Zurücksetzen");
            Check(FolderIcons.ExplorerIconLocation(d)?.Contains("iconstudio_") != true, kind + ": Explorer zeigt altes Icon");
            Check(!fi.Reset(d), kind + ": doppeltes Zurücksetzen");
        }

        // Vorhandenes Icon übernehmen: nur das Ordner-Zeichen kommt dazu
        var e = Path.Combine(root, "Anwenden", "Eigenes Icon");
        var ex = fi.Read(e).Existing!;
        var r = Px(IconRenderer.Render(new IconSpec(ex, IconStyle.Original), 256)); var o = Px(IconRenderer.RenderSymbol(SymbolKind.Archiv, 256));
        var same = 0; for (var y = 0; y < 120; y++) for (var x = 0; x < 256; x++) if (Math.Abs(r[(y * 256 + x) * 4] - o[(y * 256 + x) * 4]) < 4) same++;
        Check(same > 120 * 256 * .99, "Vorhandenes Icon unverändert: " + same);
    }

    static void Special(string root)
    {
        var fi = new FolderIcons(Path.Combine(root, "Daten2"));
        var spec = new IconSpec(new Motif(MotifKind.Symbol, SymbolKind.Bauen), IconStyle.Schlicht);
        string New(string n) { var p = Path.Combine(root, "Spezial", n); Directory.CreateDirectory(p); return p; }

        // Umbenennen nach dem Anwenden
        var a = New("Vorher"); fi.Apply(a, spec); var b = Path.Combine(root, "Spezial", "Nachher"); Directory.Move(a, b);
        Check(fi.Read(b).IsApplied && fi.Reset(b) && Directory.GetFileSystemEntries(b).Length == 0, "Umbenannter Ordner zurücksetzen");

        // Kopierter Ordner: beide getrennt rücksetzbar
        var c = New("Original"); fi.Apply(c, spec); var d = New("Kopie");
        foreach (var f in Directory.GetFiles(c)) File.Copy(f, Path.Combine(d, Path.GetFileName(f)));
        fi.Apply(d, spec with { Style = IconStyle.Comic });
        Check(fi.Read(c).OwnId != fi.Read(d).OwnId, "Kopie bekommt eigene Sicherung");
        Check(fi.Reset(c) && fi.Reset(d) && Directory.GetFileSystemEntries(d).Length == 0 && Directory.GetFileSystemEntries(c).Length == 0, "Original und Kopie zurücksetzen");

        // Sicherung fehlt (anderer PC)
        var g = New("Fremd"); new FolderIcons(Path.Combine(root, "Daten3")).Apply(g, spec);
        Check(fi.Read(g) is { IsApplied: true, Backup: null } && fi.Reset(g) && Directory.GetFileSystemEntries(g).Length == 0, "Ohne Sicherung zurücksetzen");
        new FolderIcons(Path.Combine(root, "Daten3")).Apply(g, spec); fi.Apply(g, spec);
        Check(fi.Reset(g) && Directory.GetFileSystemEntries(g).Length == 0, "Ohne Sicherung neu anwenden und zurücksetzen");

        // Keine Schreibrechte: Fehler, aber nichts Halbes im Ordner
        var h = New("Gesperrt"); var me = Environment.UserDomainName + "\\" + Environment.UserName;
        Acl($"\"{h}\" /deny \"{me}\":(WD,AD)");
        try { fi.Apply(h, spec); Check(false, "Schreibschutz nicht gemeldet"); } catch (UnauthorizedAccessException) { Check(true, ""); }
        Acl($"\"{h}\" /remove:d \"{me}\"");
        Check(Directory.GetFileSystemEntries(h).Length == 0, "Reste nach fehlgeschlagenem Anwenden");
        try { fi.Apply(@"C:\Windows", spec); Check(false, "Systemordner beschrieben"); } catch (InvalidOperationException) { Check(true, ""); }

        // Gelöschtes Original-Icon wird aus der Sicherung zurückgeholt
        var k = New("Icon weg"); File.WriteAllBytes(Path.Combine(k, "m.ico"), IcoWriter.Build([IconRenderer.RenderSymbol(SymbolKind.Bilder, 48)]));
        File.WriteAllText(Path.Combine(k, "desktop.ini"), "[.ShellClassInfo]\r\nIconFile=m.ico\r\nIconIndex=0\r\n");
        fi.Apply(k, new IconSpec(fi.Read(k).Existing!, IconStyle.Original)); File.Delete(Path.Combine(k, "m.ico")); fi.Reset(k);
        Check(File.Exists(Path.Combine(k, "m.ico")) && fi.Read(k).Existing != null, "Original-Icon aus Sicherung");

        // Langer Pfad
        var l = New(new string('L', 90) + "\\" + new string('M', 90)); fi.Apply(l, spec);
        Check(fi.Read(l).IsApplied && fi.Reset(l), "Langer Pfad");
    }

    static void Acl(string args) => System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("icacls", args) { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true })!.WaitForExit();

    // ------------------------------------------------------------ Testmaterial (alles selbst gezeichnet)

    static void SavePng(BitmapSource s, string f) { var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(s)); using var o = File.Create(f); e.Save(o); }

    static (string Wide, string Rotated, string Logo) MakePictures(string dir)
    {
        Directory.CreateDirectory(dir);
        string w = Path.Combine(dir, "Berge.jpg"), r = Path.Combine(dir, "Hochkant.jpg"), l = Path.Combine(dir, "Zeichen.png");
        Jpg(Scene(1600, 1000, 0), w, 1); Jpg(Scene(1500, 1000, 1), r, 6);
        var v = new DrawingVisual();
        using (var dc = v.RenderOpen()) { dc.DrawEllipse(Brushes.DarkOrange, null, new Point(300, 300), 280, 280); dc.DrawEllipse(Brushes.White, null, new Point(300, 300), 120, 120); }
        var t = new RenderTargetBitmap(600, 600, 96, 96, PixelFormats.Pbgra32); t.Render(v); SavePng(t, l);
        return (w, r, l);
    }

    static void Jpg(BitmapSource s, string f, ushort orientation)
    {
        var m = new BitmapMetadata("jpg"); m.SetQuery("/app1/ifd/{ushort=274}", orientation);
        var e = new JpegBitmapEncoder { QualityLevel = 92 }; e.Frames.Add(BitmapFrame.Create(s, null, m, null));
        using var o = File.Create(f); e.Save(o);
    }

    static BitmapSource Scene(int w, int h, int n)
    {
        string[][] sky = [["#F7B267", "#6D9DC5"], ["#5FA8D3", "#CAE9FF"], ["#2B2D5B", "#E27396"], ["#A8DADC", "#F1FAEE"]];
        var rnd = new Random(n + 3);
        var v = new DrawingVisual();
        using (var dc = v.RenderOpen())
        {
            dc.DrawRectangle(new LinearGradientBrush(IconRenderer.C(sky[n % 4][0]), IconRenderer.C(sky[n % 4][1]), 90), null, new Rect(0, 0, w, h));
            dc.DrawEllipse(new SolidColorBrush(IconRenderer.C("#FFF3C4")), null, new Point(w * (.35 + .1 * (n % 3)), h * .32), h * .09, h * .09);
            for (var layer = 0; layer < 4; layer++)
            {
                var g = new StreamGeometry(); var y0 = h * (.48 + layer * .13);
                using (var c = g.Open())
                {
                    c.BeginFigure(new Point(0, h), true, true); double p = rnd.NextDouble() * 9;
                    for (var x = 0; x <= w; x += 8) c.LineTo(new Point(x, y0 - h * (.14 - layer * .025) * (Math.Sin(x / (w * .11) + p) + .5 * Math.Sin(x / (w * .043) + p * 2))), true, false);
                    c.LineTo(new Point(w, h), true, false);
                }
                byte k = (byte)(120 - layer * 26);
                dc.DrawGeometry(new SolidColorBrush(n % 2 == 0 ? Color.FromRgb((byte)(k * .55), (byte)(k * .75), k) : Color.FromRgb((byte)(k * .45), k, (byte)(k * .6))), null, g);
            }
        }
        var t = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32); t.Render(v); return t;
    }

    static void Demo(string root)
    {
        void D(string n, params string[] f) { var p = Path.Combine(root, n); Directory.CreateDirectory(p); foreach (var x in f) File.WriteAllBytes(Path.Combine(p, x), new byte[200]); }
        D("Musik", "Lied 1.mp3", "Lied 2.mp3"); D("Rechnungen", "2026-01.pdf"); D("Videos", "Clip.mp4"); D("Downloads", "Paket.zip"); D("Archiv 2024"); D("Projekte", "main.py"); D("Allerlei");
        D("Notizbuch 2");
        Jpg(Scene(1600, 1000, 2), Path.Combine(root, "Notizbuch 2", "Titel.jpg"), 1);
        foreach (var (n, i) in new[] { ("Wanderung", 1), ("Herbst am See", 0) }) { D(n); Jpg(Scene(1600, 1000, i), Path.Combine(root, n, "Aussicht.jpg"), 1); Jpg(Scene(1200, 1200, i + 2), Path.Combine(root, n, "Abend.jpg"), 1); }
        D("Heft 1"); D("Eigenes Icon"); D("Briefe", "Brief.docx"); D("Unterlagen", "Vertrag.pdf", "Angebot.pdf", "Brief.docx", "Liste.xlsx");
        foreach (var (n, i) in new[] { ("Berge", 1), ("Meer", 0), ("Stadt", 3) }) { D(@"Bilder\" + n); Jpg(Scene(1500, 1100, i + 4), Path.Combine(root, "Bilder", n, "Foto.jpg"), 1); }
        File.WriteAllBytes(Path.Combine(root, "Eigenes Icon", "eigen.ico"), IcoWriter.Build(new[] { 16, 32, 48, 256 }.Select(s => IconRenderer.Rasterize(dc =>
        { dc.DrawEllipse(new SolidColorBrush(IconRenderer.C("#0E7C66")), null, new Point(128, 128), 122, 122); dc.DrawGeometry(Brushes.White, null, Geometry.Parse("M128,46 L198,128 L128,210 L58,128 Z")); }, s))));
        File.WriteAllText(Path.Combine(root, "Eigenes Icon", "desktop.ini"), "[.ShellClassInfo]\r\nIconResource=eigen.ico,0\r\n");
        File.SetAttributes(Path.Combine(root, "Eigenes Icon", "desktop.ini"), FileAttributes.Hidden | FileAttributes.System);
        File.SetAttributes(Path.Combine(root, "Eigenes Icon", "eigen.ico"), FileAttributes.Hidden);
        File.SetAttributes(Path.Combine(root, "Eigenes Icon"), FileAttributes.ReadOnly | FileAttributes.Directory);
        Directory.CreateDirectory(Path.Combine(root, "Projekte", "Bilder", "Icons")); Directory.CreateDirectory(Path.Combine(root, "Projekte", "Tests")); Jpg(Scene(1000, 1000, 5), Path.Combine(root, "Projekte", "Bilder", "Entwurf.jpg"), 1);
    }

    static void Sheet(string root, string file)
    {
        var p = MakePictures(Path.Combine(root, "Bogen"));
        var ms = Enum.GetValues<SymbolKind>().Select(k => new Motif(MotifKind.Symbol, k)).Append(new Motif(MotifKind.Foto, Path: p.Wide)).Append(new Motif(MotifKind.EigenesBild, Path: p.Logo))
            .Append(Content.Collage([new(SymbolKind.Bilder, p.Wide), new(SymbolKind.Pdf, null), new(SymbolKind.Word, null)])).Append(Content.Collage([new(SymbolKind.Pdf, null), new(SymbolKind.Excel, null)]))
            .Append(Content.Collage([new(SymbolKind.Bilder, p.Wide), new(SymbolKind.Bilder, p.Rotated), new(SymbolKind.Bilder, p.Wide)])).ToArray();
        IconSpec Sp(Motif m, IconStyle s) => new(m, s, Label: Labels.For(m));
        var st = new[] { IconStyle.Comic, IconStyle.Foto, IconStyle.Schlicht, IconStyle.AppLogo, IconStyle.Ringbuch };
        var v = new DrawingVisual(); int W = ms.Length * 140, H = st.Length * 140 + 330;
        using (var dc = v.RenderOpen())
        {
            dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, W, H)); dc.DrawRectangle(new SolidColorBrush(IconRenderer.C("#191919")), null, new Rect(W / 2, 0, W / 2, H));
            for (var y = 0; y < st.Length; y++) for (var x = 0; x < ms.Length; x++) dc.DrawImage(IconRenderer.Render(Sp(ms[x], st[y]), 128), new Rect(x * 140 + 6, y * 140 + 6, 128, 128));
            var y2 = st.Length * 140 + 6;
            RenderOptions.SetBitmapScalingMode(v, BitmapScalingMode.NearestNeighbor);
            for (var y = 0; y < st.Length; y++) for (var x = 0; x < ms.Length; x++)
                { dc.DrawImage(IconRenderer.Render(Sp(ms[x], st[y]), 16), new Rect(x * 140 + 6, y2 + y * 64, 48, 48)); dc.DrawImage(IconRenderer.Render(Sp(ms[x], st[y]), 32), new Rect(x * 140 + 64, y2 + y * 64, 64, 64)); }
        }
        var t = new RenderTargetBitmap(W, H, 96, 96, PixelFormats.Pbgra32); t.Render(v); SavePng(t, file);
        Directory.Delete(Path.Combine(root, "Bogen"), true);
    }

    static void Wipe(string d)
    {
        foreach (var f in Directory.GetFileSystemEntries(d, "*", SearchOption.AllDirectories)) try { File.SetAttributes(f, FileAttributes.Normal); } catch { }
        try { Directory.Delete(d, true); } catch (Exception e) { Console.WriteLine("Aufräumen: " + e.Message); }
    }
}
