using System.Runtime.InteropServices;
using System.Text;

namespace IconStudio.ExplorerPreview;

/// <summary>Windows-Schnittstellen für die Explorer-Vorschau. Nur öffentliche COM- und Win32-Aufrufe, keine Hooks.</summary>
static class ShellInterop
{
    [StructLayout(LayoutKind.Sequential)]
    public struct RECT
    {
        public int Left, Top, Right, Bottom;
        public readonly bool Same(RECT o) => Left == o.Left && Top == o.Top && Right == o.Right && Bottom == o.Bottom;
    }

    [StructLayout(LayoutKind.Sequential)] public struct MONITORINFO { public int cbSize; public RECT rcMonitor, rcWork; public uint dwFlags; }

    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int k);
    [DllImport("user32.dll")] public static extern uint GetDpiForWindow(IntPtr h);
    [DllImport("user32.dll")] public static extern IntPtr MonitorFromWindow(IntPtr h, uint f);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern bool GetMonitorInfo(IntPtr m, ref MONITORINFO i);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindowEx(IntPtr p, IntPtr after, string? cls, string? title);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hgt, uint f);
    [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr h, int i);
    [DllImport("user32.dll")] public static extern int SetWindowLong(IntPtr h, int i, int v);
    [DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(IntPtr h, int a, out RECT r, int cb);
    [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int cb);
    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)] public static extern int StrCmpLogicalW(string a, string b);

    public static string ClassOf(IntPtr h) { var s = new StringBuilder(64); GetClassName(h, s, 64); return s.ToString(); }

    /// <summary>Sichtbarer Fensterrahmen ohne den unsichtbaren Schattenrand.</summary>
    public static bool Frame(IntPtr h, out RECT r) => DwmGetWindowAttribute(h, 9 /* EXTENDED_FRAME_BOUNDS */, out r, 16) == 0;

    // ------------------------------------------------------------ COM

    [ComImport, Guid("6d5140c1-7436-11ce-8034-00aa006009fa"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IServiceProvider { [PreserveSig] int QueryService(ref Guid sid, ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object? o); }

    [ComImport, Guid("000214E2-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IShellBrowser
    {
        [PreserveSig] int GetWindow(out IntPtr h);
        [PreserveSig] int ContextSensitiveHelp(bool b);
        [PreserveSig] int InsertMenusSB(IntPtr m, IntPtr w);
        [PreserveSig] int SetMenuSB(IntPtr m, IntPtr r, IntPtr h);
        [PreserveSig] int RemoveMenusSB(IntPtr m);
        [PreserveSig] int SetStatusTextSB(IntPtr t);
        [PreserveSig] int EnableModelessSB(bool b);
        [PreserveSig] int TranslateAcceleratorSB(IntPtr m, ushort id);
        [PreserveSig] int BrowseObject(IntPtr pidl, uint f);
        [PreserveSig] int GetViewStateStream(uint m, out IntPtr s);
        [PreserveSig] int GetControlWindow(uint id, out IntPtr h);
        [PreserveSig] int SendControlMsg(uint id, uint m, IntPtr w, IntPtr l, out IntPtr r);
        [PreserveSig] int QueryActiveShellView([MarshalAs(UnmanagedType.IUnknown)] out object? v);
    }

    [ComImport, Guid("cde725b0-ccc9-4519-917e-325d72fab4ce"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IFolderView
    {
        [PreserveSig] int GetCurrentViewMode(out uint m);
        [PreserveSig] int SetCurrentViewMode(uint m);
        [PreserveSig] int GetFolder(ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object? o);
        [PreserveSig] int Item(int i, out IntPtr pidl);
        [PreserveSig] int ItemCount(uint f, out int n);
        [PreserveSig] int Items(uint f, ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object? o);
    }

    [ComImport, Guid("b63ea76d-1f85-456f-a19c-48159efa858b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellItemArray
    {
        [PreserveSig] int BindToHandler(IntPtr b, ref Guid h, ref Guid i, out IntPtr o);
        [PreserveSig] int GetPropertyStore(int f, ref Guid i, out IntPtr o);
        [PreserveSig] int GetPropertyDescriptionList(IntPtr k, ref Guid i, out IntPtr o);
        [PreserveSig] int GetAttributes(int f, uint m, out uint a);
        [PreserveSig] int GetCount(out uint n);
        [PreserveSig] int GetItemAt(uint i, out IShellItem? it);
    }

    [ComImport, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellItem
    {
        [PreserveSig] int BindToHandler(IntPtr b, ref Guid h, ref Guid i, out IntPtr o);
        [PreserveSig] int GetParent(out IntPtr p);
        [PreserveSig] int GetDisplayName(uint s, out IntPtr n);
        [PreserveSig] int GetAttributes(uint m, out uint a);
    }

    static Guid _sidTop = new("4C96BE40-915C-11CF-99D3-00AA004AE837"), _iidBrowser = new("000214E2-0000-0000-C000-000000000046"), _iidArray = new("b63ea76d-1f85-456f-a19c-48159efa858b");
    static object? _shell;

    /// <summary>
    /// Browser-Objekt des sichtbaren Tabs. Windows 11 führt jeden Tab als eigenen Eintrag mit demselben Fenster-Handle;
    /// der sichtbare ist das oberste ShellTabWindowClass-Kind. Windows 10 kennt keine Tabs, dort genügt das Fenster.
    /// </summary>
    public static IShellBrowser? ActiveBrowser(IntPtr top, IntPtr tab)
    {
        _shell ??= Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application")!);
        dynamic windows = ((dynamic)_shell!).Windows();
        int n = windows.Count;
        for (var i = 0; i < n; i++)
        {
            object? w = windows.Item(i);
            if (w == null) continue;
            try
            {
                if ((long)((dynamic)w).HWND != top.ToInt64()) continue;
                if (w is not IServiceProvider sp || sp.QueryService(ref _sidTop, ref _iidBrowser, out var o) != 0 || o is not IShellBrowser b) continue;
                if (tab == IntPtr.Zero || (b.GetWindow(out var h) == 0 && h == tab)) return b;
            }
            catch { }
        }
        return null;
    }

    public enum Look { Lost, Nothing, Folder }

    /// <summary>Genau ein markierter echter Ordner? Dann mit Pfad. ZIP-Dateien und Bibliotheken zählen nicht.</summary>
    public static Look Selected(IShellBrowser b, out string? path)
    {
        path = null;
        const uint selection = 1, folder = 0x20000000, stream = 0x00400000, fileSystem = 0x40000000;
        if (b.QueryActiveShellView(out var v) != 0 || v is not IFolderView fv) return Look.Lost;
        try
        {
            if (fv.ItemCount(selection, out var n) != 0 || n != 1) return Look.Nothing;
            if (fv.Items(selection, ref _iidArray, out var o) != 0 || o is not IShellItemArray arr || arr.GetItemAt(0, out var it) != 0 || it == null) return Look.Nothing;
            it.GetAttributes(folder | stream | fileSystem, out var a);
            if ((a & folder) == 0 || (a & stream) != 0 || (a & fileSystem) == 0) return Look.Nothing;
            if (it.GetDisplayName(0x80058000 /* FILESYSPATH */, out var p) != 0) return Look.Nothing;
            try { path = Marshal.PtrToStringUni(p); } finally { Marshal.FreeCoTaskMem(p); }
            return string.IsNullOrEmpty(path) ? Look.Nothing : Look.Folder;
        }
        finally { Marshal.ReleaseComObject(v); }
    }
}
