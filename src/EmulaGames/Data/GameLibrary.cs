namespace EmulaGames.Data;

/** Por qué un juego no se puede abrir ahora mismo: [Short] sale en su fila y [Message] en el aviso al abrirlo. */
public sealed record GameBlock(string Short, string Message);

public sealed record Game
{
    /** "<consola>/<archivo>", p. ej. "gb/Tetris (World).gb". */
    public required string Id { get; init; }
    public required ConsoleDef Console { get; init; }
    public required string Title { get; init; }
    /** El nombre con el que se conoce (un EBOOT.PBP se llama como su carpeta). */
    public required string FileName { get; init; }
    /** Dónde está el archivo de verdad. */
    public required string Path { get; init; }
    public required long SizeBytes { get; init; }
    public required DateTime Modified { get; init; }
    public bool IsDemo { get; init; }
    /** Está en la biblioteca interna de la app (las demos propias), no en la carpeta del usuario. */
    public bool IsInternal { get; init; }
    public DateTime? LastPlayed { get; init; }
    public bool Favorite { get; init; }
    /** Archivo que no se juega pero hace falta junto a otros (la BIOS neogeo.zip...): no sale en las listas. */
    public bool IsSupportFile { get; init; }
    public GameBlock? BlockedBy { get; init; }
}

/** Todo lo que hay ahora mismo: los juegos (ya repartidos por consola) y lo que sobra de la carpeta. */
public sealed record LibrarySnapshot(List<Game> Games, List<string> UnknownFiles, int FoundInFolder, bool FolderReadable)
{
    public static readonly LibrarySnapshot Empty = new([], [], 0, true);

    /** Los juegos de una consola, para las listas (sin las BIOS). */
    public List<Game> Of(ConsoleDef c) => Games.Where(g => g.Console.Id == c.Id && !g.IsSupportFile).ToList();

    /** Todos los archivos de una consola, también los de apoyo. */
    public List<Game> AllOf(ConsoleDef c) => Games.Where(g => g.Console.Id == c.Id).ToList();
}

/** Lo que impide abrir un juego: [UserMessage] es lo que se le enseña al usuario. */
public class CannotPlayException(string userMessage) : Exception(userMessage)
{
    public string UserMessage { get; } = userMessage;
}

/**
 * Biblioteca de juegos. Junta dos orígenes:
 *  1. La CARPETA que elige el usuario (menú ⋮): se recorre con sus subcarpetas y cada archivo se reparte por su
 *     extensión en su consola (las imágenes de disco, mirando dentro).
 *  2. La biblioteca interna de la app: solo las demos propias.
 * Si un juego está en los dos sitios con el mismo nombre, manda el de la carpeta.
 * A diferencia del móvil, aquí los juegos se abren donde están: no hace falta copiarlos a ninguna caché (salvo los
 * .zip de MAME cuya BIOS o «padre» estén en otra subcarpeta).
 */
public sealed class GameLibrary
{
    private const string DemoPrefix = "Demo EmulaGames";
    private const int DemoVersion = 1;
    private const long MameMaxDependencyBytes = 250L * 1024 * 1024;

    private readonly JsonStore<LibraryState> _state;
    private readonly Func<string?> _folder;
    private readonly object _scanLock = new();

    /** Lo que el núcleo MAME sabe de cada juego; null si falta la tabla. */
    private readonly Lazy<MameCatalog?> _mame = new(MameCatalog.Get);

    /** Todos los archivos de la carpeta en la última lectura (también los .bin de un .cue y las BIOS). */
    private List<FileInfo> _lastFiles = [];

    public LibrarySnapshot Last { get; private set; } = LibrarySnapshot.Empty;

    public GameLibrary(JsonStore<LibraryState> state, Func<string?> folder)
    {
        _state = state;
        _folder = folder;
    }

    public LibraryState State => _state.Value;

