using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows.Media.Imaging;

namespace IconStudio.Core;

/// <summary>Sicherung eines Ordners vor der ersten Änderung.</summary>
public sealed class BackupInfo
{
    public string Id { get; set; } = "";
    public string Folder { get; set; } = "";
    public DateTime Created { get; set; }
    public bool HadIni { get; set; }
    public FileAttributes IniAttributes { get; set; }
    public FileAttributes FolderAttributes { get; set; }
    public string? IconRelative { get; set; }
    public FileAttributes IconAttributes { get; set; }
    public IconSpec? Spec { get; set; }
    public bool Restored { get; set; }
}

public sealed record FolderState(string? OwnId, BackupInfo? Backup, Motif? Existing)
{
    public bool IsApplied => OwnId != null;
}

/// <summary>Setzt Ordner-Icons und macht sie wieder rückgängig.</summary>
public sealed partial class FolderIcons(string dataDir)
{
    [GeneratedRegex(@"^iconstudio_([0-9a-f]{12})_[0-9a-f]{8}\.ico$", RegexOptions.IgnoreCase)]
    private static partial Regex OwnName();

    public string BackupDir { get; } = Path.Combine(dataDir, "Sicherungen");

    public static string DefaultDataDir =>
        Environment.GetEnvironmentVariable("ICONSTUDIO_DATA") is { Length: > 0 } d ? d
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Icon Studio_LAGZERO");

    static string Ini(string folder) => Path.Combine(folder, "desktop.ini");

    // ------------------------------------------------------------ Lesen

    public FolderState Read(string folder)
    {
        (string File, int Index)? icon = null;
        DesktopIni? ini = null;
        try { ini = DesktopIni.Read(Ini(folder)); icon = ini.Icon(); } catch { }
        if (icon == null) return new FolderState(null, null, null);

        var m = OwnName().Match(Path.GetFileName(icon.Value.File));
        if (m.Success)
        {
            var id = m.Groups[1].Value.ToLowerInvariant();
            var b = LoadBackup(id);
            return new FolderState(id, b, b == null ? null : OriginalIcon(b, folder));
        }
        return new FolderState(null, null, Resolve(folder, icon.Value, ini!));
    }

