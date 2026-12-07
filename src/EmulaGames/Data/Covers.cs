using System.Collections.Concurrent;
using System.Globalization;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using EmulaGames.Libretro;

namespace EmulaGames.Data;

/**
 * Carátulas de los juegos. Primero una imagen tuya junto al juego («Juego.png» al lado de «Juego.gb», o en una
 * subcarpeta «caratulas»); si no hay, la de la colección libre de libretro (la que usa RetroArch, en GitHub:
 * github.com/libretro-thumbnails). Lo bajado se guarda en %LOCALAPPDATA%\EmulaGames\caratulas y no se vuelve a pedir.
 */
public static partial class Covers
{
    private static readonly string[] ImageExtensions = [".png", ".jpg", ".jpeg", ".bmp"];
    private static readonly TimeSpan IndexLife = TimeSpan.FromDays(30);

    /** Repositorios de libretro-thumbnails de cada consola, por orden de preferencia. */
    public static string[] ReposOf(ConsoleDef c) => c.Id switch
    {
        "gb" => ["Nintendo_-_Game_Boy"],
        "gbc" => ["Nintendo_-_Game_Boy_Color", "Nintendo_-_Game_Boy"],
        "gba" => ["Nintendo_-_Game_Boy_Advance"],
        "ps1" => ["Sony_-_PlayStation"],
        "psp" => ["Sony_-_PlayStation_Portable"],
        "mame" => ["MAME"],
        "md" => ["Sega_-_Mega_Drive_-_Genesis"],
        "neogeo" => ["SNK_-_Neo_Geo", "MAME"],
        _ => [],
    };

    // ---------------------------------------------------------------- 1) imagen tuya

    /** Una imagen con el mismo nombre que el juego, a su lado o en una subcarpeta «caratulas» / «covers». */
    public static string? FindLocal(Game game, string? gamesFolder)
    {
        var stem = Path.GetFileNameWithoutExtension(game.FileName);
        var dir = Path.GetDirectoryName(game.Path);
        var places = new List<string>();
        if (dir != null) places.AddRange([dir, Path.Combine(dir, "caratulas"), Path.Combine(dir, "covers")]);
        if (gamesFolder != null) places.AddRange([Path.Combine(gamesFolder, "caratulas"), Path.Combine(gamesFolder, "covers")]);
        foreach (var place in places.Distinct(StringComparer.OrdinalIgnoreCase))
        foreach (var ext in ImageExtensions)
        {
            var path = Path.Combine(place, stem + ext);
            if (File.Exists(path)) return path;
        }
        return null;
    }

    // ---------------------------------------------------------------- 2) colección de libretro

    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var http = new HttpClient { Timeout = TimeSpan.FromSeconds(25) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("EmulaGames/1.0");
        return http;
    }

    /** La lista de nombres de cada colección se lee de una en una; imágenes bajando a la vez, como mucho 4. */
    private static readonly SemaphoreSlim IndexLock = new(1, 1);
    private static readonly SemaphoreSlim Downloads = new(4, 4);
    private static readonly ConcurrentDictionary<string, List<string>> Indexes = new();

    /** Si GitHub no contesta (sin conexión o demasiadas consultas seguidas), no se le vuelve a preguntar en 5 minutos. */
    private static readonly ConcurrentDictionary<string, DateTime> IndexFailed = new();
    private static readonly TimeSpan RetryAfter = TimeSpan.FromMinutes(5);

    /** Las carátulas que se están bajando ahora: si el juego elegido ya se baja de fondo, se espera a esa misma descarga. */
    private static readonly ConcurrentDictionary<string, Task<string?>> InFlight = new();

    /** El nombre con que se busca: el del archivo (con sus etiquetas de región) o, en MAME y NEO-GEO, su descripción. */
    public static string SearchName(Game game)
    {
        if (game.Console.IsMameCore)
            return MameCatalog.Get()?.Description(MameSupport.SetName(game.FileName)) ?? game.Title;
        return Path.GetFileNameWithoutExtension(game.FileName);
    }

