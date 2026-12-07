using System.IO.Compression;
using EmulaGames.Data;

namespace EmulaGames.Tests;

public class MegaDriveYCaratulasTests
{
    private static byte[] Rom(bool sega)
    {
        var rom = new byte[0x400];
        if (sega) "SEGA MEGA DRIVE "u8.CopyTo(rom.AsSpan(0x100));
        return rom;
    }

    /** Un texto como el de un README.md: muchas líneas y ningún byte cero. */
    private static string Texto() =>
        string.Join(Environment.NewLine, Enumerable.Repeat("# Mis juegos de Mega Drive: una lista de juegos.", 40));

    private static string Zip(params (string Name, byte[] Data)[] entries)
    {
        var path = Path.Combine(Path.GetTempPath(), "eg-md-" + Guid.NewGuid().ToString("N") + ".zip");
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        foreach (var (name, data) in entries)
        {
            using var s = zip.CreateEntry(name).Open();
            s.Write(data);
        }
        return path;
    }

    [Fact]
    public void LaCabeceraDeSegaDistingueUnCartuchoDeUnaPistaDeDisco()
    {
        Assert.True(MegaDrive.HasSegaHeader(Rom(true)));
        Assert.False(MegaDrive.HasSegaHeader(Rom(false)));
        Assert.False(MegaDrive.HasSegaHeader(new byte[0x50]));
        Assert.True(MegaDrive.LooksLikeRom(Rom(false), "md")); // sin cabecera, pero con datos binarios
        Assert.False(MegaDrive.LooksLikeRom(Rom(false), "bin")); // pista de disco
        var texto = System.Text.Encoding.UTF8.GetBytes(Texto());
        Assert.False(MegaDrive.LooksLikeRom(texto, "md"));
    }

    [Fact]
    public void UnReadmeMdNoEsUnJuego()
    {
        var folder = Path.Combine(Path.GetTempPath(), "eg-md-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            File.WriteAllText(Path.Combine(folder, "README.md"), Texto());
            File.WriteAllBytes(Path.Combine(folder, "Cartucho.md"), Rom(true));
            File.WriteAllBytes(Path.Combine(folder, "Pista 01.bin"), Rom(false));
            var library = new GameLibrary(new JsonStore<LibraryState>(Path.Combine(folder, "estado.json")), () => folder);
            var game = Assert.Single(library.Scan().Games, g => !g.IsDemo);
            Assert.Equal("Cartucho.md", game.FileName);
            Assert.Equal("md", game.Console.Id);
        }
        finally
        {
            try { Directory.Delete(folder, true); } catch (IOException) { }
        }
    }

    [Fact]
    public void UnZipConUnSoloCartuchoEsDeMegaDrive()
    {
        var md = Zip(("Sonic.md", Rom(false)));
        var bin = Zip(("Sonic.bin", Rom(true)));
        var pista = Zip(("Pista 01.bin", Rom(false)));
        var mame = Zip(("rom1.bin", Rom(true)), ("rom2.bin", Rom(true)));
        try
        {
            Assert.Equal("Sonic.md", MegaDrive.RomInZip(md));
            Assert.Equal("Sonic.bin", MegaDrive.RomInZip(bin));
            Assert.Null(MegaDrive.RomInZip(pista));
            Assert.Null(MegaDrive.RomInZip(mame));
        }
        finally
        {
            foreach (var f in new[] { md, bin, pista, mame }) File.Delete(f);
        }
    }

    [Fact]
    public void LosNombresSeComparanSinEtiquetasNiAcentos()
    {
        Assert.Equal(Covers.Normalize("Pokémon - Red Version (USA, Europe)"), Covers.Normalize("Pokemon Red Version"));
        Assert.Equal(Covers.Normalize("The Legend of Zelda"), Covers.Normalize("Legend of Zelda, The"));
    }

    [Fact]
    public void LaCaratulaElegidaEsLaDelJuegoYLaRegionPreferida()
    {
        string[] names =
        [
            "Tetris 2 (USA, Europe)",
            "Tetris (World) (Rev 1)",
            "Tetris (Japan)",
            "Pokemon - Red Version (USA, Europe) (SGB Enhanced)",
            "Pokemon - Blue Version (USA, Europe) (SGB Enhanced)",
            "Sonic The Hedgehog (USA, Europe)",
            "Sonic The Hedgehog (Japan, Korea)",
            "Sonic The Hedgehog 2 (World)",
        ];
        Assert.Equal("Tetris (World) (Rev 1)", Covers.BestMatch("Tetris", names));
        Assert.Equal("Pokemon - Red Version (USA, Europe) (SGB Enhanced)", Covers.BestMatch("Pokemon Red", names));
        Assert.Equal("Sonic The Hedgehog (USA, Europe)", Covers.BestMatch("Sonic the Hedgehog (Europe)", names));
        Assert.Equal("Sonic The Hedgehog (USA, Europe)", Covers.BestMatch("Sonic The Hedgehog 1", names));
        Assert.Equal("Sonic The Hedgehog 2 (World)", Covers.BestMatch("Sonic The Hedgehog 2", names));
        Assert.Null(Covers.BestMatch("Un juego que no existe", names));
    }

    [Fact]
    public void LosNumerosRomanosYLosSubtitulosNoImpidenEncontrarla()
    {
        string[] ps1 =
        [
            "Bloody Roar (USA)",
            "Bloody Roar - Hyper Beast Duel (Europe)",
            "Bloody Roar 2 - Bringer of the New Age (Europe)",
            "Bloody Roar II (USA)",
            "Command _ Conquer - Red Alert _ Bloody Roar (Europe)",
        ];
        Assert.Equal(Covers.Normalize("Bloody Roar II"), Covers.Normalize("Bloody_Roar_2"));
        Assert.Equal("Bloody Roar II (USA)", Covers.BestMatch("Bloody_Roar_2", ps1));
        Assert.Equal("Bloody Roar (USA)", Covers.BestMatch("Bloody Roar", ps1));
        Assert.Equal("Bloody Roar 2 - Bringer of the New Age (Europe)", Covers.BestMatch("Bloody Roar 2", ps1.Where(n => !n.Contains("II"))));
        Assert.Null(Covers.BestMatch("Red Alert", ps1));

        string[] psp =
        [
            "God of War - Chains of Olympus (Europe) (Beta)",
            "God of War - Chains of Olympus (Europe) (Demo)",
            "God of War - Chains of Olympus (Europe) (En,Fr,De,Es,It)",
            "God of War - Chains of Olympus (Europe) (Promo)",
            "God of War - Chains of Olympus (Europe, Australia) (En,Fr,De,Es,It)",
        ];
        Assert.Equal("God of War - Chains of Olympus (Europe) (En,Fr,De,Es,It)", Covers.BestMatch("God Of War Chains Of Olympus", psp));
    }

    [Fact]
    public void LaMegaDriveVaDespuesDeLaPspYLaNeoGeoDespuesDeMame()
    {
        var ids = Consoles.All.Select(c => c.Id).ToList();
        Assert.Equal(ids.IndexOf("psp") + 1, ids.IndexOf("md"));
        Assert.Equal(ids.IndexOf("mame") + 1, ids.IndexOf("neogeo"));
        Assert.Equal(["Sega_-_Mega_Drive_-_Genesis"], Covers.ReposOf(Consoles.MEGADRIVE));
    }
}
