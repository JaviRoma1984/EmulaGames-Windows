using System.Reflection;
using System.Text.RegularExpressions;

namespace EmulaGames.Data;

/**
 * Lo que el núcleo MAME sabe de cada juego: de qué .zip depende (su «padre» o la BIOS de su placa) y cómo se llama de
 * verdad. La tabla es `Assets/mame_juegos.txt` (la misma de EmulaGames Android, sacada del núcleo MAME 2003-Plus); una
 * línea por juego: `nombre <TAB> padre <TAB> banderas (hex) <TAB> descripción`.
 */
public sealed class MameCatalog
{
    public sealed record Entry(string? Parent, bool Bios, string Description);

    private const int MaxChain = 8;
    private const int NotADriver = 0x4000;

    private readonly Dictionary<string, Entry> _entries;

    private MameCatalog(Dictionary<string, Entry> entries) => _entries = entries;

    public int Size => _entries.Count;

    public bool Knows(string set) => _entries.ContainsKey(set.ToLowerInvariant());

    public bool IsBios(string set) => _entries.TryGetValue(set.ToLowerInvariant(), out var e) && e.Bios;

    public string? Description(string set) => _entries.TryGetValue(set.ToLowerInvariant(), out var e) ? e.Description : null;

    /** Los .zip que hacen falta para jugar [set], él el primero: [juego, padre, abuelo...]. */
    public List<string> Chain(string set)
    {
        var output = new List<string>();
        string? current = set.ToLowerInvariant();
        while (current != null && !output.Contains(current) && output.Count < MaxChain)
        {
            output.Add(current);
            current = _entries.TryGetValue(current, out var e) ? e.Parent : null;
        }
        return output;
    }

    public static MameCatalog Parse(IEnumerable<string> lines)
    {
        var map = new Dictionary<string, Entry>(8192);
        foreach (var line in lines)
        {
            if (line.Length == 0 || line[0] == '#') continue;
            var parts = line.Split('\t', 4);
            if (parts.Length < 4) continue;
            var flags = int.TryParse(parts[2], System.Globalization.NumberStyles.HexNumber, null, out var f) ? f : 0;
            map[parts[0]] = new Entry(parts[1].Length == 0 ? null : parts[1], (flags & NotADriver) != 0, parts[3]);
        }
        return new MameCatalog(map);
    }

    private static MameCatalog? _cached;
    private static bool _loaded;

    /** La tabla de la app, leída una sola vez; null si falta (se usan reglas más simples). */
    public static MameCatalog? Get()
    {
        if (_loaded) return _cached;
        try
        {
            using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("mame_juegos.txt");
            if (stream != null)
            {
                using var reader = new StreamReader(stream, System.Text.Encoding.UTF8);
                var lines = new List<string>();
                while (reader.ReadLine() is { } l) lines.Add(l);
                var catalog = Parse(lines);
                _cached = catalog.Size > 1000 ? catalog : null;
            }
        }
        catch (Exception)
        {
            _cached = null;
        }
        _loaded = true;
        return _cached;
    }
}

/** Cosas de MAME que no son «un juego que se abre y ya»: las BIOS y por qué un juego no arranca. */
public static partial class MameSupport
{
    private static readonly HashSet<string> BiosSetsWithoutCatalog =
        ["neogeo", "pgm", "playch10", "decocass", "skns", "stvbios", "konamigx", "megaplay", "megatech", "nss", "hng64", "cpzn1", "cpzn2"];

    public const string NeoGeoBios = "neogeo.zip";

    /** El nombre del juego de MAME: el del .zip, sin la extensión y en minúsculas. */
    public static string SetName(string fileName)
    {
        var dot = fileName.LastIndexOf('.');
        return (dot > 0 ? fileName[..dot] : fileName).ToLowerInvariant();
    }

    public static bool IsBios(string fileName, MameCatalog? catalog)
    {
        var set = SetName(fileName);
        return catalog?.IsBios(set) == true || BiosSetsWithoutCatalog.Contains(set);
    }

