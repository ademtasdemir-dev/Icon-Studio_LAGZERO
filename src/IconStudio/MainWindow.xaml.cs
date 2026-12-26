using System.Collections.ObjectModel;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using IconStudio.Core;
using Microsoft.Win32;

namespace IconStudio;

public partial class MainWindow : Window
{
    const int MaxFolders = 1000;

    readonly ObservableCollection<FolderItem> _items = [];
    readonly Worker _work = new();
    readonly FolderIcons _icons = new(FolderIcons.DefaultDataDir);
    readonly Task<List<InstalledApp>> _apps;
    readonly Settings _settings = App.Settings;
    bool _busy, _filling, _darkStage;
    int _editVersion;

    static readonly (IconStyle Style, string Label)[] Styles =
        [(IconStyle.Original, "Original"), (IconStyle.Comic, "Comic"), (IconStyle.Foto, "Foto"), (IconStyle.Schlicht, "Schlicht"), (IconStyle.AppLogo, "App-Logo"), (IconStyle.Ringbuch, "Ringbuch")];

    public MainWindow()
    {
        InitializeComponent();
        App.DarkTitle(this);
        List.ItemsSource = _items;
        SubCheck.IsChecked = _settings.Subfolders;
        _darkStage = _settings.DarkStage;
        ShowStage();
        var area = SystemParameters.WorkArea;
        Width = Math.Min(Math.Max(MinWidth, _settings.Width), area.Width);
        Height = Math.Min(Math.Max(MinHeight, _settings.Height), area.Height);
        if (_settings.Maximized) WindowState = WindowState.Maximized;
        Closing += (_, e) =>
        {
            if (_busy) { e.Cancel = true; Say("Einen Moment, die Icons werden noch geschrieben."); return; }
            Remember();
            // Mit eingeschalteter Vorschau verschwindet nur das Fenster, sonst endet das Programm.
            if (((App)Application.Current).KeepRunning()) { e.Cancel = true; Hide(); }
            else Application.Current.Shutdown();
        };
        PreviewCheck.IsChecked = _settings.Preview;
        App.PreviewChanged += () => PreviewCheck.IsChecked = App.Preview.IsOn;
        _apps = _work.Run(AppCatalog.Load);
        _ = ShowSamples();
    }

    internal bool IsBusy => _busy;

    internal void Remember()
    {
        _settings.Subfolders = SubCheck.IsChecked == true; _settings.DarkStage = _darkStage; _settings.Maximized = WindowState == WindowState.Maximized;
        if (WindowState == WindowState.Normal) { _settings.Width = Width; _settings.Height = Height; }
        _settings.Save();
    }

    void OnPreview(object s, RoutedEventArgs e)
    {
        if (App.Preview.IsOn == (PreviewCheck.IsChecked == true)) return;
        App.SetPreview(PreviewCheck.IsChecked == true);
        Say(App.Preview.IsOn ? "Explorer-Vorschau ist an. Klick im Explorer einen Ordner an." : "Explorer-Vorschau ist aus.");
    }

    // ------------------------------------------------------------ Start

    async Task ShowSamples()
    {
        var s = new (SymbolKind K, IconStyle S, string? N)[]
            { (SymbolKind.Musik, IconStyle.Comic, null), (SymbolKind.Bilder, IconStyle.Foto, null), (SymbolKind.Archiv, IconStyle.Schlicht, null), (SymbolKind.Bauen, IconStyle.AppLogo, null), (SymbolKind.Dokumente, IconStyle.Ringbuch, "1") };
        foreach (var (k, st, n) in s)
        {
            var img = await _work.Run(() => IconRenderer.Render(new IconSpec(new Motif(MotifKind.Symbol, k), st, Number: n), Px(84)));
            Samples.Children.Add(new Image { Source = img, Width = 84, Height = 84, Margin = new Thickness(9, 0, 9, 0) });
        }
    }

