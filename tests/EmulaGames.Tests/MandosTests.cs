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

    [Fact]
    public void UnMandoUsbGenericoSePasaAlDeXboxPorPosicion()
    {
        const uint suelta = 0xFFFF;
        // Botón 3 (✕, abajo) = A; botón 2 (○) = B; botón 4 (□) = X; botón 1 (△) = Y; 9 = Select; 10 = Start.
        Assert.True(GenericPads.Convert(1u << 2, suelta, 0, 0, 0, 0).Has(PadKey.A));
        Assert.True(GenericPads.Convert(1u << 1, suelta, 0, 0, 0, 0).Has(PadKey.B));
        Assert.True(GenericPads.Convert(1u << 3, suelta, 0, 0, 0, 0).Has(PadKey.X));
        Assert.True(GenericPads.Convert(1u << 0, suelta, 0, 0, 0, 0).Has(PadKey.Y));
        var selectStart = GenericPads.Convert((1u << 8) | (1u << 9), suelta, 0, 0, 0, 0);
        Assert.True(selectStart.Has(PadKey.Back) && selectStart.Has(PadKey.Start)); // el combo para salir de la partida
        Assert.Equal(0u, GenericPads.Convert(0, suelta, 0, 0, 0, 0).Buttons);
    }

    [Fact]
    public void LaCrucetaDeUnMandoGenericoSeLeeEnGrados()
    {
        Assert.True(GenericPads.Convert(0, 0, 0, 0, 0, 0).Has(PadKey.DpadUp));
        Assert.True(GenericPads.Convert(0, 9000, 0, 0, 0, 0).Has(PadKey.DpadRight));
        Assert.True(GenericPads.Convert(0, 18000, 0, 0, 0, 0).Has(PadKey.DpadDown));
        Assert.True(GenericPads.Convert(0, 27000, 0, 0, 0, 0).Has(PadKey.DpadLeft));
        var diagonal = GenericPads.Convert(0, 4500, 0, 0, 0, 0);
        Assert.True(diagonal.Has(PadKey.DpadUp) && diagonal.Has(PadKey.DpadRight));
        Assert.False(GenericPads.Convert(0, 0xFFFF, 0, 0, 0, 0).Has(PadKey.DpadUp));
    }

    [Fact]
    public void DosMandosUsbIgualesSonElJugador1YEl2()
    {
        // Dos mandos del mismo modelo: winmm les da números distintos (0 y 1).
        var huecos = GenericPads.AssignSlots(new uint?[GenericPads.Max], [0u, 1u]);
        Assert.Equal(new uint?[] { 0, 1, null, null }, huecos);
        // Sin mandos de Xbox, el primero conectado es el jugador 1 y el segundo el jugador 2.
        Assert.Equal(0, EmulatorSession.PlayerOf(0, twoPlayers: true, swapped: false));
        Assert.Equal(1, EmulatorSession.PlayerOf(1, twoPlayers: true, swapped: false));
        // «Intercambiar los mandos» les da la vuelta; con un jugador, todos manejan al 1.
        Assert.Equal(1, EmulatorSession.PlayerOf(0, twoPlayers: true, swapped: true));
        Assert.Equal(0, EmulatorSession.PlayerOf(1, twoPlayers: true, swapped: true));
        Assert.Equal(0, EmulatorSession.PlayerOf(1, twoPlayers: false, swapped: false));
        Assert.Equal(0, EmulatorSession.PlayerOf(2, twoPlayers: true, swapped: false)); // un tercer mando ayuda al 1
    }

    [Fact]
    public void CadaMandoSeQuedaEnSuHuecoAunqueWindowsLosDeEnOtroOrden()
    {
        var antes = new uint?[] { 0, 1, null, null };
        Assert.Equal(antes, GenericPads.AssignSlots(antes, [1u, 0u]));
        // Se enchufa un tercero: va al primer hueco libre sin mover a los otros dos.
        Assert.Equal(new uint?[] { 0, 1, 2, null }, GenericPads.AssignSlots(antes, [2u, 1u, 0u]));
    }

    [Fact]
    public void AlQuitarElPrimerMandoElSegundoNoSeMueveDeHueco()
    {
        var sinElPrimero = GenericPads.AssignSlots(new uint?[] { 0, 1, null, null }, [1u]);
        Assert.Equal(new uint?[] { null, 1, null, null }, sinElPrimero);
        // Al volver a enchufarlo, recupera el primer hueco.
        Assert.Equal(new uint?[] { 0, 1, null, null }, GenericPads.AssignSlots(sinElPrimero, [0u, 1u]));
    }

    [Fact]
    public void AlEnchufarOQuitarUnMandoSeAvisaDeQuienEsQuien()
    {
        Assert.Equal("2 mandos: el primero es el jugador 1 y el segundo el jugador 2", EmulatorSession.PadsMessage(2, swapped: false));
        Assert.Equal("2 mandos: el primero es el jugador 2 y el segundo el jugador 1", EmulatorSession.PadsMessage(2, swapped: true));
        Assert.Equal("1 mando: maneja al jugador 1", EmulatorSession.PadsMessage(1, swapped: false));
        Assert.Equal("Sin mandos: juega con el teclado", EmulatorSession.PadsMessage(0, swapped: false));
    }

    [Fact]
    public void LosMandosDeXboxNoSeLeenDosVeces()
    {
        Assert.True(GenericPads.IsXInput(0x045E, "Controla. Microsoft PC-joystick"));
        Assert.True(GenericPads.IsXInput(0x046D, "Controller (Gamepad F310)"));
        Assert.False(GenericPads.IsXInput(0x0079, "Generic USB Joystick"));
    }
}