    private static readonly (ConsoleDef Console, string Resource, string FileName)[] Demos =
    [
        (Consoles.GB, "demo/demo-emulagames.gb", DemoPrefix + ".gb"),
        (Consoles.GBC, "demo/demo-emulagames.gb", DemoPrefix + ".gbc"),
        (Consoles.GBA, "demo/demo-emulagames.gba", DemoPrefix + ".gba"),
    ];

    /** Copia las demos propias (programas hechos para la app, sin derechos de nadie) a la biblioteca interna. */
    public void EnsureDemos()
    {
        foreach (var (console, resource, fileName) in Demos)
        {
            if (State.DemosEliminadas.Contains(console.Id)) continue;
            var target = Path.Combine(AppPaths.RomsDir(console), fileName);
            if (File.Exists(target) && State.DemoVersion.GetValueOrDefault(console.Id) == DemoVersion) continue;
            try
            {
                if (File.Exists(target)) File.Delete(target); // (File.Delete falla si la carpeta aún no existe)
                if (EmbeddedFiles.Extract(resource, target)) _state.Update(s => s.DemoVersion[console.Id] = DemoVersion);
            }
            catch (Exception e)
            {
                // sin demo no pasa nada, pero queda en el registro
                Libretro.AppLog.Write($"No se pudo copiar la demo de {console.Name}: {e.Message}");
            }
        }
    }

    /** Lee las dos fuentes y reparte los juegos por consola. Puede tardar: llamar fuera del hilo de la interfaz. */
    public LibrarySnapshot Scan()
    {
        lock (_scanLock)
        {
            var byId = new Dictionary<string, Game>();

            // 1) Biblioteca interna (demos).
            foreach (var c in Consoles.All)
            {
                var dir = AppPaths.RomsDir(c);
                if (!Directory.Exists(dir)) continue;
                foreach (var f in new DirectoryInfo(dir).EnumerateFiles())
                {
                    if (!c.Extensions.Contains(Names.ExtensionOf(f.Name)) || f.Name.EndsWith(".tmp")) continue;
                    var g = MakeGame(c, f, f.Name, isInternal: true);
                    byId[g.Id] = g;
                }
            }

            // 2) Carpeta elegida (gana si el nombre coincide).
            var found = 0;
            var unknown = new List<string>();
            var readable = true;
            var folder = _folder();
            if (folder != null)
            {
                var files = ListFolder(folder, out readable);
                _lastFiles = files;
                var kindsChanged = false;
                if (State.TiposDeDiscoVersion != DiscSniffer.Version)
                {
                    State.TiposDeDisco.Clear();
                    State.TiposDeDiscoVersion = DiscSniffer.Version;
                    kindsChanged = true;
                }
                foreach (var f in files)
                {
                    var name = Names.GameFileName(f.Name, f.Directory?.Name);
                    var c = ConsoleOf(f, ref kindsChanged);
                    if (c == null)
                    {
                        if (!BiosFiles.IsSupport(f.Name, f.Length) && !IsHiddenJunk(f.Name)) unknown.Add(f.Name);
                        continue;
                    }
                    var g = MakeGame(c, f, name, isInternal: false);
                    byId[g.Id] = g;
                    if (!g.IsSupportFile) found++;
                }
                if (kindsChanged) _state.Save();
            }
            else
            {
                _lastFiles = [];
            }

            var games = OrderGames(WithBlocks(DisambiguateMameTitles(byId.Values.ToList())));
            var snapshot = new LibrarySnapshot(games, unknown.OrderBy(u => u.ToLowerInvariant()).ToList(), found, readable);
            Last = snapshot;
            return snapshot;
        }
    }

    /** Orden de las listas: primero los favoritos y después el resto; en cada grupo, por orden alfabético. */
    public static List<Game> OrderGames(IEnumerable<Game> games) =>
        games.OrderByDescending(g => g.Favorite).ThenBy(g => g.Title.ToLowerInvariant(), StringComparer.Ordinal).ToList();

