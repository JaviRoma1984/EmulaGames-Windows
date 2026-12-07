using System.Windows.Input;
using EmulaGames.Data;
using EmulaGames.Libretro;

namespace EmulaGames.Tests;

public class MandosTests
{
    [Fact]
    public void LaPalancaHaceDeCrucetaConHisteresis()
    {
        Assert.True(StickMath.ToDpad(0.5f, 0, default).Right);
        Assert.False(StickMath.ToDpad(0.35f, 0, default).Right);
        Assert.True(StickMath.ToDpad(0.35f, 0, (false, false, false, true)).Right); // ya pulsada: aguanta hasta 0,30
        Assert.True(StickMath.ToDpad(0, -0.9f, default).Up);
    }

    [Fact]
    public void LaPalancaTieneZonaMuerta()
    {
        Assert.Equal(0, StickMath.ToRetro(0.05f));
        Assert.Equal(32767, StickMath.ToRetro(1f));
        Assert.Equal(-32767, StickMath.ToRetro(-1f));
    }

    [Fact]
    public void AlCambiarUnaTeclaQueYaSeUsabaSeIntercambian()
    {
        var settings = new AppSettings();
        var map = InputMap.For(Consoles.GB, settings);
        Assert.Equal(Key.X, map.Keys[PadButton.A]);
        Assert.Equal(Key.Z, map.Keys[PadButton.B]);
        map.AssignKey(PadButton.A, Key.Z);
        Assert.Equal(Key.Z, map.Keys[PadButton.A]);
        Assert.Equal(Key.X, map.Keys[PadButton.B]);
        map.SaveTo(Consoles.GB, settings);
        Assert.Equal(2, settings.Teclas["gb"].Count); // solo se guarda lo que no es de serie
        var again = InputMap.For(Consoles.GB, settings);
        Assert.Equal(Key.Z, again.Keys[PadButton.A]);
    }

    [Fact]
    public void LosBotonesDelMandoVanPorPosicion()
    {
        var map = InputMap.For(Consoles.PS1, new AppSettings());
        Assert.Equal(PadKey.A, map.Pad[PadButton.B]); // el de abajo es la ✕
        Assert.Equal(PadKey.B, map.Pad[PadButton.A]); // el de la derecha es el ○
    }
}