    public static List<string> Chain(string fileName, MameCatalog? catalog) =>
        catalog?.Chain(SetName(fileName)) ?? [SetName(fileName)];

    [GeneratedRegex(@"-c\d+[a-z]?\.")] private static partial Regex Sprites();
    [GeneratedRegex(@"-m1[a-z]?\.")] private static partial Regex Sound();
    [GeneratedRegex(@"-v\d+[a-z]?\.")] private static partial Regex Voices();
    [GeneratedRegex(@"-s1\.")] private static partial Regex FixLayer();

    /** ¿Los archivos de dentro del .zip son los de un cartucho de Neo Geo? (solo para cuando no hay tabla) */
    public static bool LooksLikeNeoGeo(IEnumerable<string> entryNames)
    {
        var names = entryNames.Select(n => n[(n.LastIndexOf('/') + 1)..].ToLowerInvariant()).ToList();
        return names.Any(n => Sprites().IsMatch(n)) && names.Any(n => Sound().IsMatch(n)) &&
               (names.Any(n => Voices().IsMatch(n)) || names.Any(n => FixLayer().IsMatch(n)));
    }

    /** Por qué puede no arrancar el juego [title] (el .zip [fileName]), para el aviso de «No se pudo abrir el juego». */
    public static string Explain(string title, string fileName, MameCatalog? catalog, IReadOnlyCollection<string> entryNames, IEnumerable<string> folderFiles)
    {
        if (catalog == null) return ExplainWithoutCatalog(title, entryNames, folderFiles);
        var set = SetName(fileName);
        if (!catalog.Knows(set))
        {
            return $"MAME (la versión 0.78, de 2004) no conoce el juego «{set}»: es posterior a esa versión (los de " +
                   "Atomiswave o Naomi, por ejemplo) y este emulador no puede abrirlo.";
        }
        var present = folderFiles.Select(f => f.ToLowerInvariant()).ToHashSet();
        var needed = catalog.Chain(set).Skip(1).ToList();
        var missing = needed.Where(n => !present.Contains(n + ".zip")).ToList();
        if (missing.Count > 0)
        {
            var many = missing.Count > 1;
            return $"«{title}» necesita {(many ? "estos archivos" : "este archivo")} y no {(many ? "están" : "está")} en tu carpeta de juegos:\n" +
                   string.Join("\n", missing.Select(m => $"• {m}.zip — {Describe(m, catalog)}")) +
                   $"\n\nPonlo{(many ? "s" : "")} junto a los demás .zip y vuelve a abrirlo. Tiene{(many ? "n" : "")} que ser " +
                   $"{(many ? "los" : "el")} de la versión 0.78 de MAME (la de este emulador).";
        }
        var others = needed.Count == 0
            ? $"«{title}» no necesita otros .zip"
            : $"«{title}» necesita {string.Join(", ", needed.Select(n => n + ".zip"))} y {(needed.Count > 1 ? "están" : "está")} en tu carpeta";
        return others + ", pero MAME no consigue arrancarlo. Lo más probable es que sus .zip sean de una versión de " +
               "MAME distinta a la de este emulador (la 0.78, de 2004): les faltan archivos o llevan otros.";
    }

    private static string Describe(string set, MameCatalog catalog)
    {
        var description = catalog.Description(set);
        if (description == null) return "otro .zip del que depende";
        return catalog.IsBios(set) ? $"la BIOS «{description}»" : $"el juego «padre» «{description}»";
    }

