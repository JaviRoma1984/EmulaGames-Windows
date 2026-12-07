using System.Text;
using EmulaGames.Libretro;

namespace EmulaGames.Tests;

public class RegistroTests
{
    private static unsafe string Formato(string fmt, params long[] args)
    {
        var bytes = Encoding.UTF8.GetBytes(fmt + "\0");
        fixed (byte* p = bytes) return CFormat.Format(p, args);
    }

    [Fact]
    public void EnterosYHexadecimales()
    {
        Assert.Equal("7 juegos, ff, 100%", Formato("%d juegos, %x, 100%%", 7, 255));
        Assert.Equal("[   42]", Formato("[%5d]", 42));
        Assert.Equal("-1 4294967295", Formato("%d %u", -1, -1));
    }

    [Fact]
    public unsafe void Textos()
    {
        var texto = Encoding.UTF8.GetBytes("mGBA\0");
        fixed (byte* p = texto)
            Assert.Equal("núcleo mGBA listo", Formato("núcleo %s listo", (long)p));
    }
}
