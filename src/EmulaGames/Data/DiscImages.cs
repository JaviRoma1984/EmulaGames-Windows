using System.Text;

namespace EmulaGames.Data;

/** Lo mínimo para mirar una imagen: su tamaño y leer un trozo en cualquier punto. */
public interface IByteSource
{
    long Size { get; }

    /** [length] bytes desde [offset], o null si no se pueden leer enteros. */
    byte[]? Read(long offset, int length);
}

/** Un archivo del disco abierto solo para leer. */
public sealed class FileByteSource(string path) : IByteSource, IDisposable
{
    private readonly FileStream _stream = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1, FileOptions.RandomAccess);

    public long Size => _stream.Length;

    public byte[]? Read(long offset, int length)
    {
        if (offset < 0 || length < 0 || offset + length > Size) return null;
        var buffer = new byte[length];
        _stream.Position = offset;
        var done = 0;
        while (done < length)
        {
            var n = _stream.Read(buffer, done, length - done);
            if (n <= 0) return null;
            done += n;
        }
        return buffer;
    }

    public void Dispose() => _stream.Dispose();

    /** Abre [path], hace [block] y lo cierra; null si no se puede leer. */
    public static T? With<T>(string path, Func<IByteSource, T> block)
    {
        try
        {
            using var source = new FileByteSource(path);
            return block(source);
        }
        catch (Exception)
        {
            return default;
        }
    }
}

/** Lo mínimo de una imagen ISO 9660 para saber qué lleva en su carpeta raíz (sectores de 2048 bytes). */
public static class Iso9660
{
    public sealed record Entry(string Name, long Extent, long Size, bool IsDirectory);

    private const int Sector = 2048;
    private const int MaxEntries = 50_000;

    public static List<Entry>? RootEntries(IByteSource source)
    {
        var pvd = source.Read(16L * Sector, Sector);
        if (pvd == null || pvd[0] != 1 || Encoding.Latin1.GetString(pvd, 1, 5) != "CD001") return null;
        return EntriesAt(source, Le32(pvd, 156 + 2), Le32(pvd, 156 + 10));
    }

    public static List<Entry>? EntriesAt(IByteSource source, long extent, long dirSize)
    {
        if (extent <= 0 || dirSize <= 0 || dirSize > 1L << 20) return null;
        var dir = source.Read(extent * Sector, (int)dirSize);
        if (dir == null) return null;
        var output = new List<Entry>();
        var pos = 0;
        while (pos < dir.Length)
        {
            var recordLength = dir[pos];
            if (recordLength == 0)
            {
                pos = (pos / Sector + 1) * Sector; // relleno hasta el final del sector
                continue;
            }
            if (pos + 33 > dir.Length) break;
            var nameLength = dir[pos + 32];
            if (pos + 33 + nameLength <= dir.Length)
            {
                var flags = dir[pos + 25];
                var name = Encoding.Latin1.GetString(dir, pos + 33, nameLength);
                var semi = name.IndexOf(';');
                if (semi >= 0) name = name[..semi];
                output.Add(new Entry(name, Le32(dir, pos + 2), Le32(dir, pos + 10), (flags & 2) != 0));
            }
            pos += recordLength;
        }
        return output;
    }

    /** Dónde acaba el último archivo o carpeta de la imagen (si es más allá del final del archivo, está cortada). */
    public static long? DataEnd(IByteSource source)
    {
        var root = RootEntries(source);
        if (root == null) return null;
        long end = 0;
        var visited = 0;
        var seen = new HashSet<long>();
        var pending = new Stack<Entry>(root);
        while (pending.Count > 0 && visited < MaxEntries)
        {
            var entry = pending.Pop();
            if (entry.Name is "\0" or "\u0001") continue; // «.» y «..»
            visited++;
            end = Math.Max(end, entry.Extent * Sector + entry.Size);
            if (entry.IsDirectory && seen.Add(entry.Extent))
            {
                var children = EntriesAt(source, entry.Extent, entry.Size);
                if (children != null) foreach (var c in children) pending.Push(c);
            }
        }
        return end;
    }

    public static byte[]? ReadFile(IByteSource source, Entry entry, int max)
    {
        var length = (int)Math.Min(entry.Size, max);
        return length <= 0 ? [] : source.Read(entry.Extent * Sector, length);
    }

    internal static long Le32(byte[] b, int at) =>
        (uint)(b[at] | (b[at + 1] << 8) | (b[at + 2] << 16) | (b[at + 3] << 24));
}

/**
 * Comprobación previa de un juego de PSP. Con un archivo que no es de PSP (una imagen de PS1 o de PS2, un archivo
 * estropeado o a medias...) el núcleo no da error: se cae la app entera. Por eso se mira antes de abrirlo.
 */
