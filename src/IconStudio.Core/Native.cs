using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace IconStudio.Core;

/// <summary>Echtes Windows-Icon oder Miniaturbild zu einer Datei oder einem Ordner.</summary>
public static class ShellPicture
{
    public static BitmapSource? Load(string path, int size, bool thumbnail) => Native.ShellImage(path, size, thumbnail);
}

internal static class Native
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    internal struct SHFILEINFO
    {
        public IntPtr hIcon; public int iIcon; public uint attr;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string name;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string type;
    }

    [StructLayout(LayoutKind.Sequential)] internal struct SIZE { public int cx, cy; }

    [StructLayout(LayoutKind.Sequential)]
    internal struct BITMAPINFOHEADER
    {
        public int biSize, biWidth, biHeight; public short biPlanes, biBitCount;
        public int biCompression, biSizeImage, biXPels, biYPels, biClrUsed, biClrImportant;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct BITMAP { public int bmType, bmWidth, bmHeight, bmWidthBytes; public short bmPlanes, bmBitsPixel; public IntPtr bmBits; }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    internal static extern IntPtr SHGetFileInfo(string p, uint attr, ref SHFILEINFO i, uint cb, uint flags);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    internal static extern void SHChangeNotify(int e, uint f, string? a, IntPtr b);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
    internal static extern void SHCreateItemFromParsingName(string path, IntPtr bc, ref Guid riid,
        [MarshalAs(UnmanagedType.Interface)] out object item);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    internal static extern uint PrivateExtractIcons(string file, int index, int cx, int cy, IntPtr[] icons, uint[]? ids, uint n, uint flags);
    [DllImport("user32.dll")] internal static extern bool DestroyIcon(IntPtr h);
    [DllImport("gdi32.dll")] internal static extern bool DeleteObject(IntPtr h);
    [DllImport("gdi32.dll")] internal static extern int GetObject(IntPtr h, int cb, out BITMAP b);
    [DllImport("gdi32.dll")] internal static extern int GetDIBits(IntPtr dc, IntPtr bmp, uint start, uint lines, byte[] bits, ref BITMAPINFOHEADER bi, uint usage);
    [DllImport("user32.dll")] internal static extern IntPtr GetDC(IntPtr h);
    [DllImport("user32.dll")] internal static extern int ReleaseDC(IntPtr h, IntPtr dc);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    internal static extern IntPtr CreateFile(string n, uint access, uint share, IntPtr sec, uint disp, uint flags, IntPtr t);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    internal static extern uint GetFinalPathNameByHandle(IntPtr h, StringBuilder sb, uint cch, uint flags);
    [DllImport("kernel32.dll")] internal static extern bool CloseHandle(IntPtr h);

    [ComImport, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IShellItem
    {
        void BindToHandler(IntPtr pbc, ref Guid bhid, ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out object ppv);
        void GetParent(out IShellItem ppsi);
        void GetDisplayName(uint sigdn, out IntPtr name);
        void GetAttributes(uint mask, out uint attribs);
        void Compare(IShellItem psi, uint hint, out int order);
    }

    [ComImport, Guid("70629033-e363-4a28-a567-0db78006e6d7"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IEnumShellItems
    {
        [PreserveSig] int Next(uint celt, out IShellItem? item, out uint fetched);
        void Skip(uint celt);
        void Reset();
        void Clone(out IEnumShellItems e);
    }

    [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IShellItemImageFactory
    {
        [PreserveSig] int GetImage(SIZE size, uint flags, out IntPtr hbm);
    }

    internal static string DisplayName(IShellItem i, uint sigdn)
    {
        i.GetDisplayName(sigdn, out var p);
        try { return Marshal.PtrToStringUni(p) ?? ""; } finally { Marshal.FreeCoTaskMem(p); }
    }

    /// <summary>Bild eines Shell-Objekts (Programm oder Ordner) in der gewünschten Größe.</summary>
    internal static BitmapSource? ShellImage(string parsingName, int size, bool thumbnail = false)
    {
        try
        {
            var iid = typeof(IShellItemImageFactory).GUID;
            SHCreateItemFromParsingName(parsingName, IntPtr.Zero, ref iid, out var o);
            var hr = ((IShellItemImageFactory)o).GetImage(new SIZE { cx = size, cy = size }, thumbnail ? 0u : 4u /* ICONONLY */, out var hbm);
            if (hr != 0 || hbm == IntPtr.Zero) return null;
            try { return FromHBitmap(hbm); } finally { DeleteObject(hbm); }
        }
        catch { return null; }
    }

    static BitmapSource? FromHBitmap(IntPtr hbm)
    {
        if (GetObject(hbm, Marshal.SizeOf<BITMAP>(), out var b) == 0) return null;
        int w = b.bmWidth, h = Math.Abs(b.bmHeight);
        var bi = new BITMAPINFOHEADER { biSize = 40, biWidth = w, biHeight = -h, biPlanes = 1, biBitCount = 32 };
        var px = new byte[w * h * 4];
        var dc = GetDC(IntPtr.Zero);
        try { if (GetDIBits(dc, hbm, 0, (uint)h, px, ref bi, 0) == 0) return null; }
        finally { ReleaseDC(IntPtr.Zero, dc); }
        var hasAlpha = false;
        for (var i = 3; i < px.Length; i += 4) if (px[i] != 0) { hasAlpha = true; break; }
        if (!hasAlpha) for (var i = 3; i < px.Length; i += 4) px[i] = 255;
        var s = BitmapSource.Create(w, h, 96, 96, PixelFormats.Pbgra32, null, px, w * 4);
        s.Freeze();
        return s;
    }

    /// <summary>Holt ein Icon aus .ico, .exe oder .dll; Windows wählt die passendste Größe.</summary>
    internal static BitmapSource? ExtractIcon(string file, int index, int size)
    {
        string? tmp = null;
        try
        {
            if (file.Length > 250)
            {
                tmp = Path.Combine(Path.GetTempPath(), "is_" + Guid.NewGuid().ToString("N") + Path.GetExtension(file));
                File.Copy(file, tmp); File.SetAttributes(tmp, FileAttributes.Normal);
                file = tmp;
            }
            var h = new IntPtr[1];
            var n = PrivateExtractIcons(file, index, size, size, h, null, 1, 0);
            if (n is 0 or uint.MaxValue || h[0] == IntPtr.Zero) return null;
            try
            {
                var s = Imaging.CreateBitmapSourceFromHIcon(h[0], Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                s.Freeze();
                return s;
            }
            finally { DestroyIcon(h[0]); }
        }
        catch { return null; }
        finally { if (tmp != null) try { File.Delete(tmp); } catch { } }
    }

    /// <summary>Echter Pfad hinter Verknüpfungspunkten, Kurznamen und Ersatzlaufwerken.</summary>
    internal static string RealPath(string path)
    {
        var h = CreateFile(path, 0, 7, IntPtr.Zero, 3, 0x02000000, IntPtr.Zero);
        if (h == new IntPtr(-1)) return path;
        try
        {
            var sb = new StringBuilder(1024);
            var n = GetFinalPathNameByHandle(h, sb, 1024, 0);
            if (n == 0 || n >= 1024) return path;
            var s = sb.ToString();
            if (s.StartsWith(@"\\?\UNC\")) return @"\\" + s[8..];
            return s.StartsWith(@"\\?\") ? s[4..] : s;
        }
        finally { CloseHandle(h); }
    }
}
