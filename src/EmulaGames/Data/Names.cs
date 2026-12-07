using System.Text.RegularExpressions;

namespace EmulaGames.Data;

/** Funciones puras para los nombres de archivo. */
public static partial class Names
{
    /**
     * Nombre con el que se conoce un juego dentro de la app. Los juegos de PSP que vienen como carpetas de la
     * memory stick se llaman todos «EBOOT.PBP»: ahí manda el nombre de su carpeta («Daxter\EBOOT.PBP» -> «Daxter.pbp»).
     */
    public static string GameFileName(string fileName, string? parentFolder) =>
        fileName.Equals("EBOOT.PBP", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(parentFolder)
            ? parentFolder.Trim() + ".pbp"
            : fileName;

    [GeneratedRegex(@"\s*[(\[][^)\]]*[)\]]")]
    private static partial Regex Tags();

    [GeneratedRegex(@"\s+")]
    private static partial Regex ManySpaces();

    [GeneratedRegex(@"[\\/:*?""<>|\p{Cc}]")]
    private static partial Regex Forbidden();

    [GeneratedRegex(@"[^A-Za-z0-9._-]")]
    private static partial Regex NotKeyChar();

    /** "Pokemon Red (USA, Europe) [!].gb" -> "Pokemon Red". */
    public static string TitleFromFileName(string fileName)
    {
        var dot = fileName.LastIndexOf('.');
        var noExt = dot > 0 ? fileName[..dot] : fileName;
        var clean = ManySpaces().Replace(Tags().Replace(noExt, "").Replace('_', ' '), " ").Trim();
        return clean.Length == 0 ? noExt : clean;
    }

    /** Nombre de archivo seguro: sin rutas ni caracteres prohibidos. */
    public static string SafeFileName(string raw)
    {
        var last = raw[(raw.LastIndexOfAny(['/', '\\']) + 1)..];
        var clean = Forbidden().Replace(last, "_").Trim().Trim('.');
        return clean.Length == 0 ? "juego" : clean;
    }

    /** Extensión en minúsculas, sin el punto ("Juego.GBA" -> "gba"). */
    public static string ExtensionOf(string fileName)
    {
        var dot = fileName.LastIndexOf('.');
        return dot >= 0 ? fileName[(dot + 1)..].ToLowerInvariant() : "";
    }

    /** Clave de carpeta para las partidas guardadas de un juego. */
    public static string SafeKey(string gameId) => NotKeyChar().Replace(gameId, "_");

    /** "12,3 MB", "840 KB"... */
    public static string FormatSize(long bytes)
    {
        var es = System.Globalization.CultureInfo.GetCultureInfo("es-ES");
        if (bytes >= 1L << 30) return (bytes / (double)(1L << 30)).ToString("0.0", es) + " GB";
        if (bytes >= 1L << 20) return (bytes / (double)(1L << 20)).ToString("0.0", es) + " MB";
        return Math.Max(1, bytes / 1024).ToString(es) + " KB";
    }
}