    int Px(int logical) => (int)Math.Round(logical * VisualTreeHelper.GetDpi(this).DpiScaleX);

    void Say(string t) => StatusText.Text = t;

    // ------------------------------------------------------------ Hinzufügen

    void OnAdd(object s, RoutedEventArgs e)
    {
        var d = new OpenFolderDialog { Title = "Ordner auswählen", Multiselect = true };
        if (d.ShowDialog(this) == true) _ = AddFolders(d.FolderNames);
    }

    void OnDrag(object s, DragEventArgs e)
    {
        var ok = !_busy && e.Data.GetDataPresent(DataFormats.FileDrop);
        e.Effects = ok ? DragDropEffects.Copy : DragDropEffects.None;
        DropHint.Visibility = ok ? Visibility.Visible : Visibility.Collapsed;
        e.Handled = true;
    }

    void OnDragLeave(object s, DragEventArgs e) => DropHint.Visibility = Visibility.Collapsed;

    void OnDrop(object s, DragEventArgs e)
    {
        DropHint.Visibility = Visibility.Collapsed;
        if (!_busy && e.Data.GetData(DataFormats.FileDrop) is string[] p) { Activate(); _ = AddFolders(p); }
    }

    public async Task AddFolders(IEnumerable<string> paths)
    {
        var sub = SubCheck.IsChecked == true;
        var given = paths.ToArray();
        var known = _items.Select(i => i.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var room = MaxFolders - known.Count;
        Say("Ordner werden gelesen …");
        var (found, files) = await Task.Run(() =>
        {
            var l = new List<string>(); var noFolder = 0;
            foreach (var g in given)
            {
                string f;
                try { f = Path.GetFullPath(g); if (f.Length > 3) f = f.TrimEnd('\\'); } catch { noFolder++; continue; }
                if (!Directory.Exists(f)) { noFolder++; continue; }
                l.Add(f);
                // Gesperrte Ordner werden angezeigt, aber nicht durchsucht.
                if (sub && SystemGuard.Check(f) == null) l.AddRange(SystemGuard.Subfolders(f, MaxFolders + 1));
            }
            return (l.Distinct(StringComparer.OrdinalIgnoreCase).Where(p => !known.Contains(p)).ToList(), noFolder);
        });
        var cut = found.Count > room;
        var fresh = found.Take(Math.Max(0, room)).Select(p => new FolderItem(p)).ToList();
        foreach (var i in fresh) _items.Add(i);
        ShowState();
        if (fresh.Count == 0)
        {
            Say(cut ? $"Die Liste ist mit {MaxFolders} Ordnern voll. Leere sie, um weitere hinzuzufügen."
                : files > 0 ? "Das war kein Ordner. Icon Studio gestaltet nur Ordner, keine einzelnen Dateien." : "Diese Ordner stehen schon in der Liste.");
            return;
        }
        if (List.SelectedItem == null) List.SelectedItem = fresh[0];
        var apps = await _apps;
        var done = 0;
        foreach (var i in fresh)
        {
            await Inspect(i, apps);
            if (++done % 10 == 0) { Say($"{done} von {fresh.Count} Ordnern gelesen"); Progress(done, fresh.Count); }
            if (List.SelectedItems.Count == 1 && ReferenceEquals(List.SelectedItem, i)) FillEditor();
        }
        Progress(0, 0);
        ShowState();
        var locked = fresh.Count(i => i.Blocked != null);
        Say($"{Count(fresh.Count, "Ordner")} hinzugefügt."
            + (locked > 0 ? $" {locked} davon gesperrt." : "")
            + (cut ? $" Bei {MaxFolders} Ordnern ist Schluss, der Rest fehlt in der Liste." : "")
            + (files > 0 ? " Dateien wurden übersprungen." : ""));
    }

    static string Count(int n, string word) => $"{n} {word}";

    async Task Inspect(FolderItem i, List<InstalledApp> apps)
    {
        try
        {
            var (why, st, sug) = await _work.Run<(string?, FolderState?, Suggestion?)>(() =>
            {
                if (SystemGuard.Check(i.Path) is { } w) return (w, null, null);
                var state = _icons.Read(i.Path);
                return (null, state, Suggester.Suggest(i.Path, state, apps));
            });
            i.Blocked = why;
            if (why == null)
            {
                i.Suggestion = sug;
                i.SetSpec(sug!.Spec);
                if (st!.IsApplied) i.SetApplied(st.Backup?.Spec ?? sug.Spec);
                await Render(i);
            }
            else { i.Preview = await _work.Run(() => FolderIcons.CurrentImage(i.Path, 96)); i.Update(); }
        }
        catch (Exception e) { App.Log(e); i.SetError("Nicht lesbar"); }
    }

    async Task Render(FolderItem i)
    {
        var v = ++i.RenderVersion;
        var spec = i.Spec!;
        var img = await _work.Run(() => i.RenderVersion == v ? IconRenderer.Render(spec, Px2(92)) : null);
        if (img != null && i.RenderVersion == v) i.Preview = img;
    }

    double _dpi = 1;
    int Px2(int n) => (int)Math.Round(n * _dpi);
    protected override void OnSourceInitialized(EventArgs e) { base.OnSourceInitialized(e); _dpi = VisualTreeHelper.GetDpi(this).DpiScaleX; }
    protected override void OnDpiChanged(DpiScale o, DpiScale n)
    {
        base.OnDpiChanged(o, n);
        _dpi = n.DpiScaleX;
        foreach (var i in _items.Where(i => i.IsReady)) _ = Render(i);
        FillEditor();
    }

    // ------------------------------------------------------------ Zustand der Oberfläche

    void ShowState()
    {
        var any = _items.Count > 0;
        Empty.Visibility = any ? Visibility.Collapsed : Visibility.Visible;
        List.Visibility = ListBar.Visibility = any ? Visibility.Visible : Visibility.Collapsed;
        CountText.Text = Count(_items.Count, "Ordner");
        var open = _items.Count(i => i.IsOpen);
        ApplyAllButton.Content = open == 0 ? "Auf alle anwenden" : open == 1 ? "Auf 1 Ordner anwenden" : $"Auf {open} Ordner anwenden";
        ApplyAllButton.IsEnabled = open > 0 && !_busy;
        ResetAllButton.IsEnabled = _items.Any(i => i.IsApplied) && !_busy;
        AddButton.IsEnabled = EmptyAddButton.IsEnabled = ClearButton.IsEnabled = RemoveButton.IsEnabled = !_busy;
        Options.IsEnabled = !_busy;
        var sel = Selected;
        ApplyButton.IsEnabled = sel.Any(i => i.IsOpen) && !_busy;
        ResetButton.IsEnabled = sel.Any(i => i.IsApplied) && !_busy;
        StyleAllButton.Visibility = _items.Count(i => i.IsReady) > sel.Count(i => i.IsReady) ? Visibility.Visible : Visibility.Collapsed;
    }

    void Progress(int n, int of)
    {
        ProgressBox.Visibility = of > 0 ? Visibility.Visible : Visibility.Collapsed;
        ProgressBar.Width = of > 0 ? ProgressBox.ActualWidth * n / of : 0;
    }

    FolderItem[] Selected => List.SelectedItems.Cast<FolderItem>().ToArray();
    FolderItem[] Editable => Selected.Where(i => i.IsReady).ToArray();

    void OnSelect(object s, SelectionChangedEventArgs e) { FillEditor(); ShowState(); }
    void OnSelectAll(object s, RoutedEventArgs e) { List.SelectAll(); List.Focus(); }

    void OnClear(object s, RoutedEventArgs e) { _items.Clear(); ShowState(); Say("Liste geleert. An deinen Ordnern hat sich nichts geändert."); }

    void OnRemove(object s, RoutedEventArgs e) => RemoveSelected();

    void RemoveSelected()
    {
        if (_busy) return;
        var at = List.SelectedIndex;
        foreach (var i in Selected) _items.Remove(i);
        if (_items.Count > 0) List.SelectedIndex = Math.Min(at, _items.Count - 1);
        ShowState();
    }

    void OnKey(object s, KeyEventArgs e)
    {
        if (e.Key == Key.Delete && Keyboard.FocusedElement is ListBoxItem) { RemoveSelected(); e.Handled = true; }
        if (e.Key == Key.O && Keyboard.Modifiers == ModifierKeys.Control && !_busy) { OnAdd(s, e); e.Handled = true; }
    }

    // ------------------------------------------------------------ Bearbeiten

    void OnStage(object s, RoutedEventArgs e) { _darkStage = !_darkStage; ShowStage(); }

    void ShowStage()
    {
        Stage.Background = _darkStage ? new SolidColorBrush(Color.FromRgb(0x19, 0x19, 0x19)) : Brushes.White;
        NowLabel.Foreground = new SolidColorBrush(_darkStage ? Color.FromRgb(0xB5, 0xBA, 0xC4) : Color.FromRgb(0x5B, 0x61, 0x6B));
        StageButton.Content = _darkStage ? "Auf hellem Grund zeigen" : "Auf dunklem Grund zeigen";
    }

    /// <summary>Füllt die rechte Seite für die aktuelle Auswahl.</summary>
    void FillEditor()
    {
        var sel = Selected;
        NoSelection.Visibility = sel.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        Editor.Visibility = sel.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        if (sel.Length == 0) return;

        var v = ++_editVersion;
        var one = sel.Length == 1 ? sel[0] : null;
        var ed = Editable;
        NameText.Text = one?.Name ?? $"{sel.Length} Ordner ausgewählt";
        NameText.ToolTip = one?.Path;
        ReasonText.Text = one == null ? "Änderungen gelten für alle ausgewählten Ordner."
            : one.Blocked != null ? one.Blocked + ". Icon Studio ändert hier nichts."
            : one.Error ?? one.Suggestion?.Reason ?? "Wird gelesen";
        Options.Visibility = ed.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        var lead = ed.FirstOrDefault();
        NewImage.Source = New48.Source = New32.Source = New16.Source = null;
        NowBox.Visibility = one != null ? Visibility.Visible : Visibility.Hidden;
        NowImage.Source = null;
        if (one != null) _ = Load(v, () => FolderIcons.CurrentImage(one.Path, Px2(56)), x => NowImage.Source = x);
        if (lead == null) return;

        var spec = lead.Spec!;
        ShowBig(v, spec);
        FillStyles(v, spec, ed);
        FillMotifs(v, spec, one);
        FillColors(spec);
        _filling = true;
        NumberRow.Visibility = spec.Style == IconStyle.Ringbuch ? Visibility.Visible : Visibility.Collapsed;
        NumberBox.Text = spec.Number ?? "";
        // Original bleibt unberührt, und mit Bandnummer ist oben kein Platz mehr für Text.
        LabelRow.Visibility = spec.Style == IconStyle.Original || (spec.Style == IconStyle.Ringbuch && !string.IsNullOrEmpty(spec.Number)) ? Visibility.Collapsed : Visibility.Visible;
        LabelBox.Text = spec.Label ?? "";
        _filling = false;
    }

    async Task Load(int v, Func<BitmapSource?> f, Action<BitmapSource?> set)
    {
        // Läuft die Auswahl weiter, wird veraltete Arbeit übersprungen.
        var x = await _work.Run(() => v == _editVersion ? f() : null);
        if (v == _editVersion) set(x);
    }

    void ShowBig(int v, IconSpec spec)
    {
        _ = Load(v, () => IconRenderer.Render(spec, Px2(160)), x => NewImage.Source = x);
        _ = Load(v, () => IconRenderer.Render(spec, Px2(48)), x => New48.Source = x);
        _ = Load(v, () => IconRenderer.Render(spec, Px2(32)), x => New32.Source = x);
        _ = Load(v, () => IconRenderer.Render(spec, Px2(16)), x => New16.Source = x);
    }

    RadioButton Tile(string group, string id, string tip, double size, bool on, Action click, string? label = null)
    {
        var img = new Image { Width = size, Height = size };
        RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
        object content = img;
        if (label != null)
        {
            var p = new StackPanel();
            p.Children.Add(img);
            p.Children.Add(new TextBlock { Text = label, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 4, 0, 0) });
            content = p;
        }
        var b = new RadioButton { Style = (Style)FindResource("Pick"), GroupName = group, Content = content, ToolTip = label == null ? tip : null, IsChecked = on, Padding = new Thickness(4), Tag = img, Margin = new Thickness(0, 0, 2, 2) };
        if (label != null) b.Width = 69;
        AutomationProperties.SetAutomationId(b, id);
        AutomationProperties.SetName(b, tip);
        b.Checked += (_, _) => Dispatcher.BeginInvoke(click);
        return b;
    }

