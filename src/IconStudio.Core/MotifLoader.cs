using System.Collections.Concurrent;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace IconStudio.Core;

/// <summary>Geladenes Bild zu einem Motiv. Logos werden eingepasst, Fotos füllen die Fläche.</summary>
public sealed class MotifImage(bool isLogo, Func<int, BitmapSource?> get)
{
    readonly ConcurrentDictionary<int, BitmapSource?> _cache = new();
    public bool IsLogo { get; } = isLogo;
    public BitmapSource? Get(int size) => _cache.GetOrAdd(size, get);
}

public static class MotifLoader
{
    public static readonly string[] ImageExtensions =
        [".jpg", ".jpeg", ".png", ".bmp", ".gif", ".webp", ".tif", ".tiff", ".heic"];

    static readonly ConcurrentDictionary<string, MotifImage?> Cache = new();

    public static void ClearCache() => Cache.Clear();

    public static MotifImage? Load(Motif m)
    {
        if (m.Kind == MotifKind.Symbol || string.IsNullOrEmpty(m.Path)) return null;
        if (Cache.Count > 400) Cache.Clear();
        var stamp = File.Exists(m.Path) ? File.GetLastWriteTimeUtc(m.Path).Ticks : 0;
        return Cache.GetOrAdd($"{m.Kind}|{m.Path}|{m.Index}|{stamp}", _ => LoadCore(m));
    }

    static MotifImage? LoadCore(Motif m)
    {
        if (m.Kind == MotifKind.Programm)
        {
            var big = Native.ShellImage(@"shell:AppsFolder\" + m.Path, 256);
            return big == null ? null : new MotifImage(true, s =>
                s >= 256 ? big : Native.ShellImage(@"shell:AppsFolder\" + m.Path, s) ?? big);
        }
        if (!File.Exists(m.Path)) return null;
        var ext = Path.GetExtension(m.Path).ToLowerInvariant();
        if (m.Kind == MotifKind.Vorhanden || ext is ".ico" or ".exe" or ".dll")
        {
            var big = Native.ExtractIcon(m.Path!, m.Index, 256);
            return big == null ? null : new MotifImage(true, s => Native.ExtractIcon(m.Path!, m.Index, s) ?? big);
        }
        var img = LoadPhoto(m.Path!);
        if (img == null) return null;
        var logo = HasTransparency(img);
        var final = logo ? img : CropSquare(img);
        return new MotifImage(logo, _ => final);
    }

    /// <summary>Lädt verkleinert, dreht nach EXIF und sperrt die Datei nicht.</summary>
    public static BitmapSource? LoadPhoto(string path, int target = 640)
    {
        try
        {
            using var ms = new MemoryStream();
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) fs.CopyTo(ms);
            ms.Position = 0;
            var frame = BitmapDecoder.Create(ms, BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None).Frames[0];
            int w = frame.PixelWidth, h = frame.PixelHeight, angle = 0;
            try
            {
                if (frame.Metadata is BitmapMetadata md && md.ContainsQuery("System.Photo.Orientation"))
                    angle = Convert.ToInt32(md.GetQuery("System.Photo.Orientation")) switch { 3 or 4 => 180, 5 or 6 => 90, 7 or 8 => 270, _ => 0 };
            }
            catch { }
            if (w < 1 || h < 1) return null;
            ms.Position = 0;
            var bi = new BitmapImage();
            bi.BeginInit();
            bi.CacheOption = BitmapCacheOption.OnLoad;
            bi.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            if (Math.Min(w, h) > target) bi.DecodePixelWidth = (int)Math.Ceiling(w * (double)target / Math.Min(w, h));
            bi.StreamSource = ms;
            bi.EndInit();
            bi.Freeze();
            BitmapSource s = angle == 0 ? bi : new TransformedBitmap(bi, new RotateTransform(angle));
            s = new CachedBitmap(new FormatConvertedBitmap(s, PixelFormats.Bgra32, null, 0), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            s.Freeze();
            return s;
        }
        catch { return null; }
    }

    static bool HasTransparency(BitmapSource s)
    {
        var px = new byte[s.PixelWidth * s.PixelHeight * 4];
        s.CopyPixels(px, s.PixelWidth * 4, 0);
        int clear = 0, all = px.Length / 4;
        for (var i = 3; i < px.Length; i += 4) if (px[i] < 200) clear++;
        return clear > all / 50;
    }

    static BitmapSource CropSquare(BitmapSource s)
    {
        int w = s.PixelWidth, h = s.PixelHeight, a = Math.Min(w, h);
        // Bei Hochformat liegt das Wichtige meist etwas über der Mitte.
        var c = new CroppedBitmap(s, new Int32Rect((w - a) / 2, (int)((h - a) * 0.38), a, a));
        var r = new CachedBitmap(c, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        r.Freeze();
        return r;
    }
}
