using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using EmulaGames.Data;
using EmulaGames.Libretro;

namespace EmulaGames.UI;

/**
 * «Controles»: qué tecla y qué botón del mando hace cada botón de la consola. Se cambian pulsando en uno y luego en
 * la tecla o el botón nuevo; si otro botón ya lo usaba, se intercambian (así ninguno se queda sin tecla).
 */
public sealed class ControlsPanel : Border
{
    private const string Explanation = "Pulsa en una tecla o en un botón del mando para cambiarlo y luego pulsa el nuevo. Si ya lo usaba otro botón, se intercambian.";

    private readonly IAppHost _host;
    private readonly ConsoleDef _console;
    private readonly Action _close;
    private InputMap _map;
    private PadButton? _waitKey;
    private PadButton? _waitPad;
    private readonly Grid _rows = new();
    private readonly TextBlock _status;

    public ControlsPanel(IAppHost host, ConsoleDef console, Action close)
    {
        _host = host;
        _console = console;
        _close = close;
        _map = InputMap.For(console, host.State.Settings);

        Background = Pal.Brush(Pal.Surface);
        BorderBrush = Pal.Brush(Pal.Outline);
        BorderThickness = new Thickness(1);
        CornerRadius = new CornerRadius(24);
        Padding = new Thickness(30, 24, 30, 24);
        Margin = new Thickness(40);
        MaxWidth = 780;
        HorizontalAlignment = HorizontalAlignment.Center;
        VerticalAlignment = VerticalAlignment.Center;
        Effect = new DropShadowEffect { BlurRadius = 40, ShadowDepth = 0, Opacity = 0.6, Color = Colors.Black };

        var layout = new Grid();
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var head = new StackPanel();
        var titleRow = new StackPanel { Orientation = Orientation.Horizontal };
        titleRow.Children.Add(new ConsoleArt { Console = console, Width = 64, Height = 52, Margin = new Thickness(0, 0, 14, 0) });
        titleRow.Children.Add(new TextBlock { Text = "Controles de " + console.Name, FontSize = 22, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center });
        head.Children.Add(titleRow);
        _status = new TextBlock { Text = Explanation, FontSize = 13.5, Foreground = Pal.Brush(Pal.TextDim), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 14) };
        head.Children.Add(_status);
        layout.Children.Add(head);