    void FillStyles(int v, IconSpec spec, FolderItem[] ed)
    {
        StylePanel.Children.Clear();
        foreach (var (st, label) in Styles)
        {
            // "Original" gibt es nur, wenn ein vorhandenes Icon übernommen wird.
            if (st == IconStyle.Original && spec.Motif.Kind != MotifKind.Vorhanden) continue;
            var t = Tile("stil", "Stil_" + st, label, 52, spec.Style == st, () => Change(i => WithStyle(i, st)), label);
            StylePanel.Children.Add(t);
            var s2 = spec with { Style = st, Number = spec.Number ?? (st == IconStyle.Ringbuch ? ed[0].Suggestion?.Number : null) };
            _ = Load(v, () => IconRenderer.Render(s2, Px2(52)), x => ((Image)t.Tag).Source = x);
        }
    }

    void FillMotifs(int v, IconSpec spec, FolderItem? one)
    {
        MotifPanel.Children.Clear();
        var l = new List<Motif>();
        if (one?.Suggestion is { } sug)
        {
            if (sug.Existing != null) l.Add(sug.Existing);
            if (sug.Content is { Kind: MotifKind.Inhalt } c) l.Add(c);
            if (sug.App != null) l.Add(sug.App.ToMotif());
            l.AddRange(sug.Photos);
            if (spec.Motif.Kind != MotifKind.Symbol && !l.Contains(spec.Motif)) l.Insert(0, spec.Motif);
        }
        l.AddRange(Enum.GetValues<SymbolKind>().Select(k => new Motif(MotifKind.Symbol, k)));
        var n = 0;
        foreach (var m in l)
        {
            var t = Tile("motiv", m.Kind == MotifKind.Symbol ? "Motiv_" + m.Symbol : "Motiv_" + m.Kind + n++, m.Title, 46, m == spec.Motif, () => Change(i => WithMotif(i, m)));
            MotifPanel.Children.Add(t);
            _ = Load(v, () => Thumb(m, Px2(46)), x => ((Image)t.Tag).Source = x);
        }
    }