public static class PspImage
{
    public enum Result { Ok, NotAnImage, NotPsp, Incomplete }

    private const int Sector = 2048;

    public static Result Check(IByteSource source)
    {
        var head = source.Read(0, 4);
        if (head == null) return Result.NotAnImage;
        if (head is [0, 0x50, 0x42, 0x50]) return CheckPbp(source);
        if (head is [0x43, 0x49, 0x53, 0x4F]) return Result.Ok; // «CISO»

        var root = Iso9660.RootEntries(source);
        if (root == null) return Result.NotAnImage;
        if (root.Any(e => e.Name.Equals("PSP_GAME", StringComparison.OrdinalIgnoreCase)))
            return MissingBytes(source) > 0 ? Result.Incomplete : Result.Ok;
        return Result.NotPsp;
    }

    /** Cuántos bytes le faltan al archivo para tener todo lo que dice su índice; 0 si está entero o no se sabe. */
    public static long MissingBytes(IByteSource source)
    {
        var end = Iso9660.DataEnd(source);
        if (end == null) return 0;
        var missing = end.Value - source.Size;
        return missing > 2L * Sector ? missing : 0;
    }

    /** Un EBOOT.PBP de PS1 «de la tienda de PSP» lleva dentro «PSISOIMG» o «PSTITLEIMG». */
    private static Result CheckPbp(IByteSource source)
    {
        var header = source.Read(0, 40);
        if (header == null) return Result.NotAnImage;
        var psar = Iso9660.Le32(header, 36);
        if (psar >= 40 && psar < source.Size - 12)
        {
            var sig = source.Read(psar, 12);
            var text = sig == null ? "" : Encoding.Latin1.GetString(sig);
            if (text.StartsWith("PSISOIMG") || text.StartsWith("PSTITLEIMG")) return Result.NotPsp;
        }
        return Result.Ok;
    }
}

/**
 * Mira DENTRO de una imagen de disco para saber de qué consola es: .iso, .chd, .pbp y .cso los usan la PSP, la
 * PlayStation y la PlayStation 2 (que no se emula, pero sus discos se reconocen para no confundirlos).
 */
public static class DiscSniffer
{
    public enum Kind { Psp, Ps1, Ps2, Unknown }

    /** Sube cuando cambia cómo se reconocen los discos: lo recordado de antes se vuelve a mirar. */
    public const int Version = 2;

    public static readonly HashSet<string> Extensions = ["iso", "chd", "pbp", "cso"];

    private const long UmdMaxBytes = 2_000_000_000L;

    public static Kind Sniff(string extension, IByteSource source) => extension.ToLowerInvariant() switch
    {
        "cue" => CueIsPs1(source) ? Kind.Ps1 : Kind.Unknown,
        "pbp" => PspImage.Check(source) switch
        {
            PspImage.Result.Ok => Kind.Psp,
            PspImage.Result.NotPsp => Kind.Ps1,
            _ => Kind.Unknown,
        },
        "chd" => SniffChd(source),
        "cso" => SniffCso(source),
        "iso" => SniffIso(source),
        _ => Kind.Unknown,
    };

    private static Kind SniffChd(IByteSource source)
    {
        var h = source.Read(0, 124);
        if (h == null || Encoding.Latin1.GetString(h, 0, 8) != "MComprHD") return Kind.Unknown;
        if (Be32(h, 12) != 5) return Kind.Unknown;
        return Be32(h, 60) switch
        {
            2448 => FirstTrackType(source, h) is { } type && !type.StartsWith("MODE2", StringComparison.OrdinalIgnoreCase) ? Kind.Unknown : Kind.Ps1,
            2048 => Kind.Ps2,
            _ => Kind.Unknown,
        };
    }

    /**
     * El tipo de la primera pista de un CD en .chd («MODE2_RAW», «MODE1_RAW», «AUDIO»...), de la lista de pistas que el
     * .chd guarda sin comprimir. Los discos de PlayStation llevan los datos en MODE2; uno en MODE1 es de otra consola
     * (NEO-GEO CD, Mega-CD, PC Engine CD...). Null si no trae la lista.
     */
    private static string? FirstTrackType(IByteSource source, byte[] header)
    {
        var meta = (long)((ulong)Be32(header, 48) << 32 | (ulong)Be32(header, 52));
        for (var i = 0; meta > 0 && i < 200; i++)
        {
            var e = source.Read(meta, 16);
            if (e == null) return null;
            var tag = Encoding.Latin1.GetString(e, 0, 4);
            var length = (e[5] << 16) | (e[6] << 8) | e[7];
            var next = (long)((ulong)Be32(e, 8) << 32 | (ulong)Be32(e, 12));
            if (tag is "CHT2" or "CHTR" && length is > 0 and < 1024)
            {
                var text = source.Read(meta + 16, length) is { } data ? Encoding.Latin1.GetString(data).TrimEnd('\0') : "";
                if (TrackField(text, "TRACK") == "1") return TrackField(text, "TYPE");
            }
            meta = next;
        }
        return null;
    }