    /** La carátula de [game] de internet (ya bajada o bajándola ahora). Null si no hay o no hay conexión. */
    public static async Task<string?> FindOnlineAsync(Game game, CancellationToken ct = default)
    {
        var dir = Path.Combine(AppPaths.Covers, game.Console.Id);
        var key = Names.SafeKey(game.FileName);
        var cached = Path.Combine(dir, key + ".png");
        if (File.Exists(cached)) return cached;
        var none = Path.Combine(dir, key + ".sin");
        var wanted = SearchName(game);
        if (File.Exists(none) && DateTime.UtcNow - File.GetLastWriteTimeUtc(none) < IndexLife && ReadNone(none) == NoneMark(wanted)) return null;

        // Una sola descarga por juego, aunque la pidan a la vez el juego elegido y la descarga de fondo.
        var mine = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var task = InFlight.GetOrAdd(cached, mine.Task);
        if (task == mine.Task) _ = RunFetchAsync(mine, game, wanted, dir, cached, none);
        return await task.WaitAsync(ct);
    }

    /**
     * Baja de fondo las carátulas que faltan de [games] (los de la consola abierta, empezando por el elegido), 3 a la vez,
     * para que al elegir un juego ya esté. El juego elegido no espera a estas: su búsqueda va aparte y pasa delante.
     */
    public static async Task PrefetchAsync(IReadOnlyList<Game> games, string? gamesFolder, CancellationToken ct)
    {
        try
        {
            var options = new ParallelOptions { MaxDegreeOfParallelism = 3, CancellationToken = ct };
            await Parallel.ForEachAsync(games, options, async (game, token) =>
            {
                if (game.IsDemo || FindLocal(game, gamesFolder) != null) return;
                await FindOnlineAsync(game, token);
            });
        }
        catch (OperationCanceledException)
        {
            // se cerró la consola o se cambió de consola
        }
        catch (Exception e)
        {
            AppLog.Write("Carátulas de fondo: " + e.Message);
        }
    }

    private static async Task RunFetchAsync(TaskCompletionSource<string?> done, Game game, string wanted, string dir, string cached, string none)
    {
        string? result = null;
        try
        {
            result = await FetchAsync(game, wanted, dir, cached, none);
        }
        catch (Exception e)
        {
            AppLog.Write($"No se pudo bajar la carátula de «{game.Title}»: {e.Message}");
        }
        finally
        {
            InFlight.TryRemove(cached, out _);
            done.SetResult(result);
        }
    }

    private static async Task<string?> FetchAsync(Game game, string wanted, string dir, string cached, string none)
    {
        if (File.Exists(cached)) return cached;
        foreach (var repo in ReposOf(game.Console))
        {
            var names = await IndexAsync(repo);
            if (names == null) return null; // sin conexión: se probará otra vez
            var best = BestMatch(wanted, names);
            if (best == null) continue;
            byte[]? bytes;
            await Downloads.WaitAsync();
            try
            {
                bytes = await DownloadAsync(repo, best, CancellationToken.None);
            }
            finally
            {
                Downloads.Release();
            }
            if (bytes == null) return null;
            Directory.CreateDirectory(dir);
            await File.WriteAllBytesAsync(cached + ".tmp", bytes);
            File.Move(cached + ".tmp", cached, true);
            AppLog.Write($"Carátula de «{game.Title}»: {repo}/{best}");
            return cached;
        }
        Directory.CreateDirectory(dir);
        await File.WriteAllTextAsync(none, NoneMark(wanted)); // no hay: no se vuelve a buscar en un mes
        return null;
    }

    /**
     * Lo que se apunta cuando un juego no tiene carátula: el nombre buscado y la versión de la comparación de nombres.
     * Si la comparación mejora (o el nombre cambia), se vuelve a buscar sin esperar al mes.
     */
    private const int MatchVersion = 3;

    private static string NoneMark(string wanted) => $"v{MatchVersion}|{wanted}";

    private static string ReadNone(string file)
    {
        try { return File.ReadAllText(file); }
        catch (IOException) { return ""; }
    }