    static BitmapSource? Thumb(Motif m, int size)
    {
        if (m.Kind == MotifKind.Symbol) return IconRenderer.RenderSymbol(m.Symbol, size);
        if (m.Kind == MotifKind.Inhalt) return IconRenderer.RenderMotif(m, size);
        var img = MotifLoader.Load(m);
        if (img?.Get(256) is not { } p) return null;
        return IconRenderer.Rasterize(dc =>
        {
            var k = Math.Min(256.0 / p.PixelWidth, 256.0 / p.PixelHeight);
            var r = new Rect((256 - p.PixelWidth * k) / 2, (256 - p.PixelHeight * k) / 2, p.PixelWidth * k, p.PixelHeight * k);
            if (!img.IsLogo) dc.PushClip(new RectangleGeometry(r, 40, 40));
            dc.DrawImage(p, r);
        }, size);
    }

    void FillColors(IconSpec spec)
    {
        // Farbe zeigt nur dort Wirkung, wo eine Fläche eingefärbt wird.
        var logo = spec.Motif.Kind is MotifKind.Programm or MotifKind.Vorhanden or MotifKind.EigenesBild or MotifKind.Inhalt;
        var used = spec.Style == IconStyle.Ringbuch || spec.Motif.Kind == MotifKind.Symbol || (logo && spec.Style is IconStyle.Comic or IconStyle.Schlicht);
        ColorRow.Visibility = used && spec.Style != IconStyle.Original ? Visibility.Visible : Visibility.Collapsed;
        ColorPanel.Children.Clear();
        var auto = new RadioButton { Style = (Style)FindResource("Pick"), GroupName = "farbe", Content = new TextBlock { Text = "Automatisch", Margin = new Thickness(6, 3, 6, 4) }, IsChecked = spec.Color == null, Padding = new Thickness(2), Margin = new Thickness(0, 0, 4, 2) };
        AutomationProperties.SetAutomationId(auto, "Farbe_Auto"); AutomationProperties.SetName(auto, "Automatisch");
        auto.Checked += (_, _) => Dispatcher.BeginInvoke(() => Change(i => i.Spec! with { Color = null }));
        ColorPanel.Children.Add(auto);
        foreach (var (name, hex) in Palette.Colors)
        {
            var b = new RadioButton
            {
                Style = (Style)FindResource("Pick"), GroupName = "farbe", ToolTip = name, IsChecked = spec.Color == hex, Padding = new Thickness(3), Margin = new Thickness(0, 0, 2, 2),
                Content = new Border { Width = 22, Height = 22, CornerRadius = new CornerRadius(4), Background = new SolidColorBrush(IconRenderer.C(hex)), BorderBrush = new SolidColorBrush(Color.FromArgb(60, 255, 255, 255)), BorderThickness = new Thickness(1) }
            };
            AutomationProperties.SetAutomationId(b, "Farbe_" + name); AutomationProperties.SetName(b, name);
            b.Checked += (_, _) => Dispatcher.BeginInvoke(() => Change(i => i.Spec! with { Color = hex }));
            ColorPanel.Children.Add(b);
        }
    }

