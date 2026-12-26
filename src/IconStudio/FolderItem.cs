using System.ComponentModel;
using System.Windows;
using System.Windows.Media;
using IconStudio.Core;

namespace IconStudio;

/// <summary>Ein Ordner in der Liste.</summary>
public sealed class FolderItem(string path) : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    void Changed(params string[] names) { foreach (var n in names) PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n)); }

    public string Path { get; } = path;
    public string Name { get; } = System.IO.Path.GetFileName(path.TrimEnd('\\')) is { Length: > 0 } n ? n : path;

    public string? Blocked { get; set; }
    public Suggestion? Suggestion { get; set; }
    public IconSpec? Spec { get; private set; }
    public IconSpec? Applied { get; private set; }
    public string? Error { get; private set; }
    public int RenderVersion { get; set; }

    ImageSource? _preview;
    public ImageSource? Preview { get => _preview; set { _preview = value; Changed(nameof(Preview)); } }

    public bool IsReady => Blocked == null && Spec != null;
    public bool IsApplied => Applied != null;
    /// <summary>Gibt es etwas anzuwenden?</summary>
    public bool IsOpen => IsReady && Spec != Applied;

    public void SetSpec(IconSpec s) { Spec = s; Error = null; Update(); }
    public void SetApplied(IconSpec? s) { Applied = s; Error = null; Update(); }
    public void SetError(string e) { Error = e; Update(); }
    public void Update() => Changed(nameof(Status), nameof(StatusBrush), nameof(Tip), nameof(Dim), nameof(AccessibleName));

    public double Dim => Blocked != null ? .5 : 1;
    public string AccessibleName => $"{Name}, {Status}";
    public string Status => Error ?? Blocked ?? (Spec == null ? "Wird gelesen" : !IsApplied ? "Vorschlag" : IsOpen ? "Geändert" : "Angewendet");
    public Brush StatusBrush => (Brush)Application.Current.FindResource(Error != null ? "Bad" : IsApplied && !IsOpen ? "Good" : IsApplied ? "Folder" : "Muted");
    public string Tip => Path + (Spec != null ? "\n" + Spec.Motif.Title : "") + (Error != null ? "\n" + Error : "");
}
