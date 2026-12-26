namespace IconStudio.Core;

/// <summary>Sperrt Ordner, an denen das Programm nichts zu suchen hat.</summary>
public static class SystemGuard
{
    static string? Env(Environment.SpecialFolder f)
    {
        var p = Environment.GetFolderPath(f);
        return string.IsNullOrEmpty(p) ? null : p.TrimEnd('\\');
    }

    static readonly string[] Trees = new[]
    {
        Env(Environment.SpecialFolder.Windows), Env(Environment.SpecialFolder.ProgramFiles), Env(Environment.SpecialFolder.ProgramFilesX86),
        Environment.GetEnvironmentVariable("ProgramW6432"), Env(Environment.SpecialFolder.CommonApplicationData),
        Env(Environment.SpecialFolder.LocalApplicationData) is { } l ? Path.GetDirectoryName(l) : null
    }.OfType<string>().Select(s => s.TrimEnd('\\')).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

    static readonly string[] RootNames =
    [
        "$Recycle.Bin", "System Volume Information", "Recovery", "Boot", "EFI", "PerfLogs", "$WinREAgent", "$Windows.~BT", "$Windows.~WS",
        "Windows.old", "Config.Msi", "MSOCache", "Documents and Settings", "Dokumente und Einstellungen", "Windows", "Program Files", "Program Files (x86)", "ProgramData"
    ];

    /// <returns>Grund der Sperre oder null, wenn der Ordner erlaubt ist.</returns>
    public static string? Check(string path)
    {
        string full;
        try { full = Path.GetFullPath(path); } catch { return "Kein gültiger Ordnerpfad"; }
        if (!Directory.Exists(full)) return "Ordner nicht gefunden";
        foreach (var p in new[] { full, Native.RealPath(full) }.Distinct(StringComparer.OrdinalIgnoreCase))
            if (CheckOne(p) is { } why) return why;
        return null;
    }

    static string? CheckOne(string full)
    {
        var root = Path.GetPathRoot(full) ?? "";
        var p = full.TrimEnd('\\');
        if (p.Length <= root.TrimEnd('\\').Length) return "Ganzes Laufwerk, gesperrt";

        foreach (var t in Trees)
            if (p.Equals(t, StringComparison.OrdinalIgnoreCase) || p.StartsWith(t + "\\", StringComparison.OrdinalIgnoreCase))
                return "Systemordner, gesperrt";

        var first = p[root.Length..].Split('\\')[0];
        if (RootNames.Contains(first, StringComparer.OrdinalIgnoreCase)) return "Systemordner, gesperrt";

        // Der Benutzerordner selbst und C:\Users bleiben tabu, die eigenen Ordner darin sind erlaubt.
        var user = Env(Environment.SpecialFolder.UserProfile);
        var users = user == null ? null : Path.GetDirectoryName(user);
        if (p.Equals(user, StringComparison.OrdinalIgnoreCase) || p.Equals(users, StringComparison.OrdinalIgnoreCase))
            return "Benutzerordner, gesperrt";
        if (users != null && Path.GetDirectoryName(p) is { } parent && parent.Equals(users, StringComparison.OrdinalIgnoreCase))
            return "Benutzerordner, gesperrt";
        return null;
    }

    internal static readonly HashSet<string> SkipNames = new(StringComparer.OrdinalIgnoreCase)
        { "node_modules", "__pycache__", "$RECYCLE.BIN", "System Volume Information", "bin", "obj", "venv" };

    /// <summary>Alle Unterordner, ohne versteckte, technische und verlinkte Ordner.</summary>
    public static IEnumerable<string> Subfolders(string root, int max, CancellationToken ct = default)
    {
        var stack = new Stack<string>();
        stack.Push(root);
        var n = 0;
        while (stack.Count > 0 && n < max)
        {
            ct.ThrowIfCancellationRequested();
            var dir = stack.Pop();
            List<DirectoryInfo> subs;
            try
            {
                subs = new DirectoryInfo(dir).EnumerateDirectories()
                    .Where(d => (d.Attributes & (FileAttributes.Hidden | FileAttributes.ReparsePoint)) == 0 && d.Name[0] != '.' && !SkipNames.Contains(d.Name))
                    .OrderBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
            }
            catch { continue; }
            foreach (var d in subs)
            {
                if (n >= max) yield break;
                n++;
                yield return d.FullName;
            }
            for (var i = subs.Count - 1; i >= 0; i--) stack.Push(subs[i].FullName);
        }
    }
}