        _rows.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(130) });
        _rows.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        _rows.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var scroll = new ScrollViewer { Content = _rows, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxHeight = 430, Focusable = false };
        Grid.SetRow(scroll, 1);
        layout.Children.Add(scroll);

        var foot = new StackPanel { Margin = new Thickness(0, 16, 0, 0) };
        var always = "Siempre: Esc salir · F1 controles · F2 reiniciar · F3 silencio · F4 avance rápido · F5 pausa · F11 o Alt+Intro pantalla completa. " +
                     "En el mando: Back y Start a la vez para salir de la partida.";
        if (console.MaxPlayers >= 2) always += " Con dos mandos, el segundo maneja al jugador 2 (se cambia en el menú ⋮ de la partida).";
        if (console.Analog) always += " Las palancas del mando funcionan como las de la consola; con el teclado, las flechas también mueven la palanca izquierda.";
        foot.Children.Add(new TextBlock { Text = always, FontSize = 12.5, Foreground = Pal.Brush(Pal.TextDim), TextWrapping = TextWrapping.Wrap });
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 18, 0, 0) };
        var reset = new Button { Content = "Restablecer lo de serie", Style = Res("FlatButton"), Margin = new Thickness(0, 0, 10, 0) };
        reset.Click += (_, _) => ResetToDefaults();
        var done = new Button { Content = "Listo", Style = Res("AccentButton") };
        done.Click += (_, _) => _close();
        buttons.Children.Add(reset);
        buttons.Children.Add(done);
        foot.Children.Add(buttons);
        Grid.SetRow(foot, 2);
        layout.Children.Add(foot);

        Child = layout;
        Build();
    }

    private static Style Res(string key) => (Style)Application.Current.FindResource(key);

    private void Build()
    {
        _rows.Children.Clear();
        _rows.RowDefinitions.Clear();
        AddRow(0, Header("Botón"), Header("Teclado"), Header("Mando de Xbox"));
        var r = 1;
        foreach (var entry in InputMap.ButtonsOf(_console))
        {
            var b = entry.Button;
            var label = new TextBlock { Text = entry.Label, FontSize = 15, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
            var key = Choice(_waitKey == b ? "Pulsa una tecla…" : InputMap.KeyLabel(_map.Keys[b]), _waitKey == b);
            key.Click += (_, _) =>
            {
                _waitKey = _waitKey == b ? null : b;
                _waitPad = null;
                _status.Text = _waitKey == null ? Explanation : $"Pulsa la tecla nueva para «{entry.Label}» (Esc para dejarla como estaba).";
                Build();
            };
            var pad = Choice(_waitPad == b ? "Pulsa un botón del mando…" : InputMap.PadLabel(_map.Pad[b]), _waitPad == b);
            pad.Click += (_, _) =>
            {
                _waitPad = _waitPad == b ? null : b;
                _waitKey = null;
                _status.Text = _waitPad == null ? Explanation : $"Pulsa en el mando el botón nuevo para «{entry.Label}» (Esc para dejarlo como estaba).";
                Build();
            };
            AddRow(r++, label, key, pad);
        }
    }

    private static TextBlock Header(string text) =>
        new() { Text = text, FontSize = 12.5, FontWeight = FontWeights.Bold, Foreground = Pal.Brush(Pal.TextDim), Margin = new Thickness(0, 0, 0, 6) };

    private static Button Choice(string text, bool waiting)
    {
        var button = new Button { Content = text, Style = Res("FlatButton"), Margin = new Thickness(0, 3, 10, 3), HorizontalAlignment = HorizontalAlignment.Stretch, Padding = new Thickness(14, 7, 14, 7) };
        if (waiting)
        {
            button.BorderBrush = Pal.Brush(Pal.Accent);
            button.Background = Pal.Brush(Pal.WithAlpha(Pal.Accent, 0.25));
        }
        return button;
    }

    private void AddRow(int row, UIElement a, UIElement b, UIElement c)
    {
        _rows.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Grid.SetRow(a, row);
        Grid.SetRow(b, row);
        Grid.SetRow(c, row);
        Grid.SetColumn(b, 1);
        Grid.SetColumn(c, 2);
        _rows.Children.Add(a);
        _rows.Children.Add(b);
        _rows.Children.Add(c);
    }

    private void Save()
    {
        _map.SaveTo(_console, _host.State.Settings);
        _host.State.SaveSettings();
    }

    private void ResetToDefaults()
    {
        _host.State.Settings.Teclas.Remove(_console.Id);
        _host.State.Settings.BotonesMando.Remove(_console.Id);
        _host.State.SaveSettings();
        _map = InputMap.For(_console, _host.State.Settings);
        _waitKey = _waitPad = null;
        _status.Text = Explanation;
        Build();
        _host.ShowToast("Controles de " + _console.Name + " como venían de serie");
    }

    /** Una tecla mientras se ve el panel (la manda la ventana). */
    public void HandleKey(Key key)
    {
        if (_waitKey is { } b)
        {
            if (key == Key.Escape)
            {
                _waitKey = null;
                _status.Text = Explanation;
                Build();
                return;
            }
            if (key is >= Key.F1 and <= Key.F24 or Key.LWin or Key.RWin or Key.Pause or Key.Apps or Key.None)
            {
                _status.Text = "Esa tecla está reservada para la app (F1–F12, Windows…). Elige otra.";
                return;
            }
            _map.AssignKey(b, key);
            Save();
            _waitKey = null;
            _status.Text = Explanation;
            Build();
            return;
        }
        if (_waitPad != null)
        {
            if (key == Key.Escape)
            {
                _waitPad = null;
                _status.Text = Explanation;
                Build();
            }
            return;
        }
        if (key is Key.Escape or Key.Enter or Key.F1) _close();
    }

    /** Un botón del mando mientras se ve el panel. */
    public void OnPad(PadKey key)
    {
        if (_waitPad is { } b)
        {
            _map.AssignPad(b, key);
            Save();
            _waitPad = null;
            _status.Text = Explanation;
            Build();
            return;
        }
        if (_waitKey == null && key == PadKey.B) _close();
    }
}
