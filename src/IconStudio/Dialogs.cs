using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using IconStudio.Core;

namespace IconStudio;

/// <summary>Kleine Fenster: Programmauswahl, Hinweis, Hilfe.</summary>
static class Dialogs
{
    static T Res<T>(string k) => (T)Application.Current.FindResource(k);

    static Window Make(Window? owner, string title, double w, double h)
    {
        var d = new Window
        {
            Title = title, Width = w, SizeToContent = double.IsNaN(h) ? SizeToContent.Height : SizeToContent.Manual, Owner = owner, ShowInTaskbar = false,
            WindowStartupLocation = owner == null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner, ResizeMode = ResizeMode.NoResize,
            Background = Res<Brush>("Panel"), Foreground = Res<Brush>("Silver"), FontFamily = Res<FontFamily>("Body"), FontSize = 14, UseLayoutRounding = true
        };
        if (!double.IsNaN(h)) d.Height = h;
        TextOptions.SetTextFormattingMode(d, TextFormattingMode.Display);
        App.DarkTitle(d);
        d.PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) d.Close(); };
        return d;
    }

    static TextBlock Text(string t, double top = 0, string brush = "Silver") => new() { Text = t, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, top, 0, 0), Foreground = Res<Brush>(brush), LineHeight = 21 };
    static TextBlock Head(string t, double top = 0) => new() { Text = t, Style = Res<Style>("H"), Margin = new Thickness(0, top, 0, 2) };

    public static void Message(Window? owner, string title, string text)
    {
        var d = Make(owner is { IsLoaded: true } ? owner : null, title, 460, double.NaN);
        var p = new StackPanel { Margin = new Thickness(24, 20, 24, 20) };
        p.Children.Add(Head(title)); p.Children.Add(Text(text, 6));
        var ok = new Button { Content = "Schließen", HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 18, 0, 0), IsDefault = true };
        ok.Click += (_, _) => d.Close();
        p.Children.Add(ok); d.Content = p; d.ShowDialog();
    }

    public static InstalledApp? PickApp(Window owner, List<InstalledApp> apps, Worker work)
    {
        var d = Make(owner, "Programm wählen", 460, 600);
        InstalledApp? result = null;
        var search = new TextBox { Margin = new Thickness(0, 0, 0, 12) };
        AutomationProperties.SetName(search, "Programm suchen"); AutomationProperties.SetAutomationId(search, "AppSearch");
        var hint = new TextBlock { Text = "Programm suchen", Foreground = Res<Brush>("Muted"), Margin = new Thickness(11, 7, 0, 0), IsHitTestVisible = false };
        var top = new Grid(); top.Children.Add(search); top.Children.Add(hint);
        var list = new ListBox { Background = Brushes.Transparent, BorderThickness = new Thickness(0), Foreground = Res<Brush>("Silver") };
        AutomationProperties.SetAutomationId(list, "AppList");
        ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Disabled);
        VirtualizingPanel.SetVirtualizationMode(list, VirtualizationMode.Standard);

        var row = new FrameworkElementFactory(typeof(DockPanel));
        row.SetValue(FrameworkElement.MarginProperty, new Thickness(4, 5, 4, 5));
        var img = new FrameworkElementFactory(typeof(Image));
        img.SetValue(FrameworkElement.WidthProperty, 28.0); img.SetValue(FrameworkElement.HeightProperty, 28.0);
        // Logos erst laden, wenn die Zeile sichtbar wird.
        img.AddHandler(FrameworkElement.LoadedEvent, new RoutedEventHandler(async (s, _) =>
        {
            var i = (Image)s;
            if (i.DataContext is InstalledApp a) { var b = await work.Run(() => d.IsVisible ? MotifLoader.Load(a.ToMotif())?.Get(48) : null); if (ReferenceEquals(i.DataContext, a)) i.Source = b; }
        }));
        row.AppendChild(img);
        var txt = new FrameworkElementFactory(typeof(TextBlock));
        txt.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding("Name"));
        txt.SetValue(FrameworkElement.MarginProperty, new Thickness(12, 0, 0, 0)); txt.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        txt.SetValue(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis);
        row.AppendChild(txt);
        list.ItemTemplate = new DataTemplate { VisualTree = row };

        var st = new Style(typeof(ListBoxItem));
        var tb = new FrameworkElementFactory(typeof(Border), "B");
        tb.SetValue(Border.CornerRadiusProperty, new CornerRadius(5)); tb.SetValue(Border.BackgroundProperty, Brushes.Transparent);
        tb.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter)));
        var ct = new ControlTemplate(typeof(ListBoxItem)) { VisualTree = tb };
        foreach (var (prop, br) in new (DependencyProperty, string)[] { (UIElement.IsMouseOverProperty, "Raised"), (ListBoxItem.IsSelectedProperty, "RaisedHover") })
        { var t = new Trigger { Property = prop, Value = true }; t.Setters.Add(new Setter(Border.BackgroundProperty, Res<Brush>(br), "B")); ct.Triggers.Add(t); }
        st.Setters.Add(new Setter(Control.TemplateProperty, ct));
        st.Setters.Add(new Setter(AutomationProperties.NameProperty, new System.Windows.Data.Binding("Name")));
        list.ItemContainerStyle = st;

        var ok = new Button { Content = "Logo übernehmen", Style = Res<Style>("Primary"), IsEnabled = false, IsDefault = true };
        AutomationProperties.SetAutomationId(ok, "AppOk");
        var cancel = new Button { Content = "Abbrechen", Margin = new Thickness(0, 0, 10, 0), IsCancel = true };
        void Fill()
        {
            hint.Visibility = search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            list.ItemsSource = apps.Where(a => a.Name.Contains(search.Text.Trim(), StringComparison.CurrentCultureIgnoreCase)).ToList();
            if (search.Text.Trim().Length > 0) list.SelectedIndex = 0;
        }
        void Take() { result = list.SelectedItem as InstalledApp; if (result != null) d.Close(); }
        search.TextChanged += (_, _) => Fill();
        search.PreviewKeyDown += (_, e) => { if (e.Key == Key.Down && list.Items.Count > 0) { list.SelectedIndex = Math.Min(list.Items.Count - 1, list.SelectedIndex + 1); e.Handled = true; } };
        list.SelectionChanged += (_, _) => { ok.IsEnabled = list.SelectedItem != null; if (list.SelectedItem != null) list.ScrollIntoView(list.SelectedItem); };
        list.MouseDoubleClick += (_, _) => Take();
        ok.Click += (_, _) => Take();
        Fill();

        var foot = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
        foot.Children.Add(cancel); foot.Children.Add(ok);
        var g = new DockPanel { Margin = new Thickness(20) };
        DockPanel.SetDock(top, Dock.Top); DockPanel.SetDock(foot, Dock.Bottom);
        g.Children.Add(top); g.Children.Add(foot); g.Children.Add(list);
        d.Content = g;
        d.Loaded += (_, _) => search.Focus();
        d.ShowDialog();
        return result;
    }

    public static void About(Window owner, string backups)
    {
        var d = Make(owner, "Hilfe und Info", 540, double.NaN);
        var p = new StackPanel { Margin = new Thickness(26, 22, 26, 22) };
        p.Children.Add(Head("Icon Studio_LAGZERO 1.0.0"));
        p.Children.Add(Text("Gibt Ordnern ein passendes Icon. Alles passiert auf deinem PC, ohne Konto und ohne Internet.", 2, "Muted"));
        p.Children.Add(Head("Das alte Icon kommt zurück", 18));
        p.Children.Add(Text("Vor der ersten Änderung sichert Icon Studio das bisherige Icon samt desktop.ini. Zurücksetzen stellt beides wieder her, auch wenn du den Ordner umbenannt oder verschoben hast."));
        p.Children.Add(Head("Explorer-Vorschau", 18));
        p.Children.Add(Text("Eingeschaltet zeigt sie rechts neben dem Windows-Explorer, was im angeklickten Ordner liegt. Sie läuft weiter, wenn du dieses Fenster schließt. Ausschalten oder beenden kannst du sie über das Symbol unten rechts in der Taskleiste."));
        p.Children.Add(Head("Der Explorer zeigt noch das alte Bild?", 18));
        p.Children.Add(Text("Drück im Explorer F5. Bleibt es dabei, melde dich einmal bei Windows ab und wieder an."));
        p.Children.Add(Head("Ohne Icon Studio", 18));
        p.Children.Add(Text("Die Icons liegen versteckt im jeweiligen Ordner. Sie bleiben auch, wenn du das Programm deinstallierst. Setz sie vorher zurück, wenn du sie nicht mehr willst."));
        var foot = new DockPanel { Margin = new Thickness(0, 24, 0, 0), LastChildFill = false };
        var open = new Button { Content = "Sicherungen öffnen" };
        open.Click += (_, _) => { Directory.CreateDirectory(backups); Process.Start(new ProcessStartInfo("explorer.exe", $"\"{backups}\"") { UseShellExecute = false }); };
        var ok = new Button { Content = "Schließen", IsDefault = true, IsCancel = true };
        AutomationProperties.SetAutomationId(ok, "AboutClose");
        ok.Click += (_, _) => d.Close();
        DockPanel.SetDock(ok, Dock.Right);
        foot.Children.Add(open); foot.Children.Add(ok);
        p.Children.Add(foot); d.Content = p; d.ShowDialog();
    }
}