    private static bool IsHiddenJunk(string name) =>
        name.StartsWith('.') || name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase) || name.Equals("thumbs.db", StringComparison.OrdinalIgnoreCase);

    private static List<FileInfo> ListFolder(string folder, out bool readable)
    {
        readable = Directory.Exists(folder);
        if (!readable) return [];
        try
        {
            var options = new EnumerationOptions
            {
                RecurseSubdirectories = true,
                IgnoreInaccessible = true,
                AttributesToSkip = FileAttributes.Hidden | FileAttributes.System,
                MaxRecursionDepth = 12,
            };
            return new DirectoryInfo(folder).EnumerateFiles("*", options).ToList();
        }
        catch (Exception)
        {
            readable = false;
            return [];
        }
    }

    /**
     * La consola de un archivo: por su extensión si solo puede ser de una; las imágenes de disco (.iso, .chd, .pbp, .cso),
     * mirando dentro (y recordándolo). Null si no se reconoce o es de una PlayStation 2 (que no se emula).
     */
    private ConsoleDef? ConsoleOf(FileInfo f, ref bool changed)
    {
        var ext = Names.ExtensionOf(f.Name);
        if (ext == "zip")
        {
            if (MegaDrive.RomInZip(f.FullName) != null) return Consoles.MEGADRIVE;
            return IsNeoGeoZip(f) ? Consoles.NEOGEO : Consoles.MAME;
        }
        // Un .bin puede ser un cartucho de Mega Drive o una pista de un disco de PlayStation (la que nombra su .cue), y
        // un .md, un cartucho o un texto (README.md): se mira dentro.
        if (ext is "bin" or "md") return MegaDrive.IsRom(f.FullName) ? Consoles.MEGADRIVE : null;
        var candidates = Consoles.Candidates(ext);
        if (candidates.Count <= 1 && !DiscSniffer.Extensions.Contains(ext) && ext != "cue") return candidates.FirstOrDefault();
        var key = $"{f.FullName}|{f.Length}|{f.LastWriteTimeUtc.Ticks}";
        if (State.TiposDeDisco.TryGetValue(key, out var known)) return candidates.FirstOrDefault(c => c.Id == known);
        var kind = FileByteSource.With(f.FullName, s => (DiscSniffer.Kind?)DiscSniffer.Sniff(ext, s));
        if (kind == null) return null; // no se pudo leer: ya se probará
        var id = kind switch
        {
            DiscSniffer.Kind.Psp => Consoles.PSP.Id,
            DiscSniffer.Kind.Ps1 => Consoles.PS1.Id,
            _ => "?",
        };
        State.TiposDeDisco[key] = id;
        changed = true;
        return candidates.FirstOrDefault(c => c.Id == id);
    }

    /**
     * ¿Es un juego de NEO-GEO? Lo dice la tabla de MAME (depende de neogeo.zip); la propia BIOS neogeo.zip va también
     * con la NEO-GEO. Un .zip que la tabla no conoce se mira por dentro (los de Neo Geo llevan sus chips «-p1», «-c1»...).
     */
    private bool IsNeoGeoZip(FileInfo f)
    {
        var set = MameSupport.SetName(f.Name);
        var catalog = _mame.Value;
        if (set == "neogeo") return true;
        if (catalog != null && catalog.Knows(set)) return catalog.Chain(set).Contains("neogeo");
        try
        {
            using var zip = System.IO.Compression.ZipFile.OpenRead(f.FullName);
            return MameSupport.LooksLikeNeoGeo(zip.Entries.Select(e => e.FullName));
        }
        catch (Exception)
        {
            return false;
        }
    }

    private Game MakeGame(ConsoleDef c, FileInfo f, string name, bool isInternal)
    {
        var id = $"{c.Id}/{name}";
        return new Game
        {
            Id = id,
            Console = c,
            Title = c.IsMameCore ? MameTitles.TitleOf(name, _mame.Value) : Names.TitleFromFileName(name),
            FileName = name,
            Path = f.FullName,
            SizeBytes = f.Length,
            Modified = f.LastWriteTime,
            IsDemo = isInternal && name.StartsWith(DemoPrefix),
            IsInternal = isInternal,
            LastPlayed = State.Jugado.TryGetValue(id, out var ms) ? DateTimeOffset.FromUnixTimeMilliseconds(ms).LocalDateTime : null,
            Favorite = State.Favoritos.Contains(id),
            IsSupportFile = c.IsMameCore && MameSupport.IsBios(name, _mame.Value),
        };
    }

    /** Dos recreativas con el mismo título (clones) salen con su descripción completa de MAME. */
    private List<Game> DisambiguateMameTitles(List<Game> games)
    {
        var catalog = _mame.Value;
        if (catalog == null) return games;
        var repeated = games.Where(g => g.Console.IsMameCore && !g.IsSupportFile)
            .GroupBy(g => g.Title).Where(gr => gr.Count() > 1).Select(gr => gr.Key).ToHashSet();
        if (repeated.Count == 0) return games;
        return games.Select(g =>
            g.Console.IsMameCore && repeated.Contains(g.Title) && catalog.Description(MameSupport.SetName(g.FileName)) is { } d
                ? g with { Title = d }
                : g).ToList();
    }

    /** Marca los juegos de MAME a los que les falta un .zip (su BIOS o su padre) o que no existen en este MAME. */
    private List<Game> WithBlocks(List<Game> games)
    {
        var catalog = _mame.Value;
        if (catalog == null) return games;
        var present = games.Where(g => g.Console.IsMameCore).Select(g => g.FileName.ToLowerInvariant()).ToHashSet();
        return games.Select(g =>
        {
            if (g.IsSupportFile || !g.Console.IsMameCore) return g;
            var set = MameSupport.SetName(g.FileName);
            string Message() => MameSupport.Explain(g.Title, g.FileName, catalog, [], present);
            if (!catalog.Knows(set)) return g with { BlockedBy = new GameBlock("No existe en este MAME", Message()) };
            var missing = catalog.Chain(set).Skip(1).Where(m => !present.Contains(m + ".zip")).ToList();
            return missing.Count == 0 ? g : g with { BlockedBy = new GameBlock("Falta " + string.Join(", ", missing.Select(m => m + ".zip")), Message()) };
        }).ToList();
    }

    // ---------------------------------------------------------------- preparar un juego para jugarlo

    /**
     * Comprueba que el juego se puede abrir y devuelve el archivo que leerá el núcleo. Lanza [CannotPlayException] con el
     * motivo si no se puede. Puede tardar (copia de .zip de MAME): fuera del hilo de la interfaz.
     */
    public string Prepare(Game game)
    {
        if (game.BlockedBy != null) throw new CannotPlayException(game.BlockedBy.Message);
        if (!File.Exists(game.Path)) throw new CannotPlayException($"No encuentro «{game.Title}»: puede que se haya movido o borrado de la carpeta.");
        if (game.Console.Id == Consoles.PSP.Id) CheckPspImage(game);
        if (game.Console.Id == Consoles.PS1.Id)
        {
            InstallPs1Bios();
            CheckCueCompanions(game);
        }
        if (game.Console.IsMameCore) return PrepareMame(game);
        if (game.Console.Id == Consoles.MEGADRIVE.Id && Names.ExtensionOf(game.Path) == "zip") return MegaDrive.ExtractRom(game);
        return game.Path;
    }

    /** El núcleo de la PSP no da error con un archivo que no es de PSP: se cae la app. Por eso se mira antes. */
    private static void CheckPspImage(Game game)
    {
        var result = FileByteSource.With(game.Path, s => (PspImage.Result?)PspImage.Check(s)) ?? PspImage.Result.NotAnImage;
        if (result == PspImage.Result.Incomplete)
        {
            var missing = FileByteSource.With(game.Path, s => (long?)PspImage.MissingBytes(s)) ?? 0;
            throw new CannotPlayException($"«{game.Title}» está incompleto: le faltan unos {Math.Max(1, missing / (1024 * 1024))} MB " +
                                          "(la copia o la descarga se quedó a medias). Vuelve a copiarlo entero.");
        }
        if (result == PspImage.Result.NotPsp)
            throw new CannotPlayException($"«{game.Title}» no es un juego de PSP: parece de otra consola (PS1, PS2...)");
        if (result != PspImage.Result.Ok)
            throw new CannotPlayException($"«{game.Title}» no es una imagen de juego válida: puede estar estropeada o incompleta");
    }

    /** Copia la BIOS de PlayStation de la carpeta (si la hay) a la carpeta de sistema, donde la busca el núcleo. */
    private void InstallPs1Bios()
    {
        foreach (var f in _lastFiles)
        {
            if (!BiosFiles.IsPs1Bios(f.Name, f.Length)) continue;
            var target = Path.Combine(AppPaths.System, f.Name.ToLowerInvariant());
            try
            {
                if (File.Exists(target) && new FileInfo(target).Length == f.Length) continue;
                Directory.CreateDirectory(AppPaths.System);
                File.Copy(f.FullName, target, true);
            }
            catch (Exception)
            {
                // sin ella funciona igualmente, con la BIOS de emergencia
            }
        }
    }

    /** Los .bin que nombra un .cue tienen que estar a su lado: si falta alguno se avisa en vez de dejar fallar al núcleo. */
    private static void CheckCueCompanions(Game game)
    {
        if (Names.ExtensionOf(game.FileName) != "cue") return;
        string text;
        try
        {
            using var stream = File.OpenRead(game.Path);
            var buffer = new byte[Math.Min(stream.Length, 262144)];
            var n = stream.Read(buffer, 0, buffer.Length);
            text = System.Text.Encoding.Latin1.GetString(buffer, 0, n);
        }
        catch (Exception)
        {
            return;
        }
        var dir = Path.GetDirectoryName(game.Path)!;
        var siblings = Directory.EnumerateFiles(dir).Select(Path.GetFileName).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var missing = CueSheet.Files(text).Where(f => !siblings.Contains(f)).ToList();
        if (missing.Count > 0)
            throw new CannotPlayException($"Faltan archivos de «{game.Title}» junto a su .cue: {string.Join(", ", missing)}. Tienen que estar en la misma carpeta.");
    }

    /**
     * MAME busca la BIOS y el «padre» junto al .zip del juego. Si ya están en la misma carpeta se abre ahí mismo; si están
     * en otra subcarpeta, se copian el juego y esos .zip a la caché de la app (solo la primera vez tarda).
     */
    private string PrepareMame(Game game)
    {
        var catalog = _mame.Value;
        var needed = MameSupport.Chain(game.FileName, catalog).Skip(1).ToHashSet();
        if (needed.Count == 0) return game.Path;
        var dir = Path.GetDirectoryName(game.Path)!;
        var allHere = needed.All(n => File.Exists(Path.Combine(dir, n + ".zip")));
        if (allHere) return game.Path;

        var cache = Path.Combine(AppPaths.Cache, "mame");
        Directory.CreateDirectory(cache);
        var main = CopyIfChanged(game.Path, Path.Combine(cache, Names.SafeFileName(game.FileName)));
        foreach (var other in Last.Games.Where(g => g.Console.IsMameCore))
        {
            if (other.Id == game.Id || other.SizeBytes > MameMaxDependencyBytes) continue;
            if (!needed.Contains(MameSupport.SetName(other.FileName))) continue;
            try
            {
                CopyIfChanged(other.Path, Path.Combine(cache, Names.SafeFileName(other.FileName)));
            }
            catch (Exception)
            {
                // si uno falla, el juego puede funcionar igualmente sin él
            }
        }
        return main;
    }

    private static string CopyIfChanged(string source, string target)
    {
        var s = new FileInfo(source);
        var t = new FileInfo(target);
        if (!t.Exists || t.Length != s.Length || Math.Abs((t.LastWriteTimeUtc - s.LastWriteTimeUtc).TotalSeconds) > 2)
        {
            File.Copy(source, target + ".tmp", true);
            File.Move(target + ".tmp", target, true);
            File.SetLastWriteTimeUtc(target, s.LastWriteTimeUtc);
        }
        return target;
    }

    /** Por qué no arrancó un juego de MAME (el núcleo solo dice que falló), mirando su .zip y su carpeta. */
    public string? ExplainLoadFailure(Game game, string romPath)
    {
        if (!game.Console.IsMameCore) return null;
        List<string> entries;
        try
        {
            using var zip = System.IO.Compression.ZipFile.OpenRead(romPath);
            entries = zip.Entries.Select(e => e.FullName).ToList();
        }
        catch (Exception)
        {
            entries = [];
        }
        var folder = Directory.EnumerateFiles(Path.GetDirectoryName(romPath)!).Select(Path.GetFileName).OfType<string>().ToList();
        return MameSupport.Explain(game.Title, game.FileName, _mame.Value, entries, folder);
    }

    // ---------------------------------------------------------------- lo que se recuerda de cada juego

    public void MarkPlayed(Game game) => _state.Update(s => s.Jugado[game.Id] = DateTimeOffset.Now.ToUnixTimeMilliseconds());

    public bool HasFailed(string gameId) => State.Fallos.Contains(gameId);

    /** Anota que se va a abrir un juego: si la app se cae mientras tanto, al volver se dice cuál fue. */
    public void MarkPlaying(string gameId) => _state.Update(s =>
    {
        s.Jugando = gameId;
        s.JugandoHora = DateTimeOffset.Now.ToUnixTimeMilliseconds();
    });

    /** El juego se cerró con normalidad. */
    public void ClearPlaying() => _state.Update(s =>
    {
        s.Jugando = null;
        s.JugandoHora = 0;
    });

    /** Si la última vez la app se cerró de golpe con un juego abierto, devuelve cuál (y lo pasa a «modo seguro»). */
    public (string Id, string Console, string Title)? TakeCrashedGame()
    {
        var id = State.Jugando;
        if (id == null) return null;
        _state.Update(s =>
        {
            s.Jugando = null;
            s.JugandoHora = 0;
            s.Fallos.Add(id);
        });
        var slash = id.IndexOf('/');
        var console = Consoles.ById(slash > 0 ? id[..slash] : id);
        if (console == null) return null;
        var file = id[(slash + 1)..];
        var title = console.IsMameCore ? MameTitles.TitleOf(file, _mame.Value) : Names.TitleFromFileName(file);
        return (id, console.Name, title);
    }

    /** Marca o desmarca un juego como favorito. Devuelve si ha quedado como favorito. */
    public bool ToggleFavorite(string gameId)
    {
        var now = false;
        _state.Update(s => now = s.Favoritos.Add(gameId) || !s.Favoritos.Remove(gameId));
        return now;
    }

    /** Borra un juego de la biblioteca interna (las demos) y sus partidas. Los de la carpeta no se tocan nunca. */
    public void Delete(Game game)
    {
        if (!game.IsInternal) return;
        try { File.Delete(game.Path); } catch (Exception) { }
        GameSaves.DeleteAllFor(game.Id);
        _state.Update(s =>
        {
            s.Jugado.Remove(game.Id);
            s.Favoritos.Remove(game.Id);
            if (game.IsDemo) s.DemosEliminadas.Add(game.Console.Id);
        });
    }
}
