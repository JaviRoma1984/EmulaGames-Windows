using System.Runtime.InteropServices;
using System.Windows.Input;
using EmulaGames.Data;
using EmulaGames.Libretro;

[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace EmulaGames.Tests;

/** Los núcleos de Windows de verdad: que se cargan, y que las demos propias se juegan y se guardan. */
public class EmuladoresTests
{
    [Theory]
    [InlineData("mgba_libretro.dll", "mGBA")]
    [InlineData("pcsx_rearmed_libretro.dll", "PCSX-ReARMed")]
    [InlineData("ppsspp_libretro.dll", "PPSSPP")]
    [InlineData("mame2003_plus_libretro.dll", "MAME 2003-Plus")]
    [InlineData("genesis_plus_gx_libretro.dll", "Genesis Plus GX")]
    public unsafe void CadaNucleoSeCargaYDiceQuienEs(string dll, string nombre)
    {
        var lib = NativeLibrary.Load(Path.Combine(DatosDePrueba.Nucleos(), dll));
        var apiVersion = (delegate* unmanaged[Cdecl]<uint>)NativeLibrary.GetExport(lib, "retro_api_version");
        var systemInfo = (delegate* unmanaged[Cdecl]<RetroSystemInfo*, void>)NativeLibrary.GetExport(lib, "retro_get_system_info");
        Assert.Equal(1u, apiVersion());
        RetroSystemInfo info;
        systemInfo(&info);
        Assert.Equal(nombre, Marshal.PtrToStringUTF8(info.LibraryName));
    }

    [Theory]
    [InlineData("gb", 160, 144)]
    [InlineData("gba", 240, 160)]
    public void LaDemoArrancaPintaYSeGuardaAlSalir(string consola, int ancho, int alto)
    {
        var settings = new AppSettings { Silencio = true };
        var library = new GameLibrary(new JsonStore<LibraryState>(AppPaths.LibraryFile), () => null);
        library.EnsureDemos();
        var game = library.Scan().Games.First(g => g.Console.Id == consola && g.IsDemo);
        using var started = new ManualResetEventSlim();
        using var ended = new ManualResetEventSlim();
        string? failure = null;
        var session = new EmulatorSession(game, game.Path, settings, library);
        session.Started += started.Set;
        session.Failed += m => failure = m;
        session.Ended += ended.Set;
        session.Start();
        Assert.True(started.Wait(30_000), failure ?? "la demo no arrancó");

        // Se pulsa A un momento: así la partida cuenta como jugada y al salir se autoguarda.
        session.SetKey(Key.X, true);
        Thread.Sleep(300);
        session.SetKey(Key.X, false);
        Thread.Sleep(700);
        Assert.True(session.FrameCount > 30, $"solo {session.FrameCount} fotogramas en un segundo");
        int w = 0, h = 0;
        session.ReadFrame((_, fw, fh) => (w, h) = (fw, fh));
        Assert.Equal((ancho, alto), (w, h));
        Assert.True(session.Interacted);

        session.Stop();
        Assert.True(ended.Wait(15_000), "el emulador no terminó");
        Assert.Null(failure);
        Assert.True(new GameSaves(game.Id).CanResume(), "no quedó la partida guardada para continuar");
        Assert.Null(library.State.Jugando); // salió bien: no cuenta como caída
    }

    /**
     * Un cartucho de Mega Drive fabricado aquí (no es ningún juego): la cabecera de Sega y un bucle vacío. Dentro de un
     * .zip, para probar también que la app lo reconoce, lo descomprime y el núcleo lo arranca.
     */
    private static byte[] CartuchoDePrueba()
    {
        var rom = new byte[0x4000];
        void Long(int at, uint v) { rom[at] = (byte)(v >> 24); rom[at + 1] = (byte)(v >> 16); rom[at + 2] = (byte)(v >> 8); rom[at + 3] = (byte)v; }
        void Text(int at, string t) { for (var i = 0; i < t.Length; i++) rom[at + i] = (byte)t[i]; }
        Long(0, 0x00FFFE00);
        for (var v = 4; v < 0x100; v += 4) Long(v, 0x200);
        Text(0x100, "SEGA MEGA DRIVE ");
        Text(0x110, "(C)EGAM 2026.DEC");
        Text(0x120, "EMULAGAMES PRUEBA".PadRight(48));
        Text(0x150, "EMULAGAMES PRUEBA".PadRight(48));
        Text(0x180, "GM 00000000-00");
        Text(0x190, "J".PadRight(16));
        Long(0x1A0, 0); Long(0x1A4, (uint)rom.Length - 1);
        Long(0x1A8, 0xFF0000); Long(0x1AC, 0xFFFFFF);
        Text(0x1F0, "JUE");
        rom[0x200] = 0x60; rom[0x201] = 0xFE; // bra.s a sí misma
        return rom;
    }

    [Fact]
    public void UnCartuchoDeMegaDriveEnZipSeReconoceYArranca()
    {
        var folder = Path.Combine(Path.GetTempPath(), "eg-md-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            using (var zip = System.IO.Compression.ZipFile.Open(Path.Combine(folder, "Prueba Mega Drive.zip"), System.IO.Compression.ZipArchiveMode.Create))
            using (var s = zip.CreateEntry("Prueba Mega Drive.md").Open())
                s.Write(CartuchoDePrueba());
            var library = new GameLibrary(new JsonStore<LibraryState>(Path.Combine(folder, "estado.json")), () => folder);
            var game = Assert.Single(library.Scan().Games, g => !g.IsDemo);
            Assert.Equal("md", game.Console.Id);
            var rom = library.Prepare(game);
            Assert.EndsWith(".md", rom);

            using var started = new ManualResetEventSlim();
            using var ended = new ManualResetEventSlim();
            string? failure = null;
            var session = new EmulatorSession(game, rom, new AppSettings { Silencio = true }, library);
            session.Started += started.Set;
            session.Failed += m => failure = m;
            session.Ended += ended.Set;
            session.Start();
            Assert.True(started.Wait(30_000), failure ?? "el cartucho no arrancó");
            Thread.Sleep(1000);
            Assert.True(session.FrameCount > 30, $"solo {session.FrameCount} fotogramas en un segundo");
            int w = 0, h = 0;
            session.ReadFrame((_, fw, fh) => (w, h) = (fw, fh));
            Assert.InRange(w, 256, 348);
            Assert.InRange(h, 192, 240);
            session.Stop();
            Assert.True(ended.Wait(15_000), "el emulador no terminó");
            Assert.Null(failure);
        }
        finally
        {
            try { Directory.Delete(folder, true); } catch (IOException) { }
        }
    }
}