    private static string? TrackField(string text, string name)
    {
        foreach (var part in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            if (part.StartsWith(name + ":", StringComparison.Ordinal)) return part[(name.Length + 1)..];
        return null;
    }

    /** Una hoja de pistas .cue es de PlayStation si su primera pista es de datos MODE2 (o si no dice el tipo). */
    public static bool CueIsPs1(IByteSource source)
    {
        var bytes = source.Read(0, (int)Math.Min(source.Size, 64 * 1024));
        if (bytes == null) return true;
        return CueIsPs1(Encoding.Latin1.GetString(bytes));
    }

    public static bool CueIsPs1(string cue)
    {
        var track = cue.Split('\n').Select(l => l.Trim().ToUpperInvariant()).FirstOrDefault(l => l.StartsWith("TRACK "));
        return track == null || !track.Contains("MODE1");
    }

    private static Kind SniffCso(IByteSource source)
    {
        var h = source.Read(0, 16);
        if (h == null || Encoding.Latin1.GetString(h, 0, 4) != "CISO") return Kind.Unknown;
        var total = BitConverter.ToInt64(h, 8);
        return total > UmdMaxBytes ? Kind.Ps2 : Kind.Psp;
    }

    private static Kind SniffIso(IByteSource source)
    {
        var root = Iso9660.RootEntries(source);
        if (root == null) return Kind.Unknown;
        if (root.Any(e => e.IsDirectory && e.Name.Equals("PSP_GAME", StringComparison.OrdinalIgnoreCase))) return Kind.Psp;
        var cnf = root.FirstOrDefault(e => !e.IsDirectory && e.Name.Equals("SYSTEM.CNF", StringComparison.OrdinalIgnoreCase));
        if (cnf == null) return Kind.Unknown;
        var bytes = Iso9660.ReadFile(source, cnf, 2048);
        if (bytes == null) return Kind.Unknown;
        var text = Encoding.Latin1.GetString(bytes).ToUpperInvariant();
        return text.Contains("BOOT2") ? Kind.Ps2 : text.Contains("BOOT") ? Kind.Ps1 : Kind.Unknown;
    }

    private static long Be32(byte[] b, int at) => (uint)((b[at] << 24) | (b[at + 1] << 16) | (b[at + 2] << 8) | b[at + 3]);
}

/** Qué archivos de datos (.bin) nombra una hoja de pistas (.cue) de PlayStation. */
public static class CueSheet
{
    private static readonly System.Text.RegularExpressions.Regex FileLine =
        new(@"^\s*FILE\s+(?:""([^""]+)""|(\S+))\s+\S+\s*$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

    public static List<string> Files(string cue) =>
        cue.Split('\n')
            .Select(l => FileLine.Match(l.TrimEnd('\r')))
            .Where(m => m.Success)
            .Select(m => m.Groups[1].Success && m.Groups[1].Value.Length > 0 ? m.Groups[1].Value : m.Groups[2].Value)
            .Select(f => f[(f.LastIndexOfAny(['/', '\\']) + 1)..])
            .Where(f => f.Trim().Length > 0)
            .Distinct()
            .ToList();
}

/**
 * La BIOS de PlayStation es el firmware de la consola (derechos de Sony): ni se incluye ni se descarga. Si el
 * usuario la pone en su carpeta de juegos, se reconoce por nombre y tamaño y se copia a donde la busca el núcleo.
 */
public static class BiosFiles
{
    private const long Ps1Size = 524_288L;

    public static bool IsPs1Bios(string fileName, long size)
    {
        var name = fileName.ToLowerInvariant();
        var ext = Names.ExtensionOf(name);
        var dot = name.LastIndexOf('.');
        var baseName = dot > 0 ? name[..dot] : name;
        return (baseName.StartsWith("scph") || baseName.Contains("bios")) && ext == "bin" && size == Ps1Size;
    }

    /** ¿Es un archivo de apoyo (BIOS, datos de un .cue...) que no debe salir como «archivo sin reconocer»? */
    public static bool IsSupport(string fileName, long size) =>
        IsPs1Bios(fileName, size) || Names.ExtensionOf(fileName) is "bin" or "img" or "sub" or "ccd" or "mds" or "mdf" or "sbi" or "m3u";
}
