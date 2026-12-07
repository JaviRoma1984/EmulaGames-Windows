using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace EmulaGames.Data;

/**
 * Dónde guarda la app sus cosas:
 *  - %APPDATA%\EmulaGames (lo que importa conservar): ajustes.json, biblioteca.json y Partidas\<juego>\.
 *  - %LOCALAPPDATA%\EmulaGames (lo que se puede volver a crear): los núcleos sacados del .exe, la carpeta de sistema
 *    de los núcleos (BIOS, archivos de PPSSPP), sus partidas internas (tarjetas de memoria, memory stick de la PSP),
 *    la caché de MAME, las demos y el registro.
 * Con la variable EMULAGAMES_DATOS todo va debajo de esa carpeta (para las pruebas).
 */
public static class AppPaths
{
    private static readonly string? Override = Environment.GetEnvironmentVariable("EMULAGAMES_DATOS");

    public static string Roaming { get; } = Override != null
        ? Path.Combine(Override, "Roaming")
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "EmulaGames");

    public static string Local { get; } = Override != null
        ? Path.Combine(Override, "Local")
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "EmulaGames");

    public static string SettingsFile => Path.Combine(Roaming, "ajustes.json");
    public static string LibraryFile => Path.Combine(Roaming, "biblioteca.json");
    public static string Saves => Path.Combine(Roaming, "Partidas");

    public static string Cores => Path.Combine(Local, "nucleos");
    /** El «directorio de sistema» de los núcleos: BIOS de PlayStation, archivos de PPSSPP, cosas de MAME. */
    public static string System => Path.Combine(Local, "sistema");
    /** El «directorio de partidas» de los núcleos: tarjetas de memoria, memory stick de la PSP... */
    public static string CoreSaves => Path.Combine(Local, "nucleo");
    public static string Cache => Path.Combine(Local, "cache");
    /** Carátulas bajadas de internet (y la lista de las que hay de cada consola). */
    public static string Covers => Path.Combine(Local, "caratulas");
    public static string InternalLibrary => Path.Combine(Local, "biblioteca");
    public static string LogFile => Path.Combine(Local, "registro.txt");

    public static string SavesDir(string gameId) => Path.Combine(Saves, Names.SafeKey(gameId));
    public static string RomsDir(ConsoleDef c) => Path.Combine(InternalLibrary, c.Id);
}

/** Un JSON en disco que se lee entero al empezar y se escribe entero (a un temporal y luego se renombra). */
public sealed class JsonStore<T> where T : new()
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private readonly string _path;
    private readonly object _lock = new();

    public T Value { get; }

    public JsonStore(string path)
    {
        _path = path;
        Value = Load();
    }

    private T Load()
    {
        try
        {
            if (File.Exists(_path)) return JsonSerializer.Deserialize<T>(File.ReadAllText(_path), Options) ?? new T();
        }
        catch (Exception)
        {
            // Un archivo estropeado no debe impedir abrir la app: se guarda aparte y se empieza de cero.
            try { File.Copy(_path, _path + ".estropeado", true); } catch (Exception) { }
        }
        return new T();
    }

    public void Save()
    {
        lock (_lock)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            var tmp = _path + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(Value, Options));
            File.Move(tmp, _path, true);
        }
    }

    /** Cambia el valor y lo guarda en el mismo paso. */
    public void Update(Action<T> change)
    {
        lock (_lock) change(Value);
        Save();
    }
}

/** Filtros de imagen. */
public static class ScreenFilters
{
    public const string Sharp = "nitida";
    public const string Smooth = "suave";
    public const string Lcd = "lcd";

    public static readonly (string Id, string Label)[] All = [(Sharp, "Nítida"), (Smooth, "Suave"), (Lcd, "Rejilla LCD")];
}

/** Paletas de la pantalla de la Game Boy original (nombres tal como los entiende mGBA). */
public static class GbPalettes
{
    public const string Default = "DMG Green";

