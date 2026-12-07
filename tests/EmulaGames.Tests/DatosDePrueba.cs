using System.Runtime.CompilerServices;

namespace EmulaGames.Tests;

/** Antes de nada: las pruebas guardan sus datos en una carpeta temporal, nunca en los de la app de verdad. */
internal static class DatosDePrueba
{
    public static readonly string Carpeta = Path.Combine(Path.GetTempPath(), "EmulaGames-pruebas-" + Environment.ProcessId);

    [ModuleInitializer]
    internal static void Preparar()
    {
        Directory.CreateDirectory(Carpeta);
        Environment.SetEnvironmentVariable("EMULAGAMES_DATOS", Carpeta);
    }

    /** La carpeta «cores» del repositorio (con los núcleos de Windows). */
    public static string Nucleos()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "cores"))) dir = dir.Parent;
        return dir == null ? throw new DirectoryNotFoundException("No encuentro la carpeta cores") : Path.Combine(dir.FullName, "cores");
    }
}
