using EmulaGames.Data;

namespace EmulaGames.Tests;

public class NombresTests
{
    [Theory]
    [InlineData("Pokemon Red (USA, Europe) [!].gb", "Pokemon Red")]
    [InlineData("Super_Mario_Land.gb", "Super Mario Land")]
    [InlineData("(sin titulo).gba", "(sin titulo)")]
    public void TituloDesdeElNombreDelArchivo(string archivo, string titulo) => Assert.Equal(titulo, Names.TitleFromFileName(archivo));

    [Fact]
    public void LosEbootDePspSeLlamanComoSuCarpeta()
    {
        Assert.Equal("Daxter.pbp", Names.GameFileName("EBOOT.PBP", "Daxter"));
        Assert.Equal("juego.pbp", Names.GameFileName("juego.pbp", "Daxter"));
    }

    [Fact]
    public void NombresSegurosYClaves()
    {
        Assert.Equal("b_c_.gb", Names.SafeFileName("a/b:c?.gb"));
        Assert.Equal("gba", Names.ExtensionOf("Juego.GBA"));
        Assert.Equal("gb_Mi_juego.gb", Names.SafeKey("gb/Mi juego.gb"));
    }

    [Fact]
    public void LaHojaDePistasNombraSusArchivos()
    {
        const string cue = "FILE \"Juego (Track 1).bin\" BINARY\r\n  TRACK 01 MODE2/2352\r\nFILE pista2.bin BINARY\n  TRACK 02 AUDIO";
        Assert.Equal(["Juego (Track 1).bin", "pista2.bin"], CueSheet.Files(cue));
    }
}
