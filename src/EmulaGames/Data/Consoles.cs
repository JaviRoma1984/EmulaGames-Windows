namespace EmulaGames.Data;

/** Cómo se juega: qué botones tiene el mando de cada consola. */
public enum PadStyle { GameBoy, GameBoyAdvance, Arcade, Psp, PlayStation, NeoGeo, MegaDrive }

/** Forma del dibujo de cada consola en su tarjeta. */
public enum GlyphKind { HandheldPortrait, HandheldLandscape, Arcade, Psp, Ps1 }

/**
 * Una consola: la familia Game Boy, las de Sony (PSP y PlayStation) o la máquina recreativa de MAME. Las versiones
 * «gemelas» (Pocket, Light, SP, Micro...) usan los mismos juegos que su familia, así que comparten entrada.
 * Los colores van en ARGB (0xAARRGGBB) para no depender de la interfaz.
 */
public sealed class ConsoleDef
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string Maker { get; init; }
    public required int Year { get; init; }
    /** Versiones de la familia que usan los mismos juegos. */
    public required string Family { get; init; }
    /** Extensiones de archivo (minúsculas) que pertenecen a esta consola. */
    public required string[] Extensions { get; init; }
    /** El núcleo libretro (DLL de 64 bits, en cores/). */
    public required string Core { get; init; }
    /** Ancho/alto de la imagen del juego (160/144 = Game Boy). */
    public required double ScreenAspect { get; init; }
    public required PadStyle Pad { get; init; }
    public required GlyphKind Glyph { get; init; }
    public required uint ColorStart { get; init; }
    public required uint ColorEnd { get; init; }
    /** Opciones del núcleo (clave, valor) que se aplican al arrancar un juego. */
    public (string Key, string Value)[] CoreOptions { get; init; } = [];
    /** Texto de la tarjeta; si falta se usa «fabricante · año · familia». */
    public string? Tagline { get; init; }
    /** La partida se guarda sola al salir y continúa al volver (las recreativas no). */
    public bool Resumable { get; init; } = true;
    /** Discos de cientos de MB (PSP y PlayStation). */
    public bool BigFiles { get; init; }
    /** Tiene palanca analógica (PSP y PlayStation). */
    public bool Analog { get; init; }
    /** Jugadores a la vez con mandos: dos en PlayStation y MAME. */
    public int MaxPlayers { get; init; } = 1;

    public bool IsArcade => Pad is PadStyle.Arcade or PadStyle.NeoGeo;

    /** MAME y NEO-GEO usan el mismo emulador (MAME 2003-Plus) y los mismos .zip. */
    public bool IsMameCore => Core == Consoles.MameCore;

    public string Subtitle => Tagline ?? $"{Maker} · {Year} · {Family.Replace("Incluye ", "")}";

    public override string ToString() => Name;
}

public static class Consoles
{
    // mGBA cubre Game Boy, Game Boy Color y Game Boy Advance con un solo núcleo.
    public const string Mgba = "mgba_libretro.dll";
    // MAME 2003-Plus: recreativas de los 80 y 90 (MAME 0.78).
    public const string MameCore = "mame2003_plus_libretro.dll";
    // PPSSPP: el emulador de PSP. Necesita sus archivos de sistema (cores/PPSSPP.zip).
    public const string PspCore = "ppsspp_libretro.dll";
    // PCSX ReARMed: el emulador de PlayStation.
    public const string Ps1Core = "pcsx_rearmed_libretro.dll";

    /** Genesis Plus GX: Mega Drive / Genesis. */
    public const string MdCore = "genesis_plus_gx_libretro.dll";

    public static readonly ConsoleDef GB = new()
    {
        Id = "gb", Name = "Game Boy", Maker = "Nintendo", Year = 1989,
        Family = "Incluye Pocket y Light",
        Extensions = ["gb"],
        Core = Mgba,
        ScreenAspect = 160.0 / 144.0,
        Pad = PadStyle.GameBoy,
        Glyph = GlyphKind.HandheldPortrait,
        ColorStart = 0xFF8BAC0F, ColorEnd = 0xFF306230,
        CoreOptions =
        [
            ("mgba_gb_model", "Game Boy"),   // aspecto original, sin colorear
            ("mgba_gb_colors", "DMG Green"), // el verde de la pantalla clásica
            ("mgba_sgb_borders", "OFF"),     // sin marco de Super Game Boy
        ],
    };

    public static readonly ConsoleDef GBC = new()
    {
        Id = "gbc", Name = "Game Boy Color", Maker = "Nintendo", Year = 1998,
        Family = "Juegos en color",
        Extensions = ["gbc"],
        Core = Mgba,
        ScreenAspect = 160.0 / 144.0,
        Pad = PadStyle.GameBoy,
        Glyph = GlyphKind.HandheldPortrait,
        ColorStart = 0xFF9B59D0, ColorEnd = 0xFF3B1F5E,
        CoreOptions =
        [
            ("mgba_gb_model", "Game Boy Color"),
            ("mgba_sgb_borders", "OFF"),
        ],
    };

    public static readonly ConsoleDef GBA = new()
    {
        Id = "gba", Name = "Game Boy Advance", Maker = "Nintendo", Year = 2001,
        Family = "Incluye SP y Micro",
        Extensions = ["gba"],
        Core = Mgba,
        ScreenAspect = 240.0 / 160.0,
        Pad = PadStyle.GameBoyAdvance,
        Glyph = GlyphKind.HandheldLandscape,
        ColorStart = 0xFF6C63FF, ColorEnd = 0xFF2A2A7A,
    };

