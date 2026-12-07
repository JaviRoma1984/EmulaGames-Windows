using EmulaGames.Data;

namespace EmulaGames.Tests;

public class MameTests
{
    [Fact]
    public void LaTablaDeLaAppConoceLosJuegosYSusBios()
    {
        var catalog = MameCatalog.Get();
        Assert.NotNull(catalog);
        Assert.True(catalog.Size > 6000);
        Assert.True(catalog.Knows("mslug"));
        Assert.True(catalog.IsBios("neogeo"));
        Assert.Contains("neogeo", catalog.Chain("mslug"));
        Assert.True(MameSupport.IsBios("neogeo.zip", catalog));
    }

    [Fact]
    public void LeerUnaTabla()
    {
        var catalog = MameCatalog.Parse(["# comentario", "padre\t\t0\tEl padre", "hijo\tpadre\t0\tEl hijo (set 2)", "placa\t\t4000\tUna BIOS"]);
        Assert.Equal(3, catalog.Size);
        Assert.Equal("El hijo (set 2)", catalog.Description("hijo"));
        Assert.True(catalog.IsBios("placa"));
        Assert.False(catalog.IsBios("hijo"));
    }
}
