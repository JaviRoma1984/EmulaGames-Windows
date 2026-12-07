using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using EmulaGames.Data;
using EmulaGames.Libretro;
using EmulaGames.UI;

namespace EmulaGames;

/**
 * La ventana: aloja la pantalla principal o la de juego, y por encima los diálogos, los avisos cortos y el panel de
 * controles. También lee los mandos para moverse por los menús (en partida los lee el emulador).
 */
public partial class MainWindow : Window, IAppHost
{
    public AppState State { get; } = new();

    private readonly HomeView _home = new();
    private EmulatorSession? _session;
    private PlayerView? _player;
    private string? _failure;
    private bool _opening;
    private bool _closeAfterGame;
    private ControlsPanel? _controls;
    private bool _pausedForControls;

    private readonly DispatcherTimer _padTimer = new(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(16) };
    private readonly DispatcherTimer _toastTimer = new() { Interval = TimeSpan.FromMilliseconds(3400) };
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly Dictionary<PadKey, double> _padHeld = new();
    private readonly (bool Up, bool Down, bool Left, bool Right)[] _stick = new (bool, bool, bool, bool)[Pads.Count];

    public MainWindow()
    {
        InitializeComponent();
        var s = State.Settings;
        if (s.VentanaAncho >= MinWidth && s.VentanaAlto >= MinHeight)
        {
            Width = Math.Min(s.VentanaAncho, SystemParameters.WorkArea.Width);
            Height = Math.Min(s.VentanaAlto, SystemParameters.WorkArea.Height);
        }
        if (s.Maximizada) WindowState = WindowState.Maximized;
        Host.Content = _home;
        _padTimer.Tick += OnPadTick;
        _toastTimer.Tick += (_, _) =>
        {
            _toastTimer.Stop();
            Toast.BeginAnimation(OpacityProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(420)));
        };
        SourceInitialized += (_, _) =>
        {
            DarkTitleBar();
            // Windows avisa a las ventanas cuando se enchufa o se quita un aparato: entonces se buscan los mandos USB.
            HwndSource.FromHwnd(new WindowInteropHelper(this).Handle)?.AddHook((IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled) =>
            {
                const int WmDeviceChange = 0x0219;
                if (msg == WmDeviceChange) GenericPads.DevicesChanged();
                return IntPtr.Zero;
            });
        };
        Loaded += OnLoaded;
        Activated += (_, _) =>
        {
            if (_session == null) _home.RefreshIfStale();
        };
        Deactivated += (_, _) =>
        {
            _session?.ClearKeys();
            _padHeld.Clear();
        };
        StateChanged += (_, _) => _player?.OnMinimized(WindowState == WindowState.Minimized);
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        _home.Init(this);
        if (State.Settings.PantallaCompleta) SetFullscreen(true);
        _padTimer.Start();

