using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using IconStudio.Core;
using static IconStudio.ExplorerPreview.ShellInterop;

namespace IconStudio.ExplorerPreview;

/// <summary>Eine Datei oder ein Ordner im Panel.</summary>
sealed class Entry(string path, string name, bool isFolder, bool cloudOnly) : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    public string Path { get; } = path;
    public string Name { get; } = name;
    public bool IsFolder { get; } = isFolder;
    /// <summary>Liegt nur in der Cloud: Icon statt Miniatur, sonst würde Windows die Datei herunterladen.</summary>
    public bool CloudOnly { get; } = cloudOnly;
    public string Tip => Name;
    public Visibility FolderMark => IsFolder ? Visibility.Visible : Visibility.Collapsed;
    public int Asked;
    ImageSource? _image;
    public ImageSource? Image { get => _image; set { _image = value; PropertyChanged?.Invoke(this, new(nameof(Image))); } }
    bool _sel;
    public bool IsSelected { get => _sel; set { _sel = value; PropertyChanged?.Invoke(this, new(nameof(IsSelected))); } }
}

/// <summary>Rahmenloses Panel, das wie eine weitere Explorer-Spalte rechts am Fenster sitzt. Nimmt dem Explorer nie den Fokus weg.</summary>
public partial class PreviewPanel : Window
{
    const int Max = 5000, WidthUnits = 344, TileColumns = 3;

    readonly Worker _work = new();
    readonly Stack<string> _back = new();
    readonly Action<bool> _tilesChanged;
    IntPtr _hwnd;
    string? _root, _folder;
    List<Entry> _entries = [];
    Entry? _selected;
    int _version;
    bool _tiles;

    public PreviewPanel(bool tiles, Action<bool> tilesChanged)
    {
        InitializeComponent();
        _tiles = tiles;
        _tilesChanged = tilesChanged;
        ApplyTheme();
        Left = Top = -20000; Width = WidthUnits; Height = 400;
    }

    /// <summary>Legt das Fenster unsichtbar an und liefert sein Handle.</summary>
    public IntPtr Prepare()
    {
        _hwnd = new WindowInteropHelper(this).EnsureHandle();
        const int exStyle = -20, noActivate = 0x08000000, toolWindow = 0x80;
        SetWindowLong(_hwnd, exStyle, GetWindowLong(_hwnd, exStyle) | noActivate | toolWindow);
        var square = 1;
        DwmSetWindowAttribute(_hwnd, 33, ref square, 4);   // keine runden Ecken: sitzt bündig am Explorer
        HwndSource.FromHwnd(_hwnd)!.AddHook((IntPtr h, int m, IntPtr w, IntPtr l, ref bool done) =>
        {
            if (m != 0x0021) return default;               // WM_MOUSEACTIVATE
            done = true;
            return new IntPtr(3);                          // MA_NOACTIVATE
        });
        return _hwnd;
    }

    protected override void OnClosed(EventArgs e) { _version++; _work.Dispose(); base.OnClosed(e); }

    public void ApplyTheme()
    {
        var dark = Theme.IsDark;
        void Set(string k, string hex) { var b = new SolidColorBrush(IconRenderer.C(hex)); b.Freeze(); Resources[k] = b; }
        Set("PBg", dark ? "#1A1C20" : "#FBFBFC"); Set("PText", dark ? "#E8EAEE" : "#1D2026"); Set("PMuted", dark ? "#A7ADB8" : "#5E6572");
        Set("PLine", dark ? "#3A3F48" : "#D5D9DF"); Set("PHover", dark ? "#2B2F36" : "#EBEEF2"); Set("PSelect", dark ? "#3C414B" : "#D9DEE6");
    }

    // ------------------------------------------------------------ Andocken

    internal void ShowAt(Target t)
    {
        if (t.Folder == null) { if (IsVisible) Hide(); return; }
        if (t.Folder != _root) { _root = t.Folder; _back.Clear(); Go(t.Folder); }
        else if (!IsVisible && _folder != null) Go(_folder);     // Inhalt kann sich inzwischen geändert haben
        var mi = new MONITORINFO { cbSize = 40 };
        GetMonitorInfo(MonitorFromWindow(t.Explorer, 2), ref mi);
        var w = (int)(WidthUnits * GetDpiForWindow(t.Explorer) / 96.0);
        // Rechts kein Platz (z. B. maximiert): Panel liegt über dem rechten Rand des Explorers.
        var x = Math.Min(t.Frame.Right, mi.rcWork.Right - w);
        int y = Math.Max(t.Frame.Top, mi.rcWork.Top), h = Math.Min(t.Frame.Bottom, mi.rcWork.Bottom) - y;
        if (h < 80) { Hide(); return; }
        if (!IsVisible) Show();
        SetWindowPos(_hwnd, new IntPtr(-1), x, y, w, h, 0x0010 /* NOACTIVATE */ | 0x0200 /* NOOWNERZORDER */);
    }

