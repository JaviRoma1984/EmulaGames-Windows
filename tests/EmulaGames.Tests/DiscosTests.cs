using System.Buffers.Binary;
using System.Text;
using EmulaGames.Data;

namespace EmulaGames.Tests;

public class DiscosTests
{
    private sealed class EnMemoria(byte[] bytes) : IByteSource
    {
        public long Size => bytes.Length;

        public byte[]? Read(long offset, int length) =>
            offset < 0 || offset + length > bytes.Length ? null : bytes.AsSpan((int)offset, length).ToArray();
    }

    /** Una imagen ISO 9660 mínima: el descriptor del volumen y una carpeta raíz con [entradas]. */
    private static byte[] Iso(params (string Nombre, bool Carpeta)[] entradas)
    {
        const int sector = 2048;
        var iso = new byte[sector * 20];
        var pvd = 16 * sector;
        iso[pvd] = 1;
        Encoding.ASCII.GetBytes("CD001").CopyTo(iso, pvd + 1);
        BinaryPrimitives.WriteInt32LittleEndian(iso.AsSpan(pvd + 156 + 2), 18); // la raíz está en el sector 18
        BinaryPrimitives.WriteInt32LittleEndian(iso.AsSpan(pvd + 156 + 10), sector);
        var pos = 18 * sector;
        foreach (var (nombre, carpeta) in entradas)
        {
            var name = Encoding.ASCII.GetBytes(nombre);
            var len = 33 + name.Length + (name.Length % 2 == 0 ? 1 : 0);
            iso[pos] = (byte)len;
            BinaryPrimitives.WriteInt32LittleEndian(iso.AsSpan(pos + 2), 19);
            BinaryPrimitives.WriteInt32LittleEndian(iso.AsSpan(pos + 10), 64);
            iso[pos + 25] = (byte)(carpeta ? 2 : 0);
            iso[pos + 32] = (byte)name.Length;
            name.CopyTo(iso, pos + 33);
            pos += len;
        }
        Encoding.ASCII.GetBytes("BOOT = cdrom:\\SLES_123.45;1\r\n").CopyTo(iso, 19 * sector);
        return iso;
    }

    [Fact]
    public void UnaIsoConPspGameEsDePsp() =>
        Assert.Equal(DiscSniffer.Kind.Psp, DiscSniffer.Sniff("iso", new EnMemoria(Iso(("PSP_GAME", true), ("UMD_DATA.BIN;1", false)))));

    [Fact]
    public void UnaIsoConSystemCnfYBootEsDePs1() =>
        Assert.Equal(DiscSniffer.Kind.Ps1, DiscSniffer.Sniff("iso", new EnMemoria(Iso(("SYSTEM.CNF;1", false)))));

    [Fact]
    public void UnaCsoPequenaEsDePsp()
    {
        var cso = new byte[64];
        Encoding.ASCII.GetBytes("CISO").CopyTo(cso, 0);
        BitConverter.GetBytes(900_000_000L).CopyTo(cso, 8);
        Assert.Equal(DiscSniffer.Kind.Psp, DiscSniffer.Sniff("cso", new EnMemoria(cso)));
    }

    [Fact]
    public void UnChdConSectoresDeCdEsDePs1()
    {
        var chd = new byte[124];
        Encoding.ASCII.GetBytes("MComprHD").CopyTo(chd, 0);
        BinaryPrimitives.WriteInt32BigEndian(chd.AsSpan(12), 5);
        BinaryPrimitives.WriteInt32BigEndian(chd.AsSpan(60), 2448);
        Assert.Equal(DiscSniffer.Kind.Ps1, DiscSniffer.Sniff("chd", new EnMemoria(chd)));
    }

    /** Un .chd de CD con su lista de pistas (como la guarda chdman: una entrada «CHT2» por pista, sin comprimir). */
    private static byte[] ChdConPistas(params string[] tipos)
    {
        var cabecera = new byte[124];
        Encoding.ASCII.GetBytes("MComprHD").CopyTo(cabecera, 0);
        BinaryPrimitives.WriteInt32BigEndian(cabecera.AsSpan(12), 5);
        BinaryPrimitives.WriteInt64BigEndian(cabecera.AsSpan(48), 124); // la lista empieza justo después
        BinaryPrimitives.WriteInt32BigEndian(cabecera.AsSpan(60), 2448);
        var chd = new List<byte>(cabecera);
        for (var i = 0; i < tipos.Length; i++)
        {
            var texto = Encoding.ASCII.GetBytes($"TRACK:{i + 1} TYPE:{tipos[i]} SUBTYPE:NONE FRAMES:1000 PREGAP:0 PGTYPE:MODE1 PGSUB:NONE POSTGAP:0\0");
            var entrada = new byte[16];
            Encoding.ASCII.GetBytes("CHT2").CopyTo(entrada, 0);
            entrada[5] = (byte)(texto.Length >> 16);
            entrada[6] = (byte)(texto.Length >> 8);
            entrada[7] = (byte)texto.Length;
            var siguiente = i == tipos.Length - 1 ? 0 : chd.Count + 16 + texto.Length;
            BinaryPrimitives.WriteInt64BigEndian(entrada.AsSpan(8), siguiente);
            chd.AddRange(entrada);
            chd.AddRange(texto);
        }
        return chd.ToArray();
    }

    [Fact]
    public void UnChdDeCdConDatosEnMode2EsDePs1() =>
        Assert.Equal(DiscSniffer.Kind.Ps1, DiscSniffer.Sniff("chd", new EnMemoria(ChdConPistas("MODE2_RAW", "AUDIO"))));

    [Fact]
    public void UnChdDeCdConDatosEnMode1NoEsDePs1() =>
        // Como los Metal Slug de NEO-GEO CD: datos en MODE1 y luego la música.
        Assert.Equal(DiscSniffer.Kind.Unknown, DiscSniffer.Sniff("chd", new EnMemoria(ChdConPistas("MODE1_RAW", "AUDIO", "AUDIO"))));

    [Fact]
    public void UnCueSoloEsDePs1SiSuPrimeraPistaEsMode2()
    {
        Assert.True(DiscSniffer.CueIsPs1("FILE \"Juego (Track 1).bin\" BINARY\r\n  TRACK 01 MODE2/2352\r\n    INDEX 01 00:00:00\r\n"));
        Assert.False(DiscSniffer.CueIsPs1("FILE \"Juego (Track 1).bin\" BINARY\r\n  TRACK 01 MODE1/2352\r\n    INDEX 01 00:00:00\r\n  TRACK 02 AUDIO\r\n"));
        Assert.True(DiscSniffer.CueIsPs1("FILE \"Juego.bin\" BINARY\r\n"));
    }

    [Fact]
    public void LoQueNoEsUnDiscoNoSeReconoce() =>
        Assert.Equal(DiscSniffer.Kind.Unknown, DiscSniffer.Sniff("iso", new EnMemoria(new byte[40_000])));
}
