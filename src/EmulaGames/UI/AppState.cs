using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media;
using EmulaGames.Data;

namespace EmulaGames.UI;

/** Lo que comparte toda la app: ajustes, lo que se recuerda de los juegos y la biblioteca. */
public sealed class AppState
{
    public JsonStore<AppSettings> SettingsStore { get; } = new(AppPaths.SettingsFile);
    public JsonStore<LibraryState> LibraryStore { get; } = new(AppPaths.LibraryFile);
    public GameLibrary Library { get; }

    public AppSettings Settings => SettingsStore.Value;

    public AppState()
    {
        Library = new GameLibrary(LibraryStore, () => Settings.Carpeta);
    }

    public void SaveSettings() => SettingsStore.Save();
}

/** Una fila de la lista de juegos. */
public sealed class GameRow : INotifyPropertyChanged
{
    private static readonly System.Globalization.CultureInfo Es = System.Globalization.CultureInfo.GetCultureInfo("es-ES");

    public Game Game { get; }

    public GameRow(Game game, bool grouped)
    {
        Game = game;
        Section = grouped ? (game.Favorite ? "Favoritos" : "Todos los juegos") : "";
        var c = game.Console;
        var start = Pal.FromArgb(c.ColorStart);
        var end = Pal.FromArgb(c.ColorEnd);
        BadgeBrush = new LinearGradientBrush(start, end, 45);
        BadgeBrush.Freeze();
    }

    public string Title => Game.Title;

    public string Subtitle
    {
        get
        {
            var played = Game.LastPlayed is { } d ? "Jugado el " + d.ToString("dd-MM-yyyy", Es) : "Sin jugar aún";
            return (Game.IsDemo ? "DEMO · " : "") + Names.FormatSize(Game.SizeBytes) + " · " + played;
        }
    }

    /** Iniciales para el «cartucho» de la fila. */
    public string Initials
    {
        get
        {
            var words = Game.Title.Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(w => char.IsLetterOrDigit(w[0])).ToList();
            if (words.Count == 0) return "?";
            return words.Count == 1 ? words[0][..Math.Min(2, words[0].Length)].ToUpperInvariant() : $"{char.ToUpperInvariant(words[0][0])}{char.ToUpperInvariant(words[1][0])}";
        }
    }

    public LinearGradientBrush BadgeBrush { get; }
    public string Section { get; }
    public Visibility FavoriteVisibility => Game.Favorite ? Visibility.Visible : Visibility.Collapsed;
    public string? BlockedText => Game.BlockedBy?.Short;
    public Visibility BlockedVisibility => Game.BlockedBy != null ? Visibility.Visible : Visibility.Collapsed;
    public Brush TitleBrush => Game.BlockedBy != null ? Pal.Brush(Pal.Warn) : Pal.Brush(Pal.Text);

    private double _hold;

    /** Cuánto se lleva manteniendo pulsada la fila (0–1): a los 3 segundos se marca o desmarca como favorito. */
    public double HoldProgress
    {
        get => _hold;
        set
        {
            _hold = value;
            OnChanged();
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnChanged([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
