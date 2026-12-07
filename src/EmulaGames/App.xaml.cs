using System.Windows;
using System.Windows.Threading;
using EmulaGames.Libretro;

namespace EmulaGames;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += OnUiException;
        AppDomain.CurrentDomain.UnhandledException += (_, args) => AppLog.Write("Error sin controlar: " + args.ExceptionObject);
        AppLog.Write($"EmulaGames {typeof(App).Assembly.GetName().Version} arranca en {Environment.OSVersion}");
        var window = new MainWindow();
        MainWindow = window;
        window.Show();
    }

    private static void OnUiException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        AppLog.Write("Error en la interfaz: " + e.Exception);
        MessageBox.Show("Algo ha fallado: " + e.Exception.Message, "EmulaGames", MessageBoxButton.OK, MessageBoxImage.Warning);
        e.Handled = true;
    }
}
