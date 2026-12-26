using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace IconStudio;

/// <summary>Symbol im Infobereich der Taskleiste, ohne zusätzliche Bibliothek.</summary>
sealed class TrayIcon : IDisposable
{
    const int Callback = 0x8001;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct Data
    {
        public int cbSize; public IntPtr hWnd; public uint uID, uFlags, uCallbackMessage; public IntPtr hIcon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string szTip;
        public uint dwState, dwStateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string szInfo;
        public uint uVersion;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string szInfoTitle;
        public uint dwInfoFlags; public Guid guidItem; public IntPtr hBalloonIcon;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern bool Shell_NotifyIcon(uint m, ref Data d);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern uint ExtractIconEx(string f, int i, IntPtr[]? big, IntPtr[]? small, uint n);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern uint RegisterWindowMessage(string s);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);

    readonly HwndSource _src;
    readonly uint _taskbarCreated = RegisterWindowMessage("TaskbarCreated");
    readonly Action _open, _menu;
    readonly IntPtr _icon;

    public TrayIcon(Action open, Action menu)
    {
        _open = open; _menu = menu;
        _src = new HwndSource(new HwndSourceParameters("IconStudioTray") { Width = 0, Height = 0, WindowStyle = 0 });
        _src.AddHook(Hook);
        var h = new IntPtr[1];
        ExtractIconEx(Environment.ProcessPath!, 0, null, h, 1);
        _icon = h[0];
        Add();
    }

    Data New(uint flags) => new() { cbSize = Marshal.SizeOf<Data>(), hWnd = _src.Handle, uID = 1, uFlags = flags, uCallbackMessage = Callback, hIcon = _icon, szTip = "Icon Studio_LAGZERO", szInfo = "", szInfoTitle = "" };

    void Add() { var d = New(7); Shell_NotifyIcon(0, ref d); }

    public void Tell(string title, string text) { var d = New(0x10); d.szInfoTitle = title; d.szInfo = text; d.dwInfoFlags = 1; Shell_NotifyIcon(1, ref d); }

    IntPtr Hook(IntPtr h, int m, IntPtr w, IntPtr l, ref bool done)
    {
        if (m == _taskbarCreated) Add();      // Explorer wurde neu gestartet
        else if (m == Callback)
        {
            var e = (int)(l.ToInt64() & 0xFFFF);
            if (e == 0x0202) _open();                                          // Linksklick
            else if (e == 0x0205) { SetForegroundWindow(_src.Handle); _menu(); } // Rechtsklick
            done = true;
        }
        return default;
    }

    public void Dispose() { var d = New(0); Shell_NotifyIcon(2, ref d); if (_icon != default) DestroyIcon(_icon); _src.Dispose(); }
}
