using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace IconStudio.Core;

public static class IcoWriter
{
    /// <summary>Baut eine .ico-Datei. 256 px als PNG, alles darunter unkomprimiert, damit es jedes Programm lesen kann.</summary>
    public static byte[] Build(IEnumerable<BitmapSource> images)
    {
        var parts = images.Select(i => (Size: i.PixelWidth, Data: i.PixelWidth >= 256 ? Png(i) : Dib(i))).ToList();
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write((short)0); w.Write((short)1); w.Write((short)parts.Count);
        var off = 6 + 16 * parts.Count;
        foreach (var (size, data) in parts)
        {
            var b = (byte)(size >= 256 ? 0 : size);
            w.Write(b); w.Write(b); w.Write((byte)0); w.Write((byte)0);
            w.Write((short)1); w.Write((short)32); w.Write(data.Length); w.Write(off);
            off += data.Length;
        }
        foreach (var (_, data) in parts) w.Write(data);
        return ms.ToArray();
    }

    static byte[] Png(BitmapSource s)
    {
        var e = new PngBitmapEncoder();
        e.Frames.Add(BitmapFrame.Create(s));
        using var ms = new MemoryStream();
        e.Save(ms);
        return ms.ToArray();
    }

    static byte[] Dib(BitmapSource s)
    {
        int n = s.PixelWidth, stride = n * 4, mask = (n + 31) / 32 * 4;
        var px = new byte[stride * n];
        new FormatConvertedBitmap(s, PixelFormats.Bgra32, null, 0).CopyPixels(px, stride, 0);
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write(40); w.Write(n); w.Write(n * 2); w.Write((short)1); w.Write((short)32);
        w.Write(0); w.Write(stride * n + mask * n); w.Write(0); w.Write(0); w.Write(0); w.Write(0);
        for (var y = n - 1; y >= 0; y--) w.Write(px, y * stride, stride);
        for (var y = n - 1; y >= 0; y--)
        {
            var row = new byte[mask];
            for (var x = 0; x < n; x++) if (px[y * stride + x * 4 + 3] == 0) row[x / 8] |= (byte)(0x80 >> (x % 8));
            w.Write(row);
        }
        return ms.ToArray();
    }
}
