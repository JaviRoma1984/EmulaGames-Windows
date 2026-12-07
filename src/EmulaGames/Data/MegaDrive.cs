using System.IO.Compression;
using System.Text;

namespace EmulaGames.Data;

/** Cartuchos de Mega Drive: reconocer un .bin de verdad y sacar la ROM de un .zip (el emulador no abre .zip). */
public static class MegaDrive
{
    private static readonly string[] RomExtensions = ["md", "gen", "smd", "bin"];
    private const long MaxRomBytes = 16L * 1024 * 1024;

    /**
     * ¿Lleva la cabecera de Sega («SEGA» en la línea del byte 0x100: «SEGA MEGA DRIVE», « SEGA GENESIS»...)? Así se
     * distingue un cartucho .bin de una pista .bin de un disco de PlayStation.
     */
    public static bool HasSegaHeader(ReadOnlySpan<byte> start) =>
        start.Length >= 0x110 && Encoding.ASCII.GetString(start.Slice(0x100, 16)).Contains("SEGA");

    /**
     * ¿Parece un cartucho? Un .bin, solo con la cabecera de Sega (si no, es una pista de disco). Un .md, con la cabecera o
     * con datos binarios: así un «README.md» (texto, sin ningún byte cero) no sale como juego. .gen y .smd, siempre.
     */
    public static bool LooksLikeRom(ReadOnlySpan<byte> head, string ext) => ext switch
    {
        "bin" => HasSegaHeader(head),
        "md" => HasSegaHeader(head) || (head.Length >= 0x200 && head.Contains((byte)0)),
        _ => true,
    };

    public static bool IsRom(string path)
    {
        try
        {
            var info = new FileInfo(path);
            if (info.Length > MaxRomBytes || info.Length < 0x200) return false;
            using var stream = File.OpenRead(path);
            var head = new byte[0x1000];
            var read = stream.ReadAtLeast(head, head.Length, throwOnEndOfStream: false);
            return LooksLikeRom(head.AsSpan(0, read), Names.ExtensionOf(path));
        }
        catch (Exception)
        {
            return false;
        }
    }

    /**
     * El nombre de la ROM de Mega Drive que hay dentro de un .zip, o null si no es un .zip de Mega Drive: tiene que
     * llevar un solo archivo .md/.gen/.smd/.bin (los de MAME llevan muchos) y, si es .bin, con la cabecera de Sega.
     */
    public static string? RomInZip(string zipPath)
    {
        try
        {
            using var zip = ZipFile.OpenRead(zipPath);
            var files = zip.Entries.Where(e => !e.FullName.EndsWith('/')).ToList();
            if (files.Count != 1) return null;
            var entry = files[0];
            var ext = Names.ExtensionOf(entry.Name);
            if (!RomExtensions.Contains(ext) || entry.Length > MaxRomBytes) return null;
            if (ext is "gen" or "smd") return entry.FullName;
            using var stream = entry.Open();
            var head = new byte[0x1000];
            var read = stream.ReadAtLeast(head, head.Length, throwOnEndOfStream: false);
            return LooksLikeRom(head.AsSpan(0, read), ext) ? entry.FullName : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /** Saca la ROM del .zip a la caché de la app (solo la primera vez) y devuelve su ruta. */
    public static string ExtractRom(Game game)
    {
        var inner = RomInZip(game.Path) ?? throw new CannotPlayException($"«{game.Title}» no es un .zip de Mega Drive válido");
        var dir = Path.Combine(AppPaths.Cache, "md");
        Directory.CreateDirectory(dir);
        var target = Path.Combine(dir, Names.SafeFileName(Path.GetFileNameWithoutExtension(game.FileName)) + "." + Names.ExtensionOf(inner));
        var source = new FileInfo(game.Path);
        if (File.Exists(target) && File.GetLastWriteTimeUtc(target) >= source.LastWriteTimeUtc) return target;
        using (var zip = ZipFile.OpenRead(game.Path))
            zip.GetEntry(inner)!.ExtractToFile(target + ".tmp", true);
        File.Move(target + ".tmp", target, true);
        return target;
    }
}