        // ¿La última vez se cerró la app de golpe con un juego abierto?
        var crashed = State.Library.TakeCrashedGame();
        if (crashed is { } c)
        {
            var psp = c.Id.StartsWith(Consoles.PSP.Id + "/", StringComparison.Ordinal);
            var retry = await ShowMessage("La última partida se cerró de golpe",
                $"«{c.Title}» ({c.Console}) cerró la app la última vez. " +
                (psp ? "A partir de ahora se abrirá en modo seguro: va algo más lento, pero se cae mucho menos." : "Puede que el archivo esté estropeado o que el emulador no se lleve bien con ese juego.") +
                "\n\nSi vuelve a pasar, el registro está en " + AppPaths.LogFile,
                "Reintentar ahora", "Ahora no");
            if (retry) await RetryGame(c.Id);
        }
    }

    private async Task RetryGame(string id)
    {
        var snapshot = await Task.Run(() => State.Library.Scan());
        var game = snapshot.Games.FirstOrDefault(g => g.Id == id);
        if (game != null) Play(game);
        else ShowToast("Ese juego ya no está en tu carpeta");
    }

    // ---------------------------------------------------------------- barra de título oscura y pantalla completa

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    private void DarkTitleBar()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        var on = 1;
        DwmSetWindowAttribute(hwnd, 20, ref on, sizeof(int)); // DWMWA_USE_IMMERSIVE_DARK_MODE
        var caption = 0x00170F0D; // COLORREF (0x00BBGGRR) del fondo #0D0F17
        DwmSetWindowAttribute(hwnd, 35, ref caption, sizeof(int)); // DWMWA_CAPTION_COLOR (Windows 11)
    }

    public bool IsFullscreen { get; private set; }
    private WindowState _stateBeforeFullscreen = WindowState.Normal;

    public void ToggleFullscreen() => SetFullscreen(!IsFullscreen);

    private void SetFullscreen(bool on)
    {
        if (on == IsFullscreen) return;
        IsFullscreen = on;
        if (on)
        {
            _stateBeforeFullscreen = WindowState;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            if (WindowState == WindowState.Maximized) WindowState = WindowState.Normal; // para que tape también la barra de tareas
            WindowState = WindowState.Maximized;
        }
        else
        {
            WindowStyle = WindowStyle.SingleBorderWindow;
            ResizeMode = ResizeMode.CanResize;
            WindowState = _stateBeforeFullscreen == WindowState.Minimized ? WindowState.Normal : _stateBeforeFullscreen;
        }
        State.Settings.PantallaCompleta = on;
        State.SaveSettings();
    }

    // ---------------------------------------------------------------- diálogo y avisos

    private TaskCompletionSource<bool>? _dialog;

    /** Un diálogo dentro de la ventana. Devuelve true si se elige [primary] (Intro o A del mando) y false si no (Esc o B). */
    public Task<bool> ShowMessage(string title, string message, string primary, string? secondary = null)
    {
        _dialog?.TrySetResult(false);
        var tcs = new TaskCompletionSource<bool>();
        _dialog = tcs;
        DialogTitle.Text = title;
        DialogText.Text = message;
        DialogPrimary.Content = primary;
        DialogSecondary.Content = secondary;
        DialogSecondary.Visibility = secondary == null ? Visibility.Collapsed : Visibility.Visible;
        DialogKeys.Text = secondary == null ? "Intro o (A) del mando" : "Intro o (A): " + primary + "   ·   Esc o (B): " + secondary;
        DialogLayer.Visibility = Visibility.Visible;
        _session?.ClearKeys();
        return tcs.Task;
    }

    private void CloseDialog(bool result)
    {
        var tcs = _dialog;
        _dialog = null;
        DialogLayer.Visibility = Visibility.Collapsed;
        tcs?.TrySetResult(result);
    }

    private void OnDialogPrimary(object sender, RoutedEventArgs e) => CloseDialog(true);

    private void OnDialogSecondary(object sender, RoutedEventArgs e) => CloseDialog(false);

    public void ShowToast(string text)
    {
        ToastText.Text = text;
        Toast.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(160)));
        _toastTimer.Stop();
        _toastTimer.Start();
    }

    private void ShowBusy(ConsoleDef console, string text, string hint)
    {
        BusyArt.Console = console;
        BusyText.Text = text;
        BusyHint.Text = hint;
        Busy.Visibility = Visibility.Visible;
    }

    private void HideBusy() => Busy.Visibility = Visibility.Collapsed;

    // ---------------------------------------------------------------- partidas

    /** Abre [game]: prepara el archivo (fuera del hilo de la interfaz), arranca el emulador y enseña la pantalla de juego. */
    public async void Play(Game game)
    {
        if (_session != null || _opening) return;
        _opening = true;
        var first = !File.Exists(Path.Combine(AppPaths.Cores, game.Console.Core));
        ShowBusy(game.Console, $"Abriendo «{game.Title}»…",
            first ? $"La primera vez se prepara el emulador de {game.Console.Name}: tarda un poco más."
            : game.Console.BigFiles || game.Console.Id == Consoles.PSP.Id ? "Los juegos de disco tardan unos segundos en arrancar." : "");
        string romPath;
        try
        {
            romPath = await Task.Run(() => State.Library.Prepare(game));
        }
        catch (Exception e)
        {
            HideBusy();
            _opening = false;
            if (e is not CannotPlayException) AppLog.Write("No se pudo preparar el juego: " + e);
            await ShowMessage($"No se puede jugar a «{game.Title}»", e is CannotPlayException c ? c.UserMessage : "No se pudo preparar el juego: " + e.Message, "Entendido");
            return;
        }

        _failure = null;
        var session = new EmulatorSession(game, romPath, State.Settings, State.Library);
        _session = session;
        _player = new PlayerView(this, session);
        session.Failed += message => _failure = message; // llega antes que Ended, desde el mismo hilo
        session.Started += () => Dispatcher.BeginInvoke(() =>
        {
            if (_session != session) return;
            HideBusy();
            _player?.OnStarted();
        });
        session.Ended += () => Dispatcher.BeginInvoke(() => OnSessionEnded(session));
        Host.Content = _player;
        _opening = false;
        session.Start();
    }

    /** Sale de la partida: el emulador guarda y se cierra, y luego se vuelve a la pantalla principal. */
    public void LeaveGame()
    {
        if (_session == null) return;
        ShowBusy(_session.Console, _session.Console.Resumable && _session.Interacted ? "Guardando la partida…" : "Saliendo…", "");
        _session.Paused = false;
        _session.Stop();
    }

    private async void OnSessionEnded(EmulatorSession session)
    {
        if (_session != session) return;
        var failure = _failure;
        _player?.Detach();
        _player = null;
        _session = null;
        session.Dispose();
        HideBusy();
        CloseControls();
        Host.Content = _home;
        if (_closeAfterGame)
        {
            Close();
            return;
        }
        _home.Rescan();
        if (failure != null) await ShowMessage($"No se pudo abrir «{session.Game.Title}»", failure, "Entendido");
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (_session != null)
        {
            // Primero se guarda la partida; la ventana se cierra sola en cuanto el emulador termina.
            e.Cancel = true;
            if (_closeAfterGame) return;
            _closeAfterGame = true;
            LeaveGame();
            var guard = new DispatcherTimer { Interval = TimeSpan.FromSeconds(10) };
            guard.Tick += (_, _) =>
            {
                guard.Stop();
                AppLog.Write("El emulador no terminó a tiempo al cerrar la ventana");
                Application.Current.Shutdown();
            };
            guard.Start();
            return;
        }
        if (!IsFullscreen)
        {
            State.Settings.Maximizada = WindowState == WindowState.Maximized;
            var bounds = WindowState == WindowState.Normal ? new Rect(Left, Top, Width, Height) : RestoreBounds;
            if (!bounds.IsEmpty)
            {
                State.Settings.VentanaAncho = bounds.Width;
                State.Settings.VentanaAlto = bounds.Height;
            }
            State.SaveSettings();
        }
        _padTimer.Stop();
        base.OnClosing(e);
    }

    // ---------------------------------------------------------------- controles

    public void ShowControls(ConsoleDef console)
    {
        if (_controls != null) return;
        if (_session != null && !_session.Paused)
        {
            _session.Paused = true;
            _pausedForControls = true;
        }
        _session?.ClearKeys();
        _controls = new ControlsPanel(this, console, CloseControls);
        ControlsLayer.Children.Add(_controls);
        ControlsLayer.Visibility = Visibility.Visible;
    }

    private void CloseControls()
    {
        if (_controls == null) return;
        ControlsLayer.Children.Clear();
        ControlsLayer.Visibility = Visibility.Collapsed;
        _controls = null;
        _session?.ReloadInputMap();
        if (_pausedForControls && _session != null) _session.Paused = false;
        _pausedForControls = false;
        _player?.RefreshButtons();
    }

    // ---------------------------------------------------------------- teclado

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key == Key.F11 || (key == Key.Enter && (Keyboard.Modifiers & ModifierKeys.Alt) != 0))
        {
            if (!e.IsRepeat) ToggleFullscreen();
            e.Handled = true;
            return;
        }
        if (_dialog != null)
        {
            if (key is Key.Enter or Key.Space) CloseDialog(true);
            else if (key == Key.Escape) CloseDialog(false);
            e.Handled = true;
            return;
        }
        if (_controls != null)
        {
            _controls.HandleKey(key);
            e.Handled = true;
            return;
        }
        if (Busy.Visibility == Visibility.Visible)
        {
            e.Handled = true;
            return;
        }
        if (_player != null)
        {
            _player.HandleKeyDown(key, e.IsRepeat);
            e.Handled = true;
            return;
        }
        if (_home.HandleKey(key)) e.Handled = true;
        else base.OnPreviewKeyDown(e);
    }

    protected override void OnPreviewKeyUp(KeyEventArgs e)
    {
        if (_player != null)
        {
            _player.HandleKeyUp(e.Key == Key.System ? e.SystemKey : e.Key);
            e.Handled = true;
            return;
        }
        base.OnPreviewKeyUp(e);
    }

    // ---------------------------------------------------------------- mandos fuera de la partida

    private static readonly PadKey[] AllPadKeys = Enum.GetValues<PadKey>();

    private void OnPadTick(object? sender, EventArgs e)
    {
        if (!IsActive)
        {
            _padHeld.Clear();
            return;
        }
        var pressed = new HashSet<PadKey>();
        for (var i = 0; i < Pads.Count; i++)
        {
            var s = Pads.Read(i);
            if (!s.Connected) continue;
            foreach (var k in AllPadKeys)
                if (s.Has(k)) pressed.Add(k);
            var d = _stick[i] = StickMath.ToDpad(s.LX, s.LY, _stick[i]);
            if (d.Up) pressed.Add(PadKey.DpadUp);
            if (d.Down) pressed.Add(PadKey.DpadDown);
            if (d.Left) pressed.Add(PadKey.DpadLeft);
            if (d.Right) pressed.Add(PadKey.DpadRight);
        }
        var now = _clock.Elapsed.TotalMilliseconds;
        foreach (var k in _padHeld.Keys.ToList())
            if (!pressed.Contains(k)) _padHeld.Remove(k);
        foreach (var k in pressed)
        {
            if (!_padHeld.TryGetValue(k, out var next))
            {
                _padHeld[k] = now + 420;
                OnPadPressed(k);
            }
            else if (now >= next && k is PadKey.DpadUp or PadKey.DpadDown or PadKey.DpadLeft or PadKey.DpadRight or PadKey.LeftTrigger or PadKey.RightTrigger)
            {
                _padHeld[k] = now + 110;
                OnPadPressed(k);
            }
        }
    }

    private void OnPadPressed(PadKey key)
    {
        if (_dialog != null)
        {
            if (key == PadKey.A) CloseDialog(true);
            else if (key == PadKey.B) CloseDialog(false);
            return;
        }
        if (_controls != null)
        {
            _controls.OnPad(key);
            return;
        }
        if (_session != null || Busy.Visibility == Visibility.Visible) return; // en partida, los mandos son del juego
        _home.OnPad(key);
    }
}