    /** Los nombres de todas las carátulas de un repositorio (sin «.png»), guardados un mes. */
    private static async Task<List<string>?> IndexAsync(string repo)
    {
        if (Indexes.TryGetValue(repo, out var known)) return known;
        await IndexLock.WaitAsync();
        try
        {
            if (Indexes.TryGetValue(repo, out known)) return known;
            if (IndexFailed.TryGetValue(repo, out var failed) && DateTime.UtcNow - failed < RetryAfter) return null;
            var names = await ReadIndexAsync(repo);
            if (names == null) IndexFailed[repo] = DateTime.UtcNow;
            return names;
        }
        finally
        {
            IndexLock.Release();
        }
    }

    private static async Task<List<string>?> ReadIndexAsync(string repo)
    {
        var ct = CancellationToken.None;
        var file = Path.Combine(AppPaths.Covers, "indices", repo + ".txt");
        var info = new FileInfo(file);
        if (info.Exists && DateTime.UtcNow - info.LastWriteTimeUtc < IndexLife)
            return Indexes[repo] = (await File.ReadAllLinesAsync(file, ct)).Where(l => l.Length > 0).ToList();
        try
        {
            // Dos consultas a GitHub: la raíz del repositorio y la carpeta «Named_Boxarts» (las carátulas de las cajas).
            var root = await GetJsonAsync($"https://api.github.com/repos/libretro-thumbnails/{repo}/git/trees/HEAD", ct);
            var boxes = root.GetProperty("tree").EnumerateArray().FirstOrDefault(t => t.GetProperty("path").GetString() == "Named_Boxarts");
            if (boxes.ValueKind == JsonValueKind.Undefined) return Indexes[repo] = [];
            var tree = await GetJsonAsync($"https://api.github.com/repos/libretro-thumbnails/{repo}/git/trees/{boxes.GetProperty("sha").GetString()}", ct);
            var names = tree.GetProperty("tree").EnumerateArray()
                .Select(t => t.GetProperty("path").GetString() ?? "")
                .Where(p => p.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
                .Select(p => p[..^4])
                .ToList();
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            await File.WriteAllLinesAsync(file, names, ct);
            return Indexes[repo] = names;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException or KeyNotFoundException or InvalidOperationException)
        {
            AppLog.Write($"No se pudo leer la lista de carátulas de {repo}: {e.Message}");
            // Mejor una lista vieja que ninguna.
            return info.Exists ? Indexes[repo] = (await File.ReadAllLinesAsync(file, ct)).Where(l => l.Length > 0).ToList() : null;
        }
    }

    private static async Task<JsonElement> GetJsonAsync(string url, CancellationToken ct)
    {
        using var response = await Http.GetAsync(url, ct);
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
        return doc.RootElement.Clone();
    }

    /** Baja la imagen [name]. Algunas son «enlaces» a otra (en el repositorio, un texto con la ruta): se sigue el enlace. */
    private static async Task<byte[]?> DownloadAsync(string repo, string name, CancellationToken ct, int depth = 0)
    {
        var url = $"https://raw.githubusercontent.com/libretro-thumbnails/{repo}/HEAD/Named_Boxarts/{Uri.EscapeDataString(name)}.png";
        using var response = await Http.GetAsync(url, ct);
        if (!response.IsSuccessStatusCode) return null;
        var bytes = await response.Content.ReadAsByteArrayAsync(ct);
        if (IsImage(bytes)) return bytes;
        if (depth > 0 || bytes.Length > 512) return null;
        var target = Encoding.UTF8.GetString(bytes).Trim();
        var file = target[(target.LastIndexOf('/') + 1)..];
        return file.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ? await DownloadAsync(repo, file[..^4], ct, depth + 1) : null;
    }

    private static bool IsImage(byte[] b) =>
        b.Length > 8 && ((b[0] == 0x89 && b[1] == 0x50 && b[2] == 0x4E && b[3] == 0x47) || (b[0] == 0xFF && b[1] == 0xD8));

    // ---------------------------------------------------------------- parecido de nombres

    [GeneratedRegex(@"\([^)]*\)|\[[^\]]*\]")] private static partial Regex TagsRegex();
    [GeneratedRegex(@"[^a-z0-9]+")] private static partial Regex NotAlnum();
    [GeneratedRegex(@"\(([^)]*)\)")] private static partial Regex Parens();

    /**
     * «Legend of Zelda, The - Link's Awakening (Europe)» -> «legend of zelda links awakening». Un «1» al final no cuenta
     * («Sonic The Hedgehog 1» es «Sonic The Hedgehog»: la primera parte no lleva número).
     */
    public static string Normalize(string name)
    {
        // (libretro cambia & * / : ` < > ? \ | por «_» en los nombres de archivo: «&» y «and» no cuentan)
        var s = TagsRegex().Replace(name, " ").Replace("'", "").Replace("’", "");
        s = new string(s.Normalize(NormalizationForm.FormD).Where(ch => CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark).ToArray());
        var words = NotAlnum().Replace(s.ToLowerInvariant(), " ").Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Where(w => w is not ("the" or "and"))
            .Select(w => Roman.TryGetValue(w, out var n) ? n : w) // «Bloody Roar II» = «Bloody Roar 2»
            .ToList();
        if (words.Count >= 2 && words[^1] == "1") words.RemoveAt(words.Count - 1);
        return string.Join(' ', words);
    }

    /** Números romanos de las segundas partes (sin «i» ni «x», que también son palabras o letras de un título). */
    private static readonly Dictionary<string, string> Roman = new()
    {
        ["ii"] = "2", ["iii"] = "3", ["iv"] = "4", ["v"] = "5", ["vi"] = "6", ["vii"] = "7", ["viii"] = "8", ["ix"] = "9",
    };

    private static readonly (string Word, double Bonus)[] Regions =
        [("spain", 0.030), ("europe", 0.025), ("world", 0.020), ("usa", 0.015), ("japan", 0.005)];

    private static readonly string[] Unwanted = ["beta", "proto", "demo", "sample", "promo", "kiosk", "hack", "pirate", "unl"];

    /**
     * La carátula que mejor encaja con [wanted] entre [names]: el mismo título sin etiquetas o, si no hay, uno casi igual
     * (como mucho una palabra de más: «Pokemon Red» ~ «Pokemon - Red Version»). Entre las de varias regiones, la de la
     * región del archivo; si no la hay, España, Europa, Mundo, EE. UU. y Japón, por ese orden.
     */
    public static string? BestMatch(string wanted, IEnumerable<string> names)
    {
        var key = Normalize(wanted);
        if (key.Length == 0) return null;
        var words = key.Split(' ').ToHashSet();
        var wantedTags = string.Join(' ', Parens().Matches(wanted).Select(m => m.Groups[1].Value)).ToLowerInvariant();
        string? best = null;
        var bestScore = 0.0;
        foreach (var name in names)
        {
            var nk = Normalize(name);
            double score;
            if (nk == key) score = 1.0;
            else
            {
                var other = nk.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToHashSet();
                if (other.Count == 0) continue;
                var common = words.Count(other.Contains);
                score = (double)common / words.Union(other).Count();
                if (common == words.Count && words.Count >= 2 && other.Count - common == 1) score = Math.Max(score, 0.8);
                // El título sin el subtítulo: «Bloody Roar 2» ~ «Bloody Roar 2 - Bringer of the New Age».
                var dash = name.IndexOf(" - ", StringComparison.Ordinal);
                if (dash > 0 && Normalize(name[..dash]) == key) score = Math.Max(score, 0.85);
                if (score < 0.75) continue;
                score *= 0.95;
            }
            var tags = string.Join(' ', Parens().Matches(name).Select(m => m.Groups[1].Value)).ToLowerInvariant();
            var region = Regions.FirstOrDefault(r => wantedTags.Contains(r.Word) && tags.Contains(r.Word));
            score += region.Word != null ? 0.04 : Regions.Where(r => tags.Contains(r.Word)).Select(r => r.Bonus).DefaultIfEmpty(0).Max();
            if (Unwanted.Any(u => tags.Contains(u))) score -= 0.03;
            if (score > bestScore || (Math.Abs(score - bestScore) < 1e-9 && best != null && name.Length < best.Length))
            {
                bestScore = score;
                best = name;
            }
        }
        return best;
    }
}