    static Motif? Resolve(string folder, (string File, int Index) icon, DesktopIni ini)
    {
        var f = Environment.ExpandEnvironmentVariables(icon.File);
        if (!Path.IsPathRooted(f)) f = Path.Combine(folder, f);
        if (!File.Exists(f)) return null;
        // Windows-eigene Ordner wie Bilder oder Musik haben ein Standard-Icon; das ist kein eigenes.
        if (ini.Get("LocalizedResourceName") != null && f.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.Windows), StringComparison.OrdinalIgnoreCase)) return null;
        return new Motif(MotifKind.Vorhanden, Path: f, Index: icon.Index, Label: Path.GetFileName(f));
    }

    Motif? OriginalIcon(BackupInfo b, string folder)
    {
        if (!b.HadIni) return null;
        try
        {
            var dir = Path.Combine(BackupDir, b.Id);
            var ini = DesktopIni.Read(Path.Combine(dir, "desktop.ini.bak"));
            if (ini.Icon() is not { } icon) return null;
            // Die gesicherte Kopie ist verlässlicher als die Datei im Ordner.
            var copy = Path.Combine(dir, "original.ico");
            if (b.IconRelative != null && File.Exists(copy)) return new Motif(MotifKind.Vorhanden, Path: copy, Label: Path.GetFileName(b.IconRelative));
            return Resolve(folder, icon, ini);
        }
        catch { return null; }
    }

    BackupInfo? LoadBackup(string id)
    {
        try { return JsonSerializer.Deserialize<BackupInfo>(File.ReadAllText(Path.Combine(BackupDir, id, "info.json"))); }
        catch { return null; }
    }

    void SaveBackup(BackupInfo b)
    {
        var dir = Path.Combine(BackupDir, b.Id);
        Directory.CreateDirectory(dir);
        var tmp = Path.Combine(dir, "info.tmp");
        File.WriteAllText(tmp, JsonSerializer.Serialize(b, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(tmp, Path.Combine(dir, "info.json"), true);
    }

    // ------------------------------------------------------------ Anwenden

    public void Apply(string folder, IconSpec spec) =>
        Apply(folder, spec, IcoWriter.Build(IconRenderer.IcoSizes.Select(s => IconRenderer.Render(spec, s))));

    public void Apply(string folder, IconSpec spec, byte[] ico)
    {
        if (SystemGuard.Check(folder) is { } why) throw new InvalidOperationException(why);
        var ini = Ini(folder);
        var mtime = Directory.GetLastWriteTimeUtc(folder);
        var state = Read(folder);
        var b = state.Backup;
        if (b == null) b = CreateBackup(folder, state.OwnId);
        else if (!Same(b.Folder, folder))
        {
            // Umbenannt oder verschoben: Sicherung wandert mit. Kopiert: eigene Sicherung anlegen.
            if (Directory.Exists(b.Folder) && Read(b.Folder).OwnId == b.Id) b = CloneBackup(b, folder);
            else b.Folder = folder;
        }

        var name = $"iconstudio_{b.Id}_{Random.Shared.NextInt64(0x100000000):x8}.ico";
        var file = Path.Combine(folder, name);
        var oldIni = File.Exists(ini) ? File.ReadAllBytes(ini) : null;
        var oldAttr = oldIni != null ? File.GetAttributes(ini) : default;
        try
        {
            File.WriteAllBytes(file, ico);
            File.SetAttributes(file, FileAttributes.Hidden | FileAttributes.Archive);
            var d = oldIni == null ? DesktopIni.Parse([]) : DesktopIni.Parse(oldIni);
            d.SetIcon(name);
            WriteIni(ini, d.ToBytes(), FileAttributes.Hidden | FileAttributes.System | FileAttributes.Archive);
            var fa = File.GetAttributes(folder);
            if ((fa & FileAttributes.ReadOnly) == 0) File.SetAttributes(folder, fa | FileAttributes.ReadOnly);
        }
        catch
        {
            TryDelete(file);
            try { if (oldIni != null) WriteIni(ini, oldIni, oldAttr); else TryDelete(ini); } catch { }
            throw;
        }
        b.Spec = spec;
        b.Restored = false;
        SaveBackup(b);
        DeleteOwn(folder, name);
        try { Directory.SetLastWriteTimeUtc(folder, mtime); } catch { }
        Refresh(folder);
    }

    BackupInfo CreateBackup(string folder, string? reuseId)
    {
        var b = new BackupInfo { Id = Guid.NewGuid().ToString("N")[..12], Folder = folder, Created = DateTime.Now, FolderAttributes = File.GetAttributes(folder) };
        var dir = Path.Combine(BackupDir, b.Id);
        Directory.CreateDirectory(dir);
        var ini = Ini(folder);
        if (File.Exists(ini))
        {
            var raw = File.ReadAllBytes(ini);
            b.IniAttributes = File.GetAttributes(ini);
            b.HadIni = true;
            var d = DesktopIni.Parse(raw);
            if (reuseId != null)
            {
                // Eigenes Icon ohne Sicherung (z. B. von einem anderen PC): Original ist der Rest ohne Icon-Eintrag.
                d.RemoveIcon();
                raw = d.ToBytes();
                b.HadIni = d.HasContent;
                b.FolderAttributes &= ~FileAttributes.ReadOnly;
            }
            else if (d.Icon() is { } i && Resolve(folder, i, d) is { Path: { } p } && p.StartsWith(folder.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase)
                     && Path.GetExtension(p).Equals(".ico", StringComparison.OrdinalIgnoreCase))
            {
                var copy = Path.Combine(dir, "original.ico");
                File.Copy(p, copy, true);
                File.SetAttributes(copy, FileAttributes.Normal);
                b.IconRelative = Path.GetRelativePath(folder, p);
                b.IconAttributes = File.GetAttributes(p);
            }
            if (b.HadIni) File.WriteAllBytes(Path.Combine(dir, "desktop.ini.bak"), raw);
        }
        SaveBackup(b);
        return b;
    }

    BackupInfo CloneBackup(BackupInfo o, string folder)
    {
        var b = JsonSerializer.Deserialize<BackupInfo>(JsonSerializer.Serialize(o))!;
        b.Id = Guid.NewGuid().ToString("N")[..12];
        b.Folder = folder;
        var dir = Path.Combine(BackupDir, b.Id);
        Directory.CreateDirectory(dir);
        foreach (var f in new[] { "desktop.ini.bak", "original.ico" })
        {
            var s = Path.Combine(BackupDir, o.Id, f);
            if (File.Exists(s)) File.Copy(s, Path.Combine(dir, f), true);
        }
        SaveBackup(b);
        return b;
    }

    // ------------------------------------------------------------ Zurücksetzen

    /// <returns>false, wenn der Ordner kein Icon aus diesem Programm trägt.</returns>
    public bool Reset(string folder)
    {
        if (SystemGuard.Check(folder) is { } why) throw new InvalidOperationException(why);
        var st = Read(folder);
        if (st.OwnId == null) return false;
        var mtime = Directory.GetLastWriteTimeUtc(folder);
        var ini = Ini(folder);
        var b = st.Backup;
        var bak = b == null ? null : Path.Combine(BackupDir, b.Id, "desktop.ini.bak");
        if (b is { HadIni: true } && File.Exists(bak))
        {
            var copy = Path.Combine(BackupDir, b.Id, "original.ico");
            if (b.IconRelative != null && File.Exists(copy))
            {
                var target = Path.Combine(folder, b.IconRelative);
                if (!File.Exists(target))
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                    File.Copy(copy, target);
                    File.SetAttributes(target, b.IconAttributes);
                }
            }
            WriteIni(ini, File.ReadAllBytes(bak!), b.IniAttributes);
        }
        else
        {
            var d = DesktopIni.Read(ini);
            d.RemoveIcon();
            // Ohne Sicherung bleiben fremde Einträge stehen, nur unser Icon verschwindet.
            if (b == null && d.HasContent) WriteIni(ini, d.ToBytes(), FileAttributes.Hidden | FileAttributes.System);
            else { File.SetAttributes(ini, FileAttributes.Normal); File.Delete(ini); }
        }
        const FileAttributes flags = FileAttributes.ReadOnly | FileAttributes.System;
        var want = b?.FolderAttributes ?? default;
        var now = File.GetAttributes(folder);
        var next = (now & ~flags) | (want & flags);
        if (next != now) File.SetAttributes(folder, next);
        DeleteOwn(folder, null);
        if (b != null) { b.Restored = true; SaveBackup(b); }
        try { Directory.SetLastWriteTimeUtc(folder, mtime); } catch { }
        Refresh(folder);
        return true;
    }

    // ------------------------------------------------------------ Helfer

    static bool Same(string a, string b) => a.TrimEnd('\\').Equals(b.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);

    static void WriteIni(string ini, byte[] data, FileAttributes attr)
    {
        if (File.Exists(ini)) File.SetAttributes(ini, FileAttributes.Normal);
        File.WriteAllBytes(ini, data);
        File.SetAttributes(ini, attr == 0 ? FileAttributes.Normal : attr);
    }

    static void TryDelete(string f)
    {
        for (var i = 0; i < 4; i++)
            try
            {
                if (!File.Exists(f)) return;
                File.SetAttributes(f, FileAttributes.Normal);
                File.Delete(f);
                return;
            }
            catch { Thread.Sleep(40); }
    }

    static void DeleteOwn(string folder, string? keep)
    {
        try
        {
            foreach (var f in Directory.GetFiles(folder, "iconstudio_*.ico"))
                if (OwnName().IsMatch(Path.GetFileName(f)) && !Path.GetFileName(f).Equals(keep, StringComparison.OrdinalIgnoreCase)) TryDelete(f);
        }
        catch { }
    }

    /// <summary>Meldet dem Explorer die Änderung an genau diesem Ordner.</summary>
    static void Refresh(string folder)
    {
        const uint path = 0x0005, flush = 0x1000;
        Native.SHChangeNotify(0x00001000, path | flush, folder, IntPtr.Zero);     // Ordnerinhalt
        Native.SHChangeNotify(0x00002000, path | flush, folder, IntPtr.Zero);     // Ordner selbst
        if (Path.GetDirectoryName(folder.TrimEnd('\\')) is { } p) Native.SHChangeNotify(0x00001000, path | flush, p, IntPtr.Zero);
    }

    /// <summary>Einmal am Ende eines Durchgangs: alle Explorer-Fenster und der Desktop zeichnen neu.</summary>
    public static void RefreshAll() => Native.SHChangeNotify(0x08000000, 0, null, IntPtr.Zero);

    /// <summary>Icon, das der Explorer für diesen Ordner gerade benutzt (Dateipfad), oder null beim Standard.</summary>
    public static string? ExplorerIconLocation(string folder)
    {
        var i = new Native.SHFILEINFO();
        Native.SHGetFileInfo(folder, 0, ref i, (uint)Marshal.SizeOf(i), 0x1000);
        return string.IsNullOrEmpty(i.name) ? null : i.name;
    }

    /// <summary>So sieht der Ordner im Explorer im Moment aus.</summary>
    public static BitmapSource? CurrentImage(string folder, int size) => Native.ShellImage(folder, size);
}