    /// <summary>Stil wechseln; Foto- und Logo-Stil holen sich gleich das passende Motiv, wenn es eins gibt.</summary>
    static IconSpec WithStyle(FolderItem i, IconStyle st)
    {
        var s = i.Spec!;
        var m = s.Motif;
        if (st == IconStyle.Original) return m.Kind == MotifKind.Vorhanden ? s with { Style = st } : s;
        if (m.Kind == MotifKind.Symbol && st == IconStyle.Foto && i.Suggestion?.Photos.Count > 0) m = i.Suggestion.Photos[0];
        if (m.Kind is MotifKind.Symbol or MotifKind.Foto && st == IconStyle.AppLogo && i.Suggestion?.App is { } a) m = a.ToMotif();
        return Relabel(s, m) with { Style = st, Number = s.Number ?? i.Suggestion?.Number };
    }

    /// <summary>Neues Motiv, neue Beschriftung; selbst getippter Text bleibt stehen.</summary>
    static IconSpec Relabel(IconSpec s, Motif m) =>
        s with { Motif = m, Label = s.Label == Labels.For(s.Motif) || s.Motif.Kind == MotifKind.Vorhanden ? Labels.For(m) : s.Label };

    static IconSpec WithMotif(FolderItem i, Motif m)
    {
        var s = i.Spec!;
        if (m.Kind == MotifKind.Vorhanden) return s with { Motif = m, Style = IconStyle.Original, Label = null };
        var st = s.Style != IconStyle.Original ? s.Style : m.Kind switch { MotifKind.Foto => IconStyle.Foto, MotifKind.Programm => IconStyle.AppLogo, _ => IconStyle.Schlicht };
        return Relabel(s, m) with { Style = st };
    }

