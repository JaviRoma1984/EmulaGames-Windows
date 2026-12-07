using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using EmulaGames.Data;
using EmulaGames.Libretro;

namespace EmulaGames.UI;

/**
 * La pantalla de juego: la imagen del emulador dentro de un marco con los colores de la consola, y arriba una barra
 * (salir, pausa, silencio, avance rápido, controles y más opciones) que se esconde sola mientras se juega.
 */
public partial class PlayerView : UserControl
{
    private readonly IAppHost _host;
    private readonly EmulatorSession _session;
    private AppState State => _host.State;
    private ConsoleDef Console => _session.Console;

    private WriteableBitmap? _bitmap;
    private int _sourceW, _sourceH;
    private long _lastFrame = -1;
    private double _aspect;

    private readonly DispatcherTimer _hideTimer = new() { Interval = TimeSpan.FromMilliseconds(2600) };
    private bool _barVisible = true;
    private bool _started;
    private bool _menuOpen;
    private bool _asking;
    private bool _pausedByMinimize;
    private Point _lastMouse = new(-1, -1);

    public PlayerView(IAppHost host, EmulatorSession session)
    {
        InitializeComponent();
        _host = host;
        _session = session;
        GameTitle.Text = session.Game.Title;
        GameConsole.Text = Console.Name + (session.Game.IsDemo ? " · demo" : "");

        var start = Pal.FromArgb(Console.ColorStart);
        var end = Pal.FromArgb(Console.ColorEnd);
        Root.Background = new RadialGradientBrush(Darken(end, 0.42), Colors.Black) { RadiusX = 0.75, RadiusY = 0.75 };
        Bezel.Background = new LinearGradientBrush(Darken(start, 0.5), Darken(end, 0.55), 60);
        Bezel.BorderBrush = Pal.Brush(Pal.WithAlpha(start, 0.55));
        Bezel.Effect = new System.Windows.Media.Effects.DropShadowEffect { Color = start, BlurRadius = 60, ShadowDepth = 0, Opacity = 0.35 };

        session.Message += text => Dispatcher.BeginInvoke(() => _host.ShowToast(text));
        session.ExitComboPressed += () => Dispatcher.BeginInvoke(RequestExit);
        CompositionTarget.Rendering += OnRendering;
        SizeChanged += (_, _) => LayoutScreen();
        _hideTimer.Tick += (_, _) => HideBarIfIdle();
        Screen.MouseLeftButtonDown += (_, e) =>
        {
            if (e.ClickCount == 2) _host.ToggleFullscreen();
        };
        ApplyFilter();
        RefreshButtons();
    }

    private static Color Darken(Color c, double f) => Color.FromRgb((byte)(c.R * f), (byte)(c.G * f), (byte)(c.B * f));

    /** El emulador ya enseña imagen. */
    public void OnStarted()
    {
        _started = true;
        _hideTimer.Start();
        _host.ShowToast("Esc: salir   ·   F1: controles   ·   F5: pausa   ·   F11: pantalla completa");
    }

    /** La partida terminó: se deja de pintar. */
    public void Detach()
    {
        CompositionTarget.Rendering -= OnRendering;
        _hideTimer.Stop();
        Root.Cursor = null;
    }

    // ---------------------------------------------------------------- imagen

    private void OnRendering(object? sender, EventArgs e)
    {
        var n = _session.FrameCount;
        if (n == _lastFrame) return;
        _lastFrame = n;
        _session.ReadFrame((pixels, w, h) =>
        {
            if (_bitmap == null || _sourceW != w || _sourceH != h)
            {
                _bitmap = new WriteableBitmap(w, h, 96, 96, PixelFormats.Bgr32, null);
                Picture.Source = _bitmap;
                _sourceW = w;
                _sourceH = h;
                UpdateLcdGrid();
            }
            _bitmap.WritePixels(new Int32Rect(0, 0, w, h), pixels, w * 4, 0);
        });
        if (Math.Abs(_session.AspectRatio - _aspect) > 0.001)
        {
            _aspect = _session.AspectRatio;
            LayoutScreen();
        }
    }

