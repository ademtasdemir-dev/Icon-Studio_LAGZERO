using System.Windows.Threading;
using Microsoft.Win32;

namespace IconStudio.ExplorerPreview;

/// <summary>Einziger Zugang zum Modul: einschalten, ausschalten, fertig. Ausgeschaltet läuft kein Thread und kein Fenster.</summary>
public sealed class PreviewService(Dispatcher ui, Func<bool> tiles, Action<bool> saveTiles) : IDisposable
{
    ExplorerWatcher? _watch;
    PreviewPanel? _panel;
    Target _next;
    int _queued;

    public bool IsOn => _watch != null;

    public void Set(bool on)
    {
        if (on == IsOn) return;
        if (on)
        {
            _panel = new PreviewPanel(tiles(), saveTiles);
            var h = _panel.Prepare();
            _watch = new ExplorerWatcher(OnTarget) { Panel = h };
            SystemEvents.UserPreferenceChanged += OnPreference;
        }
        else
        {
            SystemEvents.UserPreferenceChanged -= OnPreference;
            _watch!.Dispose(); _watch = null;
            _panel!.Close(); _panel = null;
        }
    }

    // Kommt aus dem Beobachter-Thread. Beim Verschieben zählt nur die neueste Position, ältere fallen weg.
    void OnTarget(Target t)
    {
        lock (this) _next = t;
        if (Interlocked.Exchange(ref _queued, 1) == 1) return;
        ui.BeginInvoke(DispatcherPriority.Render, () =>
        {
            Interlocked.Exchange(ref _queued, 0);
            Target n; lock (this) n = _next;
            _panel?.ShowAt(n);
        });
    }

    void OnPreference(object s, UserPreferenceChangedEventArgs e)
    {
        if (e.Category == UserPreferenceCategory.General) ui.BeginInvoke(() => _panel?.ApplyTheme());
    }

    public void Dispose() => Set(false);
}