    void Change(Func<FolderItem, IconSpec> f, bool refill = true)
    {
        foreach (var i in Editable) { var n = f(i); if (n != i.Spec) { i.SetSpec(n); _ = Render(i); } }
        if (refill)
        {
            // Tastaturfokus nach dem Neuaufbau der Kacheln wiederherstellen.
            var id = Keyboard.FocusedElement is RadioButton r ? AutomationProperties.GetAutomationId(r) : null;
            FillEditor();
            if (id != null) new Panel[] { StylePanel, MotifPanel, ColorPanel }.SelectMany(p => p.Children.OfType<RadioButton>()).FirstOrDefault(b => AutomationProperties.GetAutomationId(b) == id)?.Focus();
        }
        ShowState();
    }

    void OnNumber(object s, TextChangedEventArgs e)
    {
        if (_filling) return;
        var t = NumberBox.Text.Trim();
        Change(i => i.Spec! with { Number = t.Length == 0 ? "" : t }, false);
        if (Editable.FirstOrDefault()?.Spec is { } spec) ShowBig(++_editVersion, spec);
    }

    void OnLabel(object s, TextChangedEventArgs e)
    {
        if (_filling) return;
        Change(i => i.Spec! with { Label = LabelBox.Text }, false);
        if (Editable.FirstOrDefault()?.Spec is { } spec) ShowBig(++_editVersion, spec);
    }

