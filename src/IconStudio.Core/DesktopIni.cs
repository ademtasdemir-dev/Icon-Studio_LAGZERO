using System.Text;

namespace IconStudio.Core;

/// <summary>Liest und ändert desktop.ini, ohne fremde Einträge (z. B. Ordnernamen, Ansichten) anzutasten.</summary>
public sealed class DesktopIni
{
    const string Section = "[.ShellClassInfo]";
    static readonly string[] IconKeys = ["IconResource", "IconFile", "IconIndex"];
    readonly List<string> _lines;

    static DesktopIni() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    DesktopIni(List<string> lines) => _lines = lines;

    public static DesktopIni Read(string file)
    {
        if (!File.Exists(file)) return new DesktopIni([]);
        byte[] b;
        using (var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        using (var ms = new MemoryStream()) { fs.CopyTo(ms); b = ms.ToArray(); }
        return Parse(b);
    }

    public static DesktopIni Parse(byte[] b)
    {
        string t;
        if (b.Length >= 2 && b[0] == 0xFF && b[1] == 0xFE) t = Encoding.Unicode.GetString(b, 2, b.Length - 2);
        else if (b.Length >= 2 && b[0] == 0xFE && b[1] == 0xFF) t = Encoding.BigEndianUnicode.GetString(b, 2, b.Length - 2);
        else if (b.Length >= 3 && b[0] == 0xEF && b[1] == 0xBB && b[2] == 0xBF) t = Encoding.UTF8.GetString(b, 3, b.Length - 3);
        else
        {
            try { t = new UTF8Encoding(false, true).GetString(b); }
            catch { t = Encoding.GetEncoding(System.Globalization.CultureInfo.CurrentCulture.TextInfo.ANSICodePage).GetString(b); }
        }
        return new DesktopIni(t.Split('\n').Select(l => l.TrimEnd('\r')).ToList());
    }

    (int Start, int End) Bounds()
    {
        var s = _lines.FindIndex(l => l.Trim().Equals(Section, StringComparison.OrdinalIgnoreCase));
        if (s < 0) return (-1, -1);
        var e = _lines.FindIndex(s + 1, l => l.TrimStart().StartsWith('['));
        return (s, e < 0 ? _lines.Count : e);
    }

    public string? Get(string key)
    {
        var (s, e) = Bounds();
        for (var i = s + 1; s >= 0 && i < e; i++)
        {
            var k = _lines[i].IndexOf('=');
            if (k > 0 && _lines[i][..k].Trim().Equals(key, StringComparison.OrdinalIgnoreCase)) return _lines[i][(k + 1)..].Trim();
        }
        return null;
    }

    /// <summary>Eingetragenes Icon als Datei und Index, so wie es in der Datei steht.</summary>
    public (string File, int Index)? Icon()
    {
        var r = Get("IconResource");
        if (!string.IsNullOrEmpty(r))
        {
            var c = r.LastIndexOf(',');
            if (c > 0 && int.TryParse(r[(c + 1)..].Trim(), out var ix)) return (r[..c].Trim().Trim('"'), ix);
            return (r.Trim('"'), 0);
        }
        var f = Get("IconFile");
        if (string.IsNullOrEmpty(f)) return null;
        _ = int.TryParse(Get("IconIndex"), out var i);
        return (f.Trim('"'), i);
    }

    public void RemoveIcon()
    {
        var (s, e) = Bounds();
        if (s < 0) return;
        for (var i = e - 1; i > s; i--)
        {
            var k = _lines[i].IndexOf('=');
            if (k > 0 && IconKeys.Contains(_lines[i][..k].Trim(), StringComparer.OrdinalIgnoreCase)) _lines.RemoveAt(i);
        }
    }

    public void SetIcon(string file)
    {
        RemoveIcon();
        var (s, _) = Bounds();
        if (s < 0) { _lines.Insert(0, Section); s = 0; }
        _lines.Insert(s + 1, $"IconResource={file},0");
    }

    /// <summary>Enthält die Datei außer leeren Abschnitten noch irgendetwas?</summary>
    public bool HasContent => _lines.Any(l => l.Contains('='));

    public byte[] ToBytes()
    {
        var t = string.Join("\r\n", _lines).TrimEnd('\r', '\n') + "\r\n";
        return [0xFF, 0xFE, .. Encoding.Unicode.GetBytes(t)];
    }
}