    public static readonly (string Label, string Value)[] All =
    [
        ("Verde clásico", "DMG Green"),
        ("Pocket (gris)", "GB Pocket"),
        ("Light (luz de fondo)", "GB Light"),
        ("Grises", "Grayscale"),
    ];
}

/** Ajustes que se recuerdan entre partidas (ajustes.json). */
public sealed class AppSettings
{
    /** La carpeta de juegos elegida (null = todavía no; las consolas salen bloqueadas). */
    public string? Carpeta { get; set; }
    public bool Silencio { get; set; }
    public string Filtro { get; set; } = ScreenFilters.Sharp;
    /** Paleta de cada consola de la familia Game Boy (por id). */
    public Dictionary<string, string> Paletas { get; set; } = new();
    /** Consolas de dos jugadores: cada mando para uno (true) o todos para el jugador 1 (false). */
    public bool DosJugadores { get; set; } = true;
    /** Buscar en internet (colección libre de libretro) las carátulas de los juegos que no tienen una imagen al lado. */
    public bool CaratulasInternet { get; set; } = true;
    /** «Cambiar jugador 1 y 2»: el primer mando pasa a ser del jugador 2. */
    public bool JugadoresCambiados { get; set; }
    /** La consola que estaba elegida en el menú horizontal al cerrar. */
    public string? UltimaConsola { get; set; }
    public bool PantallaCompleta { get; set; }
    public double VentanaAncho { get; set; }
    public double VentanaAlto { get; set; }
    public bool Maximizada { get; set; }
    /** Teclas cambiadas por el jugador, por consola: botón -> tecla (ver Libretro/InputMap). */
    public Dictionary<string, Dictionary<string, string>> Teclas { get; set; } = new();
    /** Botones del mando cambiados por el jugador, por consola: botón del juego -> botón del mando. */
    public Dictionary<string, Dictionary<string, string>> BotonesMando { get; set; } = new();

    public string Palette(ConsoleDef c) => Paletas.TryGetValue(c.Id, out var p) ? p : GbPalettes.Default;
}

/** Lo que la app recuerda de los juegos (biblioteca.json). */
public sealed class LibraryState
{
    public HashSet<string> Favoritos { get; set; } = new();
    /** Juego -> última vez que se jugó (milisegundos desde 1970). */
    public Dictionary<string, long> Jugado { get; set; } = new();
    /** Lo que ya se miró dentro de cada imagen de disco («ruta|tamaño|fecha» -> consola, o «?»). */
    public Dictionary<string, string> TiposDeDisco { get; set; } = new();
    /** Con qué versión del reconocimiento de discos se miró lo de arriba (si cambia, se vuelve a mirar). */
    public int TiposDeDiscoVersion { get; set; }
    /** Juegos que hicieron caer la app: se abren en «modo seguro». */
    public HashSet<string> Fallos { get; set; } = new();
    /** El juego que se estaba abriendo/jugando (se borra al salir bien: si sigue aquí al arrancar, la app se cayó). */
    public string? Jugando { get; set; }
    public long JugandoHora { get; set; }
    public Dictionary<string, int> DemoVersion { get; set; } = new();
    public HashSet<string> DemosEliminadas { get; set; } = new();
}

/** Recursos que van dentro del .exe. */
public static class EmbeddedFiles
{
    public static Stream? Open(string name) => Assembly.GetExecutingAssembly().GetManifestResourceStream(name);

    public static long Length(string name)
    {
        using var s = Open(name);
        return s?.Length ?? -1;
    }

    /** Copia el recurso [name] a [target] si no está ya (mismo tamaño). Devuelve false si el recurso no existe. */
    public static bool Extract(string name, string target)
    {
        using var input = Open(name);
        if (input == null) return false;
        var info = new FileInfo(target);
        if (info.Exists && info.Length == input.Length) return true;
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        var tmp = target + ".tmp";
        using (var output = File.Create(tmp)) input.CopyTo(output);
        File.Move(tmp, target, true);
        return true;
    }
}