    void OnStyleAll(object s, RoutedEventArgs e)
    {
        if (Editable.FirstOrDefault()?.Spec is not { } lead) return;
        var keep = 0; var n = 0;
        foreach (var i in _items.Where(i => i.IsReady))
        {
            // Übernommene eigene Icons bleiben, wie sie sind.
            if (i.Spec!.Style == IconStyle.Original && lead.Style != IconStyle.Original) { keep++; continue; }
            if (lead.Style == IconStyle.Original && i.Suggestion?.Existing == null) { keep++; continue; }
            var ns = lead.Style == IconStyle.Original ? WithMotif(i, i.Suggestion!.Existing!) : WithStyle(i, lead.Style);
            if (ns != i.Spec) { i.SetSpec(ns); _ = Render(i); }
            n++;
        }
        ShowState();
        Say($"Stil für {Count(n, "Ordner")} übernommen." + (keep == 0 ? "" : lead.Style == IconStyle.Original ? $" {keep} ohne eigenes Icon unverändert." : $" {keep} mit eigenem Icon unverändert."));
    }

    void OnOwnImage(object s, RoutedEventArgs e)
    {
        var d = new OpenFileDialog { Title = "Bild auswählen", Filter = "Bilder und Icons|*.jpg;*.jpeg;*.png;*.bmp;*.gif;*.webp;*.tif;*.tiff;*.heic;*.ico|Alle Dateien|*.*" };
        if (d.ShowDialog(this) != true) return;
        _ = UseImage(d.FileName);
    }

    async Task UseImage(string file)
    {
        var m = new Motif(MotifKind.EigenesBild, Path: file, Label: Path.GetFileName(file));
        if (await _work.Run(() => MotifLoader.Load(m)) == null) { Say("Dieses Bild lässt sich nicht öffnen. Nimm am besten JPG oder PNG."); return; }
        Change(i => WithMotif(i, m));
        Say($"Bild „{m.Label}“ übernommen.");
    }