    // ------------------------------------------------------------ Inhalt

    async void Go(string folder)
    {
        var v = ++_version;
        _folder = folder;
        TitleText.Text = Path.GetFileName(folder.TrimEnd('\\')) is { Length: > 0 } n ? n : folder;
        TitleText.ToolTip = folder;
        BackButton.IsEnabled = _back.Count > 0;
        var (list, dirs, files, error) = await Task.Run(() => Read(folder));
        if (v != _version) return;
        _entries = list;
        _selected = null;
        EmptyText.Text = error ?? (list.Count == 0 ? "Dieser Ordner ist leer." : "");
        FootText.Text = error != null ? "" : $"{dirs} Ordner, {files} {(files == 1 ? "Datei" : "Dateien")}" + (dirs + files > Max ? $". Die ersten {Max} werden gezeigt." : "");
        Fill();
    }

    static (List<Entry>, int, int, string?) Read(string folder)
    {
        try
        {
            const FileAttributes cloud = (FileAttributes)0x00400000 | (FileAttributes)0x00040000 | FileAttributes.Offline;
            var all = new DirectoryInfo(folder).EnumerateFileSystemInfos("*", new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.Hidden | FileAttributes.System })
                .Select(i => new Entry(i.FullName, i.Name, i is DirectoryInfo, (i.Attributes & cloud) != 0)).ToList();
            all.Sort((a, b) => a.IsFolder != b.IsFolder ? (a.IsFolder ? -1 : 1) : StrCmpLogicalW(a.Name, b.Name));
            var d = all.Count(e => e.IsFolder);
            return (all.Count > Max ? all.GetRange(0, Max) : all, d, all.Count - d, null);
        }
        catch (UnauthorizedAccessException) { return ([], 0, 0, "Kein Zugriff auf diesen Ordner."); }
        catch (Exception e) when (e is IOException or System.Security.SecurityException) { return ([], 0, 0, "Dieser Ordner lässt sich gerade nicht lesen."); }
    }

    void Fill()
    {
        ListButton.IsChecked = !_tiles; TilesButton.IsChecked = _tiles;
        Rows.ItemsSource = null;
        Rows.ItemTemplate = (DataTemplate)FindResource(_tiles ? "TileRow" : "ListRow");
        foreach (var e in _entries) { e.Asked = 0; e.Image = null; }
        Rows.ItemsSource = _entries.Chunk(_tiles ? TileColumns : 1).ToList();
        if (Rows.Template.FindName("Scroll", Rows) is ScrollViewer s) s.ScrollToTop();
    }

    async void OnEntryLoaded(object s, RoutedEventArgs a)
    {
        // Nur sichtbare Zeilen werden geladen, dadurch bleiben auch große Bildordner schnell.
        if (((FrameworkElement)s).DataContext is not Entry e || e.Asked != 0) return;
        e.Asked = 1;
        var v = _version; var tiles = _tiles;
        var px = (int)Math.Round((tiles ? 72 : 18) * VisualTreeHelper.GetDpi(this).DpiScaleX);
        var img = await _work.Run(() => v == _version && tiles == _tiles ? ShellPicture.Load(e.Path, px, tiles && !e.CloudOnly) : null);
        if (v == _version && tiles == _tiles && img != null) e.Image = img;
    }

    // ------------------------------------------------------------ Bedienung

    void OnEntryDown(object s, MouseButtonEventArgs a)
    {
        if (((FrameworkElement)s).DataContext is not Entry e) return;
        a.Handled = true;
        if (a.ClickCount == 1)
        {
            if (_selected != null) _selected.IsSelected = false;
            (_selected = e).IsSelected = true;
        }
        else if (a.ClickCount == 2) Open(e);
    }

    void Open(Entry e)
    {
        if (e.IsFolder) { _back.Push(_folder!); Go(e.Path); return; }
        try { Process.Start(new ProcessStartInfo(e.Path) { UseShellExecute = true, WorkingDirectory = _folder! }); }
        catch (Exception x) when (x is Win32Exception or FileNotFoundException) { FootText.Text = "Diese Datei lässt sich nicht öffnen."; }
    }

    void OnBack(object s, RoutedEventArgs e) { if (_back.Count > 0) Go(_back.Pop()); }
    void OnList(object s, RoutedEventArgs e) => SetTiles(false);
    void OnTiles(object s, RoutedEventArgs e) => SetTiles(true);
    void SetTiles(bool on) { if (_tiles == on) return; _tiles = on; _tilesChanged(on); Fill(); }
}

/// <summary>Heller oder dunkler App-Modus von Windows.</summary>
static class Theme
{
    public static bool IsDark
    {
        get
        {
            // Nur zum Prüfen beider Farbvarianten, ohne Windows umzustellen.
            if (Environment.GetEnvironmentVariable("ICONSTUDIO_THEME") is { Length: > 0 } t) return t == "dark";
            try { return Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1) is 0; }
            catch { return false; }
        }
    }
}