    /**
     * PlayStation (PCSX ReARMed): discos .cue (con su .bin), .chd, .iso o .pbp. Funciona sin BIOS (con una de
     * emergencia); con la BIOS de la consola va mejor.
     */
    public static readonly ConsoleDef PS1 = new()
    {
        Id = "ps1", Name = "PlayStation", Maker = "Sony", Year = 1994,
        Family = "PS1",
        Extensions = ["cue", "chd", "pbp", "iso"],
        Core = Ps1Core,
        ScreenAspect = 4.0 / 3.0,
        Pad = PadStyle.PlayStation,
        Glyph = GlyphKind.Ps1,
        ColorStart = 0xFFB4B9CC, ColorEnd = 0xFF353B52,
        Tagline = "Sony · 1994 · Discos .cue .chd .pbp",
        BigFiles = true,
        Analog = true,
        MaxPlayers = 2,
    };

    /**
     * PSP (PPSSPP): imágenes .iso, .cso o .pbp. Sin autoguardado del momento exacto (un estado de PSP pesa decenas
     * de MB): las partidas se guardan con el menú del propio juego.
     */
    public static readonly ConsoleDef PSP = new()
    {
        Id = "psp", Name = "PSP", Maker = "Sony", Year = 2004,
        Family = "PlayStation Portable",
        Extensions = ["iso", "cso", "pbp"],
        Core = PspCore,
        ScreenAspect = 16.0 / 9.0,
        Pad = PadStyle.Psp,
        Glyph = GlyphKind.Psp,
        ColorStart = 0xFF3D8BFF, ColorEnd = 0xFF0B2A66,
        Tagline = "Sony · 2004 · .iso .cso .pbp",
        Resumable = false,
        BigFiles = true,
        Analog = true,
    };

    /**
     * Mega Drive (Sega, 1988; Genesis en América): cartuchos .md, .gen, .smd o .bin (y esos mismos dentro de un .zip, que
     * la app descomprime: el emulador no abre .zip). Mando de 6 botones: A B C arriba X Y Z, Start y Mode.
     */
    public static readonly ConsoleDef MEGADRIVE = new()
    {
        Id = "md", Name = "Mega Drive", Maker = "Sega", Year = 1988,
        Family = "Genesis en América",
        Extensions = ["md", "gen", "smd", "bin"],
        Core = MdCore,
        ScreenAspect = 4.0 / 3.0,
        Pad = PadStyle.MegaDrive,
        Glyph = GlyphKind.Ps1,
        ColorStart = 0xFFE5302F, ColorEnd = 0xFF3C0808,
        Tagline = "Sega · 1988 · .md .gen .smd .bin .zip",
        MaxPlayers = 2,
    };

    /**
     * MAME: los juegos son los .zip de cada recreativa (pacman.zip, sf2.zip...). Los clones necesitan el .zip de su
     * «padre» y algunos la BIOS de su placa (neogeo.zip...).
     */
    public static readonly ConsoleDef MAME = new()
    {
        Id = "mame", Name = "MAME", Maker = "Recreativas", Year = 1980,
        Family = "Máquinas arcade",
        Extensions = ["zip"],
        Core = MameCore,
        ScreenAspect = 4.0 / 3.0,
        Pad = PadStyle.Arcade,
        Glyph = GlyphKind.Arcade,
        ColorStart = 0xFFFF8A3D, ColorEnd = 0xFF7A2E00,
        CoreOptions =
        [
            ("mame2003-plus_skip_disclaimer", "enabled"), // directo al juego, sin pantallas de aviso
            ("mame2003-plus_skip_warnings", "enabled"),
            ("mame2003-plus_input_interface", "retropad"), // los mandos de la app, no el teclado de MAME
        ],
        Tagline = "Recreativas · juegos .zip",
        Resumable = false,
        MaxPlayers = 2,
    };

    /**
     * NEO-GEO (SNK, 1990): sus juegos son .zip de MAME que dependen de la BIOS neogeo.zip. Los abre el mismo núcleo
     * MAME 2003-Plus; la app los saca de la lista de MAME y los pone aquí (con los botones A B C D de la consola).
     */
    public static readonly ConsoleDef NEOGEO = new()
    {
        Id = "neogeo", Name = "NEO-GEO", Maker = "SNK", Year = 1990,
        Family = "Recreativa y consola",
        Extensions = ["zip"],
        Core = MameCore,
        ScreenAspect = 4.0 / 3.0,
        Pad = PadStyle.NeoGeo,
        Glyph = GlyphKind.Arcade,
        ColorStart = 0xFFE8B931, ColorEnd = 0xFF4D3604,
        CoreOptions = MAME.CoreOptions,
        Tagline = "SNK · 1990 · juegos .zip con neogeo.zip",
        Resumable = false,
        MaxPlayers = 2,
    };

    /** El orden del menú horizontal: el de la app Android, con la Mega Drive después de la PSP y la NEO-GEO después de MAME. */
    public static readonly IReadOnlyList<ConsoleDef> All = [GB, GBC, GBA, PS1, PSP, MEGADRIVE, MAME, NEOGEO];

    public static ConsoleDef? ById(string? id) => All.FirstOrDefault(c => c.Id == id);

    /** Las consolas a las que puede pertenecer una extensión (.iso, .chd, .pbp y .cso pueden ser de dos). */
    public static IReadOnlyList<ConsoleDef> Candidates(string ext)
    {
        var e = ext.ToLowerInvariant();
        return All.Where(c => c.Extensions.Contains(e)).ToList();
    }
}