    /** La imagen lo más grande posible sin deformarla (con el ancho/alto que pide la consola). */
    private void LayoutScreen()
    {
        var room = Bezel.Padding.Left + Bezel.Padding.Right + 2 + 36;
        var aw = Root.ActualWidth - room;
        var ah = Root.ActualHeight - room;
        if (aw <= 0 || ah <= 0) return;
        var aspect = _aspect > 0 ? _aspect : Console.ScreenAspect;
        var h = Math.Min(ah, aw / aspect);
        Screen.Width = Math.Floor(h * aspect);
        Screen.Height = Math.Floor(h);
        UpdateLcdGrid();
    }

    private void ApplyFilter()
    {
        var f = State.Settings.Filtro;
        RenderOptions.SetBitmapScalingMode(Picture, f == ScreenFilters.Smooth ? BitmapScalingMode.HighQuality : BitmapScalingMode.NearestNeighbor);
        LcdGrid.Visibility = f == ScreenFilters.Lcd ? Visibility.Visible : Visibility.Collapsed;
        UpdateLcdGrid();
    }

    /** «Rejilla LCD»: una línea fina oscura entre píxel y píxel, como la pantalla de las portátiles. */
    private void UpdateLcdGrid()
    {
        if (LcdGrid.Visibility != Visibility.Visible || _sourceW == 0 || double.IsNaN(Screen.Width)) return;
        var cellW = Screen.Width / _sourceW;
        var cellH = Screen.Height / _sourceH;
        if (cellW < 2 || cellH < 2)
        {
            LcdGrid.Fill = null; // con píxeles tan pequeños la rejilla solo oscurecería la imagen
            return;
        }
        var line = new SolidColorBrush(Color.FromArgb(80, 0, 0, 0));
        var g = new DrawingGroup();
        g.Children.Add(new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(new Rect(0, 0, 1, 1))));
        g.Children.Add(new GeometryDrawing(line, null, new RectangleGeometry(new Rect(0.8, 0, 0.2, 1))));
        g.Children.Add(new GeometryDrawing(line, null, new RectangleGeometry(new Rect(0, 0.8, 0.8, 0.2))));
        var brush = new DrawingBrush(g)
        {
            TileMode = TileMode.Tile, Stretch = Stretch.Fill,
            Viewport = new Rect(0, 0, cellW, cellH), ViewportUnits = BrushMappingMode.Absolute,
        };
        brush.Freeze();
        LcdGrid.Fill = brush;
    }

    private void SetFilter(string id)
    {
        State.Settings.Filtro = id;
        State.SaveSettings();
        ApplyFilter();
    }

    private void SetPalette(string value)
    {
        State.Settings.Paletas[Console.Id] = value;
        State.SaveSettings();
        _session.SetOption("mgba_gb_colors", value);
    }

    // ---------------------------------------------------------------- barra de arriba

    private void OnMouseMove(object sender, MouseEventArgs e)
    {
        var p = e.GetPosition(Root);
        if (Math.Abs(p.X - _lastMouse.X) + Math.Abs(p.Y - _lastMouse.Y) < 3) return;
        _lastMouse = p;
        ShowBar();
    }

    private void ShowBar()
    {
        if (!_barVisible)
        {
            _barVisible = true;
            TopBar.IsHitTestVisible = true;
            TopBar.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(150)));
        }
        Root.Cursor = null;
        _hideTimer.Stop();
        _hideTimer.Start();
    }

    private void HideBarIfIdle()
    {
        if (!_started || _session.Paused || _menuOpen || _asking || TopBar.IsMouseOver) return; // el temporizador sigue y lo vuelve a mirar
        _hideTimer.Stop();
        _barVisible = false;
        TopBar.IsHitTestVisible = false;
        TopBar.BeginAnimation(OpacityProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(400)));
        Root.Cursor = Cursors.None;
    }

    /** Pone al día los iconos de la barra y los avisos de pausa y avance rápido. */
    public void RefreshButtons()
    {
        var paused = _session.Paused;
        PauseIcon.Text = paused ? "" : "";
        PauseButton.ToolTip = paused ? "Seguir (F5)" : "Pausa (F5)";
        MuteIcon.Text = _session.Muted ? "" : "";
        MuteButton.ToolTip = _session.Muted ? "Quitar el silencio (F3)" : "Silenciar (F3)";
        FastIcon.Foreground = Pal.Brush(_session.Fast ? Pal.Warn : Pal.Text);
        FastButton.ToolTip = _session.Fast ? "Velocidad normal (F4)" : "Avance rápido ×2 (F4)";
        PausedBadge.Visibility = paused && !_asking ? Visibility.Visible : Visibility.Collapsed;
        FastBadge.Visibility = _session.Fast ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnExit(object sender, RoutedEventArgs e) => RequestExit();

    private void OnPause(object sender, RoutedEventArgs e) => TogglePause();

    private void OnMute(object sender, RoutedEventArgs e) => ToggleMute();

    private void OnFast(object sender, RoutedEventArgs e) => ToggleFast();

    private void OnControls(object sender, RoutedEventArgs e) => _host.ShowControls(Console);

    private void TogglePause()
    {
        _session.Paused = !_session.Paused;
        _pausedByMinimize = false;
        RefreshButtons();
        ShowBar();
    }

    private void ToggleMute()
    {
        _session.Muted = !_session.Muted;
        State.Settings.Silencio = _session.Muted;
        State.SaveSettings();
        RefreshButtons();
        _host.ShowToast(_session.Muted ? "Sonido quitado" : "Sonido puesto");
    }

    private void ToggleFast()
    {
        _session.Fast = !_session.Fast;
        RefreshButtons();
    }

    /** Al minimizar la ventana el juego se pausa; al volver sigue solo. */
    public void OnMinimized(bool minimized)
    {
        if (minimized && !_session.Paused)
        {
            _session.Paused = true;
            _pausedByMinimize = true;
        }
        else if (!minimized && _pausedByMinimize)
        {
            _session.Paused = false;
            _pausedByMinimize = false;
        }
        _session.ClearKeys();
        RefreshButtons();
    }

    private async void RequestExit()
    {
        if (_asking) return;
        _asking = true;
        var wasPaused = _session.Paused;
        _session.Paused = true;
        RefreshButtons();
        ShowBar();
        var text = Console.IsArcade
            ? "En las recreativas la partida no se guarda: la próxima vez empezará desde el principio."
            : !Console.Resumable
                ? "Lo que hayas guardado desde el menú del propio juego se conserva, pero el punto exacto donde estás ahora no."
                : "La partida se guarda sola: la próxima vez seguirás justo donde lo dejas.";
        var ok = await _host.ShowMessage("¿Salir de la partida?", text, "Salir", "Seguir jugando");
        _asking = false;
        if (ok)
        {
            _host.LeaveGame();
            return;
        }
        _session.Paused = wasPaused;
        RefreshButtons();
    }

    private async void RequestReset()
    {
        if (_asking) return;
        _asking = true;
        var wasPaused = _session.Paused;
        _session.Paused = true;
        RefreshButtons();
        var ok = await _host.ShowMessage("¿Reiniciar el juego?",
            "Empieza otra vez como al encender la consola. Lo que no hayas guardado dentro del juego se perderá.", "Reiniciar", "Cancelar");
        _asking = false;
        _session.Paused = wasPaused;
        if (ok)
        {
            _session.RequestReset();
            _host.ShowToast("Juego reiniciado");
        }
        RefreshButtons();
    }

    // ---------------------------------------------------------------- menú ⋮

    private void OnMore(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu();
        menu.Items.Add(Item(_session.Paused ? "Seguir jugando" : "Pausa", TogglePause, "F5"));
        menu.Items.Add(Item("Reiniciar el juego", RequestReset, "F2"));
        menu.Items.Add(new Separator());
        if (Console.Id == Consoles.GB.Id)
        {
            var palette = new MenuItem { Header = "Colores de la pantalla" };
            foreach (var (label, value) in GbPalettes.All)
                palette.Items.Add(Item(label, () => SetPalette(value), isChecked: State.Settings.Palette(Console) == value));
            menu.Items.Add(palette);
        }
        var image = new MenuItem { Header = "Imagen" };
        foreach (var (id, label) in ScreenFilters.All)
            image.Items.Add(Item(label, () => SetFilter(id), isChecked: State.Settings.Filtro == id));
        menu.Items.Add(image);
        menu.Items.Add(Item("Silenciar", ToggleMute, "F3", _session.Muted));
        menu.Items.Add(Item("Avance rápido ×2", ToggleFast, "F4", _session.Fast));
        menu.Items.Add(Item("Pantalla completa", _host.ToggleFullscreen, "F11", _host.IsFullscreen));
        menu.Items.Add(new Separator());
        menu.Items.Add(Item("Controles…", () => _host.ShowControls(Console), "F1"));
        if (Console.MaxPlayers >= 2)
        {
            menu.Items.Add(Item("Dos jugadores con dos mandos", ToggleTwoPlayers, isChecked: State.Settings.DosJugadores));
            var swap = Item("Intercambiar los mandos (J1 ⇄ J2)", SwapPlayers, isChecked: State.Settings.JugadoresCambiados);
            swap.IsEnabled = State.Settings.DosJugadores;
            menu.Items.Add(swap);
        }
        menu.Items.Add(new Separator());
        menu.Items.Add(Item("Salir de la partida", RequestExit, "Esc"));
        menu.Opened += (_, _) => _menuOpen = true;
        menu.Closed += (_, _) =>
        {
            _menuOpen = false;
            ShowBar();
        };
        menu.PlacementTarget = MoreButton;
        menu.Placement = PlacementMode.Bottom;
        menu.IsOpen = true;
    }

    private void ToggleTwoPlayers()
    {
        State.Settings.DosJugadores = !State.Settings.DosJugadores;
        State.SaveSettings();
        _host.ShowToast(State.Settings.DosJugadores ? "Dos jugadores: el segundo mando es el jugador 2" : "Un jugador: todos los mandos manejan al jugador 1");
    }

    private void SwapPlayers()
    {
        State.Settings.JugadoresCambiados = !State.Settings.JugadoresCambiados;
        State.SaveSettings();
        _host.ShowToast(State.Settings.JugadoresCambiados ? "Mandos cambiados: el primero es ahora el jugador 2" : "Mandos en su orden: el primero es el jugador 1");
    }

    private static MenuItem Item(string header, Action action, string? gesture = null, bool? isChecked = null)
    {
        var item = new MenuItem { Header = header, InputGestureText = gesture ?? "" };
        if (isChecked != null) item.IsChecked = isChecked.Value;
        item.Click += (_, _) => action();
        return item;
    }

    // ---------------------------------------------------------------- teclado

    /** Una tecla pulsada durante la partida: los atajos de la app o, si no, una tecla del juego. */
    public void HandleKeyDown(Key key, bool repeat)
    {
        switch (key)
        {
            case Key.Escape:
                if (!repeat) RequestExit();
                return;
            case Key.F1:
                if (!repeat) _host.ShowControls(Console);
                return;
            case Key.F2:
                if (!repeat) RequestReset();
                return;
            case Key.F3:
                if (!repeat) ToggleMute();
                return;
            case Key.F4:
                if (!repeat) ToggleFast();
                return;
            case Key.F5:
            case Key.Pause:
                if (!repeat) TogglePause();
                return;
        }
        _session.SetKey(key, true);
    }

    public void HandleKeyUp(Key key) => _session.SetKey(key, false);
}
