using System.IO.Compression;

namespace EmulaGames.Data;

/**
 * Lo que la app guarda de UN juego, en %APPDATA%\EmulaGames\Partidas\<juego>\:
 *  - auto.estado  -> estado completo del emulador (gzip), hecho al salir: al volver a abrir el juego continúa justo
 *                    donde se dejó.
 *  - bateria.sram -> la «memoria de pilas» del cartucho (las partidas que el propio juego guarda con su menú), como en la
 *                    consola original. En PlayStation es la tarjeta de memoria 1.
 * No hay botones de Guardar ni Cargar (igual que en EmulaGames Android).
 */
public sealed class GameSaves(string gameId)
{
    private readonly string _dir = AppPaths.SavesDir(gameId);

    private string AutoFile => Path.Combine(_dir, "auto.estado");
    private string SramFile => Path.Combine(_dir, "bateria.sram");

    /**
     * ¿Hay una partida autoguardada que valga para continuar? No vale si el cartucho se guardó DESPUÉS (continuar ahí
     * sería volver atrás).
     */
    public bool CanResume()
    {
        var auto = new FileInfo(AutoFile);
        if (!auto.Exists) return false;
        var sram = new FileInfo(SramFile);
        return !sram.Exists || sram.LastWriteTimeUtc <= auto.LastWriteTimeUtc.AddSeconds(2);
    }

    public void SaveAuto(byte[] state) => WriteAtomically(AutoFile, output =>
    {
        using var gz = new GZipStream(output, CompressionLevel.Fastest, leaveOpen: true);
        gz.Write(state);
    });

    /** El estado autoguardado, o null si no hay o está estropeado. */
    public byte[]? LoadAuto()
    {
        if (!File.Exists(AutoFile)) return null;
        try
        {
            using var input = new GZipStream(File.OpenRead(AutoFile), CompressionMode.Decompress);
            using var ms = new MemoryStream();
            input.CopyTo(ms);
            return ms.ToArray();
        }
        catch (Exception)
        {
            return null;
        }
    }

    /** Borra el autoguardado («Reiniciar juego»: al volver empieza desde el principio). */
    public void DeleteAuto()
    {
        try { File.Delete(AutoFile); } catch (Exception) { }
    }

    public byte[]? ReadSram()
    {
        var f = new FileInfo(SramFile);
        return f.Exists && f.Length > 0 ? File.ReadAllBytes(SramFile) : null;
    }

    public void WriteSram(byte[] data) => WriteAtomically(SramFile, output => output.Write(data));

    public static void DeleteAllFor(string gameId)
    {
        try { Directory.Delete(AppPaths.SavesDir(gameId), true); } catch (Exception) { }
    }

    /** Escribe a un temporal y lo renombra: si se corta a medias no se pierde la partida anterior. */
    private void WriteAtomically(string target, Action<Stream> write)
    {
        Directory.CreateDirectory(_dir);
        var tmp = target + ".tmp";
        using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            write(fs);
            fs.Flush(true);
        }
        File.Move(tmp, target, true);
    }
}
