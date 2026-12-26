namespace IconStudio.Core;

public enum IconStyle { Original, Comic, Foto, Schlicht, AppLogo, Ringbuch }

public enum SymbolKind { Bilder, Musik, Dokumente, Videos, Downloads, Archiv, Bauen, Allgemein, Pdf, Word, Excel, Praesentation, Text, Code, Programme, Ordner }

public enum MotifKind { Symbol, Foto, Programm, EigenesBild, Vorhanden, Inhalt }

/// <summary>Was auf dem Icon zu sehen ist.</summary>
/// <param name="Path">Bilddatei, Icon-Datei oder Programm-Kennung (AUMID).</param>
/// <param name="Index">Icon-Index innerhalb einer Icon-, EXE- oder DLL-Datei.</param>
public sealed record Motif(MotifKind Kind, SymbolKind Symbol = SymbolKind.Allgemein,
    string? Path = null, int Index = 0, string? Label = null)
{
    public string Title => Kind switch
    {
        MotifKind.Symbol => Labels.Name(Symbol),
        MotifKind.Foto => "Foto: " + (Label ?? System.IO.Path.GetFileName(Path)),
        MotifKind.Programm => "Programm: " + Label,
        MotifKind.EigenesBild => "Eigenes Bild: " + (Label ?? System.IO.Path.GetFileName(Path)),
        MotifKind.Inhalt => "Zeigt den Inhalt: " + Label,
        _ => "Vorhandenes Icon"
    };
}

/// <summary>Vollständige Beschreibung eines Icons. Daraus lässt es sich jederzeit neu zeichnen.</summary>
public sealed record IconSpec(Motif Motif, IconStyle Style, string? Color = null, string? Number = null, string? Label = null);

public static class Palette
{
    public static readonly (string Name, string Hex)[] Colors =
    [
        ("Blau", "#3D4F97"), ("Himmelblau", "#2F86C9"), ("Petrol", "#1D7F86"), ("Grün", "#4D8B3F"),
        ("Orange", "#D17A24"), ("Rot", "#C8322B"), ("Magenta", "#A8326E"), ("Violett", "#6B4A8F"), ("Grau", "#76808C"), ("Schwarz", "#23252A")
    ];

    public static string DefaultFor(Motif m) => m.Kind != MotifKind.Symbol ? "#C8322B" : m.Symbol switch
    {
        SymbolKind.Bilder => "#2F86C9",
        SymbolKind.Musik => "#6B4A8F",
        SymbolKind.Dokumente => "#3D4F97",
        SymbolKind.Videos => "#A8326E",
        SymbolKind.Pdf => "#C8322B",
        SymbolKind.Word => "#2B5FB4",
        SymbolKind.Excel => "#2E7D4F",
        SymbolKind.Praesentation => "#C4521F",
        SymbolKind.Text => "#5C6673",
        SymbolKind.Code => "#1D7F86",
        SymbolKind.Programme => "#3D4657",
        SymbolKind.Ordner => "#5C6673",
        SymbolKind.Downloads => "#4D8B3F",
        SymbolKind.Archiv => "#76808C",
        SymbolKind.Bauen => "#1D7F86",
        _ => "#D17A24"
    };
}