    private static string ExplainWithoutCatalog(string title, IReadOnlyCollection<string> entryNames, IEnumerable<string> folderFiles)
    {
        var hasBios = folderFiles.Any(f => f.Equals(NeoGeoBios, StringComparison.OrdinalIgnoreCase));
        var neo = LooksLikeNeoGeo(entryNames);
        if (neo && !hasBios)
            return $"«{title}» es un juego de Neo Geo y necesita la BIOS «{NeoGeoBios}», que no está en tu carpeta de juegos. " +
                   "Ponla allí, junto a los demás .zip, y vuelve a abrirlo. Tiene que ser la de la época de este MAME (la versión 0.78, de 2004).";
        if (neo)
            return $"«{title}» es un juego de Neo Geo y la BIOS «{NeoGeoBios}» sí está, pero MAME no consigue arrancarlo. " +
                   "Lo más probable es que sus .zip sean de una versión de MAME muy distinta a la de este emulador (la 0.78, de 2004).";
        return $"MAME no pudo abrir «{title}». Suele ser porque le falta su BIOS o su juego «padre» (otro .zip que tiene que estar " +
               "en la misma carpeta), porque el .zip es de una versión de MAME muy distinta a la de este emulador (la 0.78, de 2004) " +
               "o porque este MAME no conoce el juego (los de Atomiswave o Naomi, por ejemplo).";
    }
}

/** Nombres de las recreativas más conocidas (pacman.zip -> «Pac-Man»). */
public static partial class MameTitles
{
    private static readonly Dictionary<string, string> Known = new()
    {
        // Namco / Midway / clásicos de los 80
        ["pacman"] = "Pac-Man", ["puckman"] = "Puck Man", ["mspacman"] = "Ms. Pac-Man", ["pacplus"] = "Pac-Man Plus",
        ["galaga"] = "Galaga", ["galaxian"] = "Galaxian", ["gaplus"] = "Gaplus", ["digdug"] = "Dig Dug",
        ["xevious"] = "Xevious", ["pole"] = "Pole Position", ["polepos"] = "Pole Position", ["bosco"] = "Bosconian",
        ["dkong"] = "Donkey Kong", ["dkongjr"] = "Donkey Kong Jr.", ["dkong3"] = "Donkey Kong 3", ["mario"] = "Mario Bros.",
        ["frogger"] = "Frogger", ["zaxxon"] = "Zaxxon", ["scramble"] = "Scramble", ["centiped"] = "Centipede",
        ["asteroid"] = "Asteroids", ["invaders"] = "Space Invaders", ["defender"] = "Defender", ["joust"] = "Joust",
        ["robotron"] = "Robotron: 2084", ["qbert"] = "Q*bert", ["tempest"] = "Tempest", ["bzone"] = "Battlezone",
        ["pooyan"] = "Pooyan", ["pengo"] = "Pengo", ["mpatrol"] = "Moon Patrol", ["timeplt"] = "Time Pilot",
        ["gyruss"] = "Gyruss", ["btime"] = "Burger Time", ["popeye"] = "Popeye", ["bombjack"] = "Bomb Jack",
        ["elevator"] = "Elevator Action", ["tutankhm"] = "Tutankham", ["rampage"] = "Rampage", ["gauntlet"] = "Gauntlet",
        ["paperboy"] = "Paperboy", ["marble"] = "Marble Madness", ["kungfum"] = "Kung-Fu Master", ["yiear"] = "Yie Ar Kung-Fu",
        // Capcom
        ["1942"] = "1942", ["1943"] = "1943: The Battle of Midway", ["1944"] = "1944: The Loop Master",
        ["1941"] = "1941: Counter Attack", ["commando"] = "Commando", ["gng"] = "Ghosts'n Goblins",
        ["ghouls"] = "Ghouls'n Ghosts", ["ffight"] = "Final Fight", ["knights"] = "Knights of the Round",
        ["captcomm"] = "Captain Commando", ["strider"] = "Strider", ["willow"] = "Willow", ["3wonders"] = "Three Wonders",
        ["sf2"] = "Street Fighter II: The World Warrior", ["sf2ce"] = "Street Fighter II': Champion Edition",
        ["sf2hf"] = "Street Fighter II': Hyper Fighting", ["ssf2"] = "Super Street Fighter II",
        ["msh"] = "Marvel Super Heroes", ["xmcota"] = "X-Men: Children of the Atom", ["dino"] = "Cadillacs and Dinosaurs",
        ["punisher"] = "The Punisher", ["varth"] = "Varth: Operation Thunderstorm", ["megaman2"] = "Mega Man 2: The Power Fighters",
        // Konami / Irem / Taito
        ["contra"] = "Contra", ["gryzor"] = "Gryzor", ["nemesis"] = "Nemesis", ["gradius"] = "Gradius", ["salamand"] = "Salamander",
        ["twinbee"] = "TwinBee", ["parodius"] = "Parodius", ["tmnt"] = "Teenage Mutant Ninja Turtles", ["simpsons"] = "The Simpsons",
        ["xmen"] = "X-Men", ["ddragon"] = "Double Dragon", ["ddragon2"] = "Double Dragon II: The Revenge", ["renegade"] = "Renegade",
        ["rtype"] = "R-Type", ["rtype2"] = "R-Type II", ["bublbobl"] = "Bubble Bobble", ["rainbow"] = "Rainbow Islands",
        ["arkanoid"] = "Arkanoid", ["operwolf"] = "Operation Wolf", ["darius"] = "Darius", ["rastan"] = "Rastan",
        // SNK / Neo Geo
        ["neogeo"] = "Neo Geo (BIOS)", ["mslug"] = "Metal Slug", ["mslug2"] = "Metal Slug 2", ["mslug3"] = "Metal Slug 3",
        ["mslug4"] = "Metal Slug 4", ["mslug5"] = "Metal Slug 5", ["mslugx"] = "Metal Slug X", ["kof94"] = "The King of Fighters '94",
        ["kof95"] = "The King of Fighters '95", ["kof96"] = "The King of Fighters '96", ["kof97"] = "The King of Fighters '97",
        ["kof98"] = "The King of Fighters '98", ["kof99"] = "The King of Fighters '99", ["kof2000"] = "The King of Fighters 2000",
        ["kof2001"] = "The King of Fighters 2001", ["kof2002"] = "The King of Fighters 2002", ["kof2003"] = "The King of Fighters 2003",
        ["samsho"] = "Samurai Shodown", ["samsho2"] = "Samurai Shodown II", ["samsho3"] = "Samurai Shodown III",
        ["fatfury1"] = "Fatal Fury", ["fatfursp"] = "Fatal Fury Special", ["garou"] = "Garou: Mark of the Wolves",
        ["rbff1"] = "Real Bout Fatal Fury", ["rbff2"] = "Real Bout Fatal Fury 2", ["lastblad"] = "The Last Blade",
        ["lastbld2"] = "The Last Blade 2", ["aof"] = "Art of Fighting", ["aof2"] = "Art of Fighting 2", ["aof3"] = "Art of Fighting 3",
        ["bstars"] = "Baseball Stars Professional", ["wh1"] = "World Heroes", ["wh2"] = "World Heroes 2",
        // Cave / Psikyo / otros
        ["ddonpach"] = "DoDonPachi", ["dodonpachi"] = "DoDonPachi", ["espgal"] = "Espgaluda", ["pgm"] = "PGM (BIOS)",
    };

