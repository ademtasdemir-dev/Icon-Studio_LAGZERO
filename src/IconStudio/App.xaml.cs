using System.Collections.Concurrent;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using IconStudio.Core;
using IconStudio.ExplorerPreview;

namespace IconStudio;

public partial class App : Application
{
    const string Name = "IconStudio_LAGZERO";
    // Hält fest, dass das Programm läuft: für den zweiten Start und für die Installation.
    static Mutex? _running;
    static readonly string Pipe = Name + "_" + Environment.UserName + (Environment.GetEnvironmentVariable("ICONSTUDIO_DATA") is null ? "" : "_test");

    internal static Settings Settings { get; } = Settings.Load();
    internal static PreviewService Preview { get; private set; } = null!;
    internal static event Action? PreviewChanged;

    TrayIcon? _tray;
    MainWindow? _main;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        _running = new Mutex(false, Pipe == Name + "_" + Environment.UserName ? Name : Name + "_test", out var first);
        if (!first || e.Args is ["--beenden"])
        {
            // Läuft schon: Ordner an das offene Programm weitergeben, statt ein zweites zu starten.
            if (!first) Send(e.Args);
            Shutdown();
            return;
        }
        DispatcherUnhandledException += (_, x) => { Log(x.Exception); Dialogs.Message(_main, "Das hat nicht geklappt", x.Exception.Message); x.Handled = true; };
        AppDomain.CurrentDomain.UnhandledException += (_, x) => Log(x.ExceptionObject);
        SessionEnding += (_, _) => Settings.Save();

        Preview = new PreviewService(Dispatcher, () => Settings.PreviewTiles, t => { Settings.PreviewTiles = t; Settings.Save(); });
        MainWindow = _main = new MainWindow();
        _tray = new TrayIcon(ShowMain, ShowMenu);
        if (Settings.Preview) Preview.Set(true);
        _main.Show();
        if (e.Args.Length > 0) _ = _main.AddFolders(e.Args);
        _ = Listen();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (Preview != null) { Settings.Save(); Preview.Dispose(); }
        _tray?.Dispose();
        base.OnExit(e);
    }

    /// <summary>Schalter für das Hauptfenster und das Tray-Menü.</summary>
    internal static void SetPreview(bool on)
    {
        Preview.Set(on);
        Settings.Preview = on;
        Settings.Save();
        PreviewChanged?.Invoke();
    }

    /// <returns>true, wenn das Programm im Infobereich weiterläuft und das Fenster nur verschwindet.</returns>
    internal bool KeepRunning()
    {
        if (!Preview.IsOn) return false;
        if (!Settings.TrayHintShown)
        {
            Settings.TrayHintShown = true;
            _tray?.Tell("Icon Studio läuft weiter", "Die Explorer-Vorschau bleibt an. Beenden kannst du es per Rechtsklick auf dieses Symbol.");
        }
        return true;
    }

    void ShowMain()
    {
        if (_main == null) return;
        _main.Show();
        if (_main.WindowState == WindowState.Minimized) _main.WindowState = WindowState.Normal;
        _main.Activate();
    }

    void ShowMenu()
    {
        var m = new ContextMenu { Style = (Style)FindResource("TrayMenu") };
        MenuItem Item(string text, string id, Action act, bool check = false)
        {
            var i = new MenuItem { Header = text, IsCheckable = false, IsChecked = check, Style = (Style)FindResource("TrayItem") };
            AutomationProperties.SetAutomationId(i, id);
            i.Click += (_, _) => act();
            m.Items.Add(i);
            return i;
        }
        Item("Icon Studio öffnen", "TrayOpen", ShowMain);
        Item("Explorer-Vorschau", "TrayPreview", () => SetPreview(!Preview.IsOn), Preview.IsOn);
        Item("Beenden", "TrayExit", Quit);
        m.IsOpen = true;
    }

    void Quit()
    {
        if (_main is { IsBusy: true }) { ShowMain(); return; }
        _main?.Remember();
        Shutdown();
    }

    // ------------------------------------------------------------ Zweiter Start

    static void Send(string[] args)
    {
        try
        {
            using var c = new NamedPipeClientStream(".", Pipe, PipeDirection.Out);
            c.Connect(3000);
            using var w = new StreamWriter(c);
            w.Write(string.Join("\n", args));
        }
        catch (Exception e) when (e is TimeoutException or IOException or UnauthorizedAccessException) { }
    }

    async Task Listen()
    {
        while (true)
        {
            try
            {
                using var s = new NamedPipeServerStream(Pipe, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await s.WaitForConnectionAsync();
                using var r = new StreamReader(s);
                var a = (await r.ReadToEndAsync()).Split('\n', StringSplitOptions.RemoveEmptyEntries);
                if (a is ["--beenden"]) { Quit(); return; }
                ShowMain();
                if (a.Length > 0 && _main is { IsBusy: false }) _ = _main.AddFolders(a);
            }
            catch (IOException) { await Task.Delay(500); }
        }
    }

    internal static void Log(object ex)
    {
        try
        {
            Directory.CreateDirectory(FolderIcons.DefaultDataDir);
            File.AppendAllText(Path.Combine(FolderIcons.DefaultDataDir, "fehler.log"), $"{DateTime.Now:s} {ex}\n\n");
        }
        catch { }
    }

    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int v, int size);

    /// <summary>Dunkle Titelleiste, passend zum Fensterinhalt.</summary>
    internal static void DarkTitle(Window w) => w.SourceInitialized += (_, _) =>
    {
        var h = new WindowInteropHelper(w).Handle;
        int on = 1, col = 0x00201C1A;
        DwmSetWindowAttribute(h, 20, ref on, 4);
        DwmSetWindowAttribute(h, 35, ref col, 4);
    };
}

/// <summary>Ein eigener Hintergrund-Thread für alles, was zeichnet, liest oder schreibt. Die Oberfläche bleibt flüssig.</summary>
public sealed class Worker : IDisposable
{
    readonly BlockingCollection<Action> _q = new();

    public Worker()
    {
        var t = new Thread(() => { foreach (var a in _q.GetConsumingEnumerable()) a(); }) { IsBackground = true, Name = "Icon Studio Arbeit" };
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
    }

    public Task<T> Run<T>(Func<T> f)
    {
        var tcs = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        _q.Add(() => { try { tcs.SetResult(f()); } catch (Exception e) { tcs.SetException(e); } });
        return tcs.Task;
    }

    public void Dispose() => _q.CompleteAdding();
}