    async void OnPickApp(object s, RoutedEventArgs e)
    {
        var a = Dialogs.PickApp(this, await _apps, _work);
        if (a == null) return;
        Change(i => WithMotif(i, a.ToMotif()) with { Style = i.Spec!.Style is IconStyle.Original or IconStyle.Foto ? IconStyle.AppLogo : i.Spec.Style });
        Say($"Logo von „{a.Name}“ übernommen.");
    }

    // ------------------------------------------------------------ Anwenden und Zurücksetzen

    void OnApply(object s, RoutedEventArgs e) => _ = ApplyTo(Selected.Where(i => i.IsOpen).ToArray());
    void OnApplyAll(object s, RoutedEventArgs e) => _ = ApplyTo(_items.Where(i => i.IsOpen).ToArray());
    void OnReset(object s, RoutedEventArgs e) => _ = ResetAll(Selected.Where(i => i.IsApplied).ToArray());
    void OnResetAll(object s, RoutedEventArgs e) => _ = ResetAll(_items.Where(i => i.IsApplied).ToArray());

    async Task Each(FolderItem[] items, string verb, Func<FolderItem, Task> act)
    {
        _busy = true; ShowState();
        var bad = 0; var n = 0;
        try
        {
            foreach (var i in items)
            {
                Say($"{Path.GetFileName(i.Path)} ({n + 1} von {items.Length})");
                Progress(n, items.Length);
                try { await act(i); }
                catch (Exception e) { bad++; i.SetError(Explain(e)); if (e is not (UnauthorizedAccessException or IOException or InvalidOperationException)) App.Log(e); }
                n++;
            }
            await _work.Run(() => { FolderIcons.RefreshAll(); return 0; });
        }
        finally { _busy = false; Progress(0, 0); }
        ShowState(); FillEditor();
        var ok = items.Length - bad;
        Say(bad == 0 ? $"{Count(ok, "Ordner")} {verb}." : $"{ok} {verb}, {bad} nicht. Die Gründe stehen unter den roten Ordnern.");
    }

    Task ApplyTo(FolderItem[] items) => Each(items, "angewendet", async i =>
    {
        var spec = i.Spec!;
        await _work.Run(() =>
        {
            if (spec.Motif.Kind is not (MotifKind.Symbol or MotifKind.Inhalt) && MotifLoader.Load(spec.Motif) == null) throw new FileNotFoundException();
            _icons.Apply(i.Path, spec); return 0;
        });
        i.SetApplied(spec);
    });

    Task ResetAll(FolderItem[] items) => Each(items, "zurückgesetzt", async i =>
    {
        await _work.Run(() => _icons.Reset(i.Path));
        i.SetApplied(null);
    });

    static string Explain(Exception e) => e switch
    {
        UnauthorizedAccessException => "Keine Schreibrechte",
        FileNotFoundException => "Bild nicht mehr da",
        DirectoryNotFoundException => "Ordner nicht mehr da",
        InvalidOperationException => e.Message,
        IOException => "Datei gerade in Benutzung",
        _ => "Unerwarteter Fehler"
    };

    void OnAbout(object s, RoutedEventArgs e) => Dialogs.About(this, _icons.BackupDir);
}

public sealed class Settings
{
    public bool Subfolders { get; set; }
    public bool DarkStage { get; set; }
    public bool Maximized { get; set; }
    public bool Preview { get; set; }
    public bool PreviewTiles { get; set; }
    public bool TrayHintShown { get; set; }
    public double Width { get; set; } = 1240;
    public double Height { get; set; } = 820;

    static string File => Path.Combine(FolderIcons.DefaultDataDir, "einstellungen.json");
    public static Settings Load()
    {
        try { return JsonSerializer.Deserialize<Settings>(System.IO.File.ReadAllText(File)) ?? new(); } catch { return new(); }
    }
    public void Save()
    {
        try { Directory.CreateDirectory(FolderIcons.DefaultDataDir); System.IO.File.WriteAllText(File, JsonSerializer.Serialize(this)); } catch { }
    }
}
