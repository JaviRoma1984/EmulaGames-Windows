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

    [Fact]
    public void LoQueNoEsUnDiscoNoSeReconoce() =>
        Assert.Equal(DiscSniffer.Kind.Unknown, DiscSniffer.Sniff("iso", new EnMemoria(new byte[40_000])));
}