    /** Título para las listas: el conocido; si no, el de la tabla del núcleo sin paréntesis finales; si no, el del archivo. */
    public static string TitleOf(string fileName, MameCatalog? catalog = null)
    {
        var dot = fileName.LastIndexOf('.');
        var shortName = (dot > 0 ? fileName[..dot] : fileName).Trim();
        if (Known.TryGetValue(shortName.ToLowerInvariant(), out var known)) return known;
        var description = catalog?.Description(shortName);
        if (description != null)
        {
            var cleaned = StripTrailingParentheses(description);
            if (cleaned.Length > 0) return cleaned;
        }
        var clean = shortName.Replace('_', ' ').Replace('-', ' ').Trim();
        return clean.Length == 0 ? shortName : char.ToUpperInvariant(clean[0]) + clean[1..];
    }

    [GeneratedRegex(@"\s*\([^()]*\)\s*$")]
    private static partial Regex TrailingParentheses();

    /** «Bloody Roar 2 (World)» -> «Bloody Roar 2». */
    internal static string StripTrailingParentheses(string text)
    {
        var output = text.Trim();
        while (true)
        {
            var next = TrailingParentheses().Replace(output, "");
            if (next == output) break;
            output = next;
        }
        return output.Length == 0 ? text.Trim() : output;
    }
}
