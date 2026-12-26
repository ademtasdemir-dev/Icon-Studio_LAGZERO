using System.Runtime.InteropServices;
using static IconStudio.ExplorerPreview.ShellInterop;

namespace IconStudio.ExplorerPreview;

/// <summary>Wo das Panel stehen soll und welchen Ordner es zeigt. Folder == null heißt ausblenden.</summary>
readonly record struct Target(IntPtr Explorer, string? Folder, RECT Frame);

/// <summary>
/// Beobachtet das Explorer-Fenster im Vordergrund in einem eigenen Thread.
/// Bewusst ohne System-Hooks: Ist kein Explorer vorn, bleibt es bei einer einzigen billigen Abfrage alle 250 ms.
/// </summary>
sealed class ExplorerWatcher : IDisposable
{
    readonly Action<Target> _changed;
    readonly CancellationTokenSource _stop = new();
    /// <summary>Handle des Panels: Klicks darin zählen weiter als „Explorer ist vorn“.</summary>
    public IntPtr Panel;

    public ExplorerWatcher(Action<Target> changed)
    {
        _changed = changed;
        var t = new Thread(Loop) { IsBackground = true, Name = "Explorer-Vorschau", Priority = ThreadPriority.BelowNormal };
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
    }

    public void Dispose() => _stop.Cancel();

    void Loop()
    {
        IntPtr top = default, tab = default;
        IShellBrowser? browser = null;
        RECT last = default;
        string? folder = null, shown = null;
        long nextLook = 0;
        var token = _stop.Token;

        void Hide() { if (shown != null) { shown = null; _changed(default); } }

        while (!token.IsCancellationRequested)
        {
            var wait = 250;
            try
            {
                var fg = GetForegroundWindow();
                if (fg == Panel && Panel != default) fg = top;
                if (fg != default && fg != top)
                {
                    // CabinetWClass ist das Explorer-Fenster, ExploreWClass seine alte Variante.
                    if (ClassOf(fg) is "CabinetWClass" or "ExploreWClass") { top = fg; tab = default; Release(ref browser); folder = null; nextLook = 0; last = default; }
                    else { Hide(); top = default; Release(ref browser); }
                }
                if (top != default && fg == top)
                {
                    if (!IsWindowVisible(top) || IsIconic(top) || !Frame(top, out var r)) Hide();
                    else
                    {
                        wait = 45;
                        var now = Environment.TickCount64;
                        // Bei gedrückter Maustaste warten: Sonst springt das Panel beim Ziehen eines Ordners auf.
                        var down = (GetAsyncKeyState(1) & 0x8000) != 0;
                        if (now >= nextLook && !down)
                        {
                            nextLook = now + 85;
                            var t = FindWindowEx(top, default, "ShellTabWindowClass", null);
                            if (browser == null || t != tab) { Release(ref browser); tab = t; browser = ActiveBrowser(top, tab); }
                            var look = browser == null ? Look.Lost : Selected(browser, out folder);
                            if (look == Look.Lost) { Release(ref browser); folder = null; nextLook = now + 200; }
                        }
                        if (folder == null) Hide();
                        else if (folder != shown || !r.Same(last)) { shown = folder; _changed(new Target(top, folder, r)); }
                        // Fenster wird gerade bewegt: eng nachführen.
                        if (!r.Same(last)) wait = 8;
                        last = r;
                    }
                }
            }
            catch (Exception e) when (e is COMException or InvalidCastException or InvalidComObjectException) { Release(ref browser); folder = null; Hide(); }
            catch (Exception e) { App.Log(e); Release(ref browser); wait = 1000; }
            token.WaitHandle.WaitOne(wait);
        }
        Release(ref browser);
    }

    static void Release(ref IShellBrowser? b)
    {
        if (b != null) try { Marshal.ReleaseComObject(b); } catch { }
        b = null;
    }
}
