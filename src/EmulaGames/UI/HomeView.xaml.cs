using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using EmulaGames.Data;
using EmulaGames.Libretro;

namespace EmulaGames.UI;

/** Lo que la pantalla principal y la de juego piden a la ventana. */
public interface IAppHost
{
    AppState State { get; }
    Task<bool> ShowMessage(string title, string message, string primary, string? secondary = null);
    void ShowToast(string text);
    void Play(Game game);
    void ShowControls(ConsoleDef console);
    void ToggleFullscreen();
    bool IsFullscreen { get; }
    /** Sale de la partida (guarda y vuelve a la pantalla principal). */
    void LeaveGame();
}

/**
 * Pantalla principal, en dos partes:
 *  - el MENÚ DE CONSOLAS en horizontal (un carrusel: la consola elegida en el centro, más grande, y las demás a los
 *    lados; se pasa de una a otra con ← →, la rueda del ratón, las flechas de los lados o la cruceta del mando);
 *  - al elegir una (clic en la del centro, Intro o A), sus JUEGOS a pantalla completa: la lista a la izquierda y la
 *    carátula del juego seleccionado a la derecha. Esc (o B) vuelve a las consolas.
 */
public partial class HomeView : UserControl
{
    private const double CardW = 236, CardH = 300, Gap = 30;
    /** Hueco de cada flecha (52 de botón + 12 de separación) y margen interior del carrusel (para el borde y el brillo). */
    private const double ArrowRoom = 64, EdgePad = 16;
    private static readonly TimeSpan HoldTime = TimeSpan.FromSeconds(3);

    private const string MenuHints = "← → cambiar de consola   ·   Intro o clic en la del centro: ver sus juegos   ·   F11 pantalla completa   ·   Mando: cruceta o LB/RB y (A)";
    private const string GamesHints = "↑ ↓ elegir juego   ·   Intro jugar   ·   F (o mantener pulsado 3 s) favorito   ·   ← → otra consola   ·   Esc volver   ·   Mando: (A) jugar, (Y) favorito, (B) volver";

    private IAppHost _host = null!;
    private AppState State => _host.State;

    private readonly List<Border> _cards = [];
    private readonly List<ConsoleArt> _arts = [];
    private readonly List<TextBlock> _chips = [];
    private readonly List<Ellipse> _dots = [];
    private readonly TranslateTransform _shift = new();
    private int _selected;
    /** Cuántas consolas caben enteras a la vez en el carrusel (siempre impar). */
    private int _slots = 3;
    private bool _gamesOpen;

    private LibrarySnapshot _snapshot = LibrarySnapshot.Empty;
    private bool _scanning;
    private bool _scannedOnce;
    private DateTime _lastScan = DateTime.MinValue;
    private List<GameRow> _rows = [];

    private readonly DispatcherTimer _holdTimer = new() { Interval = TimeSpan.FromMilliseconds(30) };
    private GameRow? _holdRow;
    private DateTime _holdStart;
    private bool _holdFired;

    private int _coverRequest;
    private CancellationTokenSource? _prefetch;
    private string? _coverGameId;

    public HomeView()
    {
        InitializeComponent();
        Strip.RenderTransform = _shift;
        CarouselArea.SizeChanged += (_, _) => FitCarousel();
        MenuPage.SizeChanged += (_, _) => FitHeight();
        _holdTimer.Tick += OnHoldTick;
        Hints.Text = MenuHints;
    }

    public ConsoleDef SelectedConsole => Consoles.All[_selected];

    public void Init(IAppHost host)
    {
        _host = host;
        BuildCards();
        var last = Consoles.All.ToList().FindIndex(c => c.Id == State.Settings.UltimaConsola);
        Select(Math.Max(0, last), animate: false);
        UpdateFolderChip();
        State.Library.EnsureDemos();
        Rescan();
    }

    // ================================================================ menú de consolas

    private void BuildCards()
    {
        for (var i = 0; i < Consoles.All.Count; i++)
        {
            var c = Consoles.All[i];
            var start = Pal.FromArgb(c.ColorStart);
            var art = new ConsoleArt { Console = c, Height = 168, Margin = new Thickness(18, 24, 18, 8) };
            var name = new TextBlock { Text = c.Name, FontSize = 22, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center };
            var sub = new TextBlock
            {
                Text = c.Subtitle, FontSize = 12.5, Foreground = Pal.Brush(Pal.TextDim), HorizontalAlignment = HorizontalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(12, 4, 12, 0),
            };
            var chipText = new TextBlock { FontSize = 12.5, FontWeight = FontWeights.SemiBold, Foreground = Pal.Brush(Pal.Text) };
            var chip = new Border
            {
                Child = chipText, CornerRadius = new CornerRadius(13), Padding = new Thickness(12, 4, 12, 4), Margin = new Thickness(0, 12, 0, 0),
                Background = Pal.Brush(Pal.WithAlpha(start, 0.22)), HorizontalAlignment = HorizontalAlignment.Center,
            };
            var content = new StackPanel();
            content.Children.Add(art);
            content.Children.Add(name);
            content.Children.Add(sub);
            content.Children.Add(chip);
            var card = new Border
            {
                Width = CardW, Height = CardH, CornerRadius = new CornerRadius(26), Child = content, Cursor = Cursors.Hand,
                BorderThickness = new Thickness(2), BorderBrush = Brushes.Transparent,
                Background = new LinearGradientBrush
                {
                    StartPoint = new Point(0.5, 0), EndPoint = new Point(0.5, 1),
                    GradientStops = { new GradientStop(Pal.WithAlpha(start, 0.30), 0), new GradientStop(Pal.Surface, 0.75) },
                },
                RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = new ScaleTransform(0.82, 0.82),
            };
            var index = i;
            card.MouseLeftButtonUp += (_, e) =>
            {
                // Clic en la del centro: se abren sus juegos; en una de los lados: se pone en el centro.
                if (index == _selected) OpenGames();
                else Select(index, animate: true);
                e.Handled = true;
            };
            Canvas.SetLeft(card, i * (CardW + Gap));
            Canvas.SetTop(card, 30);
            Strip.Children.Add(card);
            _cards.Add(card);
            _arts.Add(art);
            _chips.Add(chipText);

            var dot = new Ellipse { Width = 8, Height = 8, Margin = new Thickness(5, 0, 5, 0), Fill = Pal.Brush(Pal.Outline), Cursor = Cursors.Hand };
            dot.MouseLeftButtonUp += (_, _) => Select(index, animate: true);
            Dots.Children.Add(dot);
            _dots.Add(dot);
        }
    }

    /** Elige la consola [index]: se centra en el carrusel con una animación corta. */
    public void Select(int index, bool animate)
    {
        if (_cards.Count == 0) return;
        index = Math.Clamp(index, 0, _cards.Count - 1);
        var changed = index != _selected;
        _selected = index;
        var width = double.IsNaN(Carousel.Width) ? Carousel.ActualWidth : Carousel.Width;
        var target = width / 2 - (index * (CardW + Gap) + CardW / 2);
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        var time = TimeSpan.FromMilliseconds(animate ? 320 : 0);
        _shift.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(target, time) { EasingFunction = ease });
        for (var i = 0; i < _cards.Count; i++)
        {
            var on = i == index;
            var card = _cards[i];
            var scale = (ScaleTransform)card.RenderTransform;
            var s = on ? 1.0 : 0.80;
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(s, time) { EasingFunction = ease });
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(s, time) { EasingFunction = ease });
            // Las que no caben enteras no se ven (ni se pueden pulsar): nunca hay una consola cortada.
            var shown = Math.Abs(i - index) <= _slots / 2;
            card.IsHitTestVisible = shown;
            card.BeginAnimation(OpacityProperty, new DoubleAnimation(on ? 1 : shown ? 0.55 : 0, time));
            var color = Pal.FromArgb(Consoles.All[i].ColorStart);
            card.BorderBrush = on ? Pal.Brush(Pal.WithAlpha(color, 0.9)) : Brushes.Transparent;
            card.Effect = on ? new DropShadowEffect { Color = color, BlurRadius = 46, ShadowDepth = 0, Opacity = 0.55 } : null;
            card.ToolTip = on ? $"Ver los juegos de {Consoles.All[i].Name} (Intro)" : Consoles.All[i].Name;
            Panel.SetZIndex(card, on ? 10 : 0);
            _dots[i].Fill = Pal.Brush(on ? color : Pal.Outline);
            _dots[i].Width = on ? 22 : 8;
        }
        PrevButton.IsEnabled = index > 0;
        NextButton.IsEnabled = index < _cards.Count - 1;
        if (changed && _host != null)
        {
            State.Settings.UltimaConsola = SelectedConsole.Id;
            State.SaveSettings();
        }
        UpdateMenuInfo();
        if (_gamesOpen) ShowGamesHeader();
        UpdateList(keepGame: null);
    }

    /**
     * El carrusel ocupa el alto que haya: con la ventana baja se encoge (hasta un 62 %) y con la ventana alta crece
     * (hasta un 130 %). FitCarousel cuenta después cuántas consolas caben enteras a lo ancho.
     */
    private void FitHeight()
    {
        const double carouselHeight = 384;
        var room = MenuPage.ActualHeight - (MenuInfoText.ActualHeight + MenuInfoButton.ActualHeight + 50);
        var s = Math.Clamp(room / carouselHeight, 0.62, 1.3);
        CarouselArea.LayoutTransform = Math.Abs(s - 1) < 0.001 ? Transform.Identity : new ScaleTransform(s, s);
    }

    /** Ajusta el ancho del carrusel a un número entero e impar de consolas según lo que quepa entre las flechas. */
    private void FitCarousel()
    {
        var avail = CarouselArea.ActualWidth - 2 * ArrowRoom;
        if (avail <= 0) return;
        var n = (int)Math.Floor((avail - 2 * EdgePad + Gap) / (CardW + Gap));
        n = Math.Clamp(n, 1, Math.Max(1, Consoles.All.Count));
        if (n % 2 == 0) n--;
        _slots = n;
        Carousel.Width = n * CardW + (n - 1) * Gap + 2 * EdgePad;
        Select(_selected, animate: false);
    }

    public void Move(int delta) => Select(_selected + delta, animate: true);

    private void OnPrev(object sender, RoutedEventArgs e) => Move(-1);

    private void OnNext(object sender, RoutedEventArgs e) => Move(1);

    private void OnCarouselWheel(object sender, MouseWheelEventArgs e)
    {
        Move(e.Delta > 0 ? -1 : 1);
        e.Handled = true;
    }

    private void UpdateCards()
    {
        var locked = State.Settings.Carpeta == null;
        for (var i = 0; i < _cards.Count; i++)
        {
            var c = Consoles.All[i];
            _arts[i].Dim = locked;
            var n = _snapshot.Of(c).Count;
            _chips[i].Text = locked ? "🔒  Bloqueado" : _scanning && !_scannedOnce ? "Buscando…" : n == 0 ? "Sin juegos" : n == 1 ? "1 juego" : $"{n} juegos";
        }
        UpdateMenuInfo();
    }

    /** El texto de debajo del carrusel: qué hacer ahora. */
    private void UpdateMenuInfo()
    {
        if (_host == null) return;
        var locked = State.Settings.Carpeta == null;
        MenuInfoButton.Visibility = locked ? Visibility.Visible : Visibility.Collapsed;
        MenuInfoText.Text = locked
            ? "Las consolas están bloqueadas hasta que elijas la carpeta donde guardas tus juegos (vale un disco externo o un pendrive). La app la recorre con sus subcarpetas y reparte sola cada juego en su consola."
            : $"Pulsa en {SelectedConsole.Name} (o Intro) para ver sus juegos";
    }

    // ================================================================ juegos de una consola

    /** Abre los juegos de la consola elegida a pantalla completa (si aún no hay carpeta, primero se elige). */
    public void OpenGames()
    {
        if (State.Settings.Carpeta == null)
        {
            ChooseFolder();
            return;
        }
        _gamesOpen = true;
        Header.Visibility = Visibility.Collapsed;
        MenuPage.Visibility = Visibility.Collapsed;
        GamesPage.Visibility = Visibility.Visible;
        Hints.Text = GamesHints;
        ShowGamesHeader();
        UpdateList(keepGame: null);
        ShowCover(SelectedGame, force: true);
    }

    /** Vuelve al menú de consolas. */
    public void CloseGames()
    {
        _gamesOpen = false;
        CancelHold();
        GamesPage.Visibility = Visibility.Collapsed;
        Header.Visibility = Visibility.Visible;
        MenuPage.Visibility = Visibility.Visible;
        Hints.Text = MenuHints;
        _coverRequest++;
        StopPrefetch();
    }

    private void OnBack(object sender, RoutedEventArgs e) => CloseGames();

    private void ShowGamesHeader()
    {
        var c = SelectedConsole;
        GamesArt.Console = c;
        CoverArt.Console = c;
        ListTitle.Text = c.Name;
        var start = Pal.FromArgb(c.ColorStart);
        CoverPanel.Background = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0), EndPoint = new Point(1, 1),
            GradientStops = { new GradientStop(Pal.WithAlpha(start, 0.22), 0), new GradientStop(Pal.Surface, 0.7) },
        };
    }

    // ---------------------------------------------------------------- carpeta de juegos

    private void UpdateFolderChip()
    {
        var folder = State.Settings.Carpeta;
        if (folder == null)
        {
            FolderIcon.Text = "!";
            FolderIcon.Foreground = Pal.Brush(Pal.Accent);
            FolderText.Text = "Elige tu carpeta de juegos";
            FolderChip.BorderBrush = Pal.Brush(Pal.Accent);
            Subtitle.Text = "Elige tu carpeta de juegos para desbloquear las consolas";
        }
        else
        {
            FolderIcon.Text = _snapshot.FolderReadable ? "✓" : "!";
            FolderIcon.Foreground = Pal.Brush(_snapshot.FolderReadable ? Pal.Good : Pal.Warn);
            var name = new DirectoryInfo(folder).Name;
            FolderText.Text = _snapshot.FolderReadable ? $"{name} · {_snapshot.FoundInFolder} juegos" : $"No puedo leer «{name}»";
            FolderChip.BorderBrush = Pal.Brush(Pal.Outline);
            Subtitle.Text = "Elige tu consola";
        }
        FolderChip.ToolTip = folder ?? "Todavía no has elegido tu carpeta de juegos";
        OpenFolderButton.Visibility = folder != null ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnFolderChip(object sender, RoutedEventArgs e) => ChooseFolder();

    private void OnChooseFolder(object sender, RoutedEventArgs e) => ChooseFolder();

    /** El selector de carpetas de Windows: los juegos se reparten solos por consola (también en subcarpetas). */
    public void ChooseFolder()
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog
        {
            Title = "Selecciona tu carpeta de juegos",
            InitialDirectory = State.Settings.Carpeta ?? Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
        };
        if (dialog.ShowDialog(Window.GetWindow(this)) != true) return;
        State.Settings.Carpeta = dialog.FolderName;
        State.SaveSettings();
        Rescan(report: true);
    }

    private void OnOpenFolder(object sender, RoutedEventArgs e) => OpenFolder(State.Settings.Carpeta);

    private void OpenFolder(string? path, bool select = false)
    {
        if (path == null) return;
        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", select ? $"/select,\"{path}\"" : $"\"{path}\"") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            _host.ShowToast("No se pudo abrir el explorador: " + ex.Message);
        }
    }

    // ---------------------------------------------------------------- lectura de la carpeta

    /** Vuelve a leer la carpeta si hace rato que no se lee (al volver a la ventana: los juegos nuevos aparecen solos). */
    public void RefreshIfStale()
    {
        if (_host == null) return; // la ventana se activa antes de cargar la pantalla
        if (!_scanning && DateTime.Now - _lastScan > TimeSpan.FromSeconds(4)) Rescan();
    }

    public async void Rescan(bool report = false)
    {
        if (_host == null || _scanning) return;
        _scanning = true;
        UpdateCards();
        UpdateList(keepGame: SelectedGame?.Game.Id);
        var snapshot = await Task.Run(() => State.Library.Scan());
        _snapshot = snapshot;
        _scanning = false;
        _scannedOnce = true;
        _lastScan = DateTime.Now;
        UpdateFolderChip();
        UpdateCards();
        UpdateList(keepGame: SelectedGame?.Game.Id);
        if (report)
        {
            _host.ShowToast(!snapshot.FolderReadable ? "No se pudo leer la carpeta elegida"
                : snapshot.FoundInFolder == 0 ? "Carpeta elegida, pero no hay juegos de ninguna consola dentro"
                : $"Carpeta enlazada: {snapshot.FoundInFolder} juegos reconocidos");
        }
    }

    // ---------------------------------------------------------------- lista de juegos

    private GameRow? SelectedGame => Games.SelectedItem as GameRow;

    private void UpdateList(string? keepGame)
    {
        if (_host == null) return;
        var c = SelectedConsole;
        var games = _snapshot.Of(c);
        ListCount.Text = State.Settings.Carpeta == null ? "" : _scanning && games.Count == 0 ? "Buscando juegos…"
            : games.Count == 1 ? "1 juego" : $"{games.Count} juegos";

        if (State.Settings.Carpeta == null)
        {
            ShowInfo("Primero elige tu carpeta de juegos",
                "Las consolas están bloqueadas hasta que elijas la carpeta donde guardas tus juegos.", button: true);
            return;
        }
        if (games.Count == 0)
        {
            if (_scanning || !_scannedOnce)
                ShowInfo($"Buscando juegos de {c.Name}…", "Con muchos archivos grandes puede tardar un poco.", button: false);
            else if (!_snapshot.FolderReadable)
                ShowInfo("No puedo leer tu carpeta de juegos", "Puede que sea un disco que ya no está conectado. Conéctalo o elige otra carpeta.", button: true);
            else
                ShowInfo($"Aún no hay juegos de {c.Name}",
                    $"En la carpeta que elegiste no hay ningún archivo {string.Join(" ", c.Extensions.Select(e => "." + e))}" +
                    (c.Id == Consoles.NEOGEO.Id ? " de Neo Geo (los .zip que necesitan neogeo.zip)" : "") +
                    ". Cópialos ahí y vuelve a la app: aparecerán solos.", button: false);
            return;
        }

        InfoPanel.Visibility = Visibility.Collapsed;
        Games.Visibility = Visibility.Visible;
        var grouped = games.Any(g => g.Favorite);
        var previous = keepGame ?? SelectedGame?.Game.Id;
        _rows = games.Select(g => new GameRow(g, grouped)).ToList();
        var view = CollectionViewSource.GetDefaultView(_rows);
        view.GroupDescriptions.Clear();
        if (grouped) view.GroupDescriptions.Add(new PropertyGroupDescription(nameof(GameRow.Section)));
        Games.ItemsSource = view;
        var index = Math.Max(0, _rows.FindIndex(r => r.Game.Id == previous));
        Games.SelectedIndex = index;
        Games.ScrollIntoView(Games.SelectedItem);
        ShowCover(SelectedGame, force: true);
        StartPrefetch(index);
    }

    /**
     * Baja de fondo las carátulas de la consola abierta, empezando por el juego elegido, para que al bajar por la lista ya
     * estén. Se para al volver al menú o al cambiar de consola (las ya bajadas se quedan guardadas).
     */
    private void StartPrefetch(int from)
    {
        StopPrefetch();
        if (!_gamesOpen || !State.Settings.CaratulasInternet || _rows.Count == 0) return;
        var games = _rows.Skip(from).Concat(_rows.Take(from)).Select(r => r.Game).ToList();
        _prefetch = new CancellationTokenSource();
        _ = Covers.PrefetchAsync(games, State.Settings.Carpeta, _prefetch.Token);
    }

    private void StopPrefetch()
    {
        _prefetch?.Cancel();
        _prefetch?.Dispose();
        _prefetch = null;
    }

    private void ShowInfo(string title, string text, bool button)
    {
        Games.ItemsSource = null;
        _rows = [];
        Games.Visibility = Visibility.Collapsed;
        InfoPanel.Visibility = Visibility.Visible;
        InfoTitle.Text = title;
        InfoText.Text = text;
        InfoButton.Visibility = button ? Visibility.Visible : Visibility.Collapsed;
        ShowCover(null, force: true);
        StopPrefetch();
    }

    public void MoveGame(int delta)
    {
        if (_rows.Count == 0) return;
        Games.SelectedIndex = Math.Clamp(Games.SelectedIndex + delta, 0, _rows.Count - 1);
        Games.ScrollIntoView(Games.SelectedItem);
    }

    private void OnGameSelected(object sender, SelectionChangedEventArgs e) => ShowCover(SelectedGame, force: false);

    public void PlaySelected()
    {
        if (SelectedGame is { } row) Play(row.Game);
    }

    private void OnPlay(object sender, RoutedEventArgs e) => PlaySelected();

    private void OnFav(object sender, RoutedEventArgs e) => ToggleFavoriteSelected();

    private async void Play(Game game)
    {
        if (game.BlockedBy != null)
        {
            await _host.ShowMessage($"«{game.Title}» no se puede jugar todavía", game.BlockedBy.Message, "Entendido");
            return;
        }
        _host.Play(game);
    }

    public void ToggleFavoriteSelected()
    {
        if (SelectedGame is { } row) ToggleFavorite(row.Game);
    }

    private void ToggleFavorite(Game game)
    {
        var now = State.Library.ToggleFavorite(game.Id);
        _host.ShowToast(now ? $"«{game.Title}» es ahora favorito: sube al principio" : $"«{game.Title}» ya no es favorito: vuelve a su sitio");
        Rescan();
    }

    private async void DeleteGame(Game game)
    {
        if (!game.IsInternal) return;
        var ok = await _host.ShowMessage($"¿Eliminar «{game.Title}»?", "Se borrará el juego y también sus partidas guardadas. Esta acción no se puede deshacer.", "Eliminar", "Cancelar");
        if (!ok) return;
        State.Library.Delete(game);
        Rescan();
    }

    // ---------------------------------------------------------------- carátula

    /**
     * Enseña a la derecha la carátula de [row]: una imagen tuya junto al juego o la de internet (si está activado en el
     * menú ⋮). Mientras se busca, o si no hay, se ve el dibujo de la consola.
     */
    private async void ShowCover(GameRow? row, bool force)
    {
        if (_host == null) return;
        if (!force && row?.Game.Id == _coverGameId) return;
        var request = ++_coverRequest;
        _coverGameId = row?.Game.Id;
        CoverImage.Source = null;
        CoverPlaceholder.Visibility = Visibility.Visible;
        if (row == null)
        {
            CoverDetails.Visibility = Visibility.Collapsed;
            CoverStatus.Text = "";
            return;
        }
        var game = row.Game;
        CoverDetails.Visibility = Visibility.Visible;
        CoverTitle.Text = game.Title;
        CoverInfo.Text = row.Subtitle;
        CoverBlocked.Visibility = game.BlockedBy != null ? Visibility.Visible : Visibility.Collapsed;
        CoverBlockedText.Text = game.BlockedBy?.Message ?? "";
        FavButton.Content = game.Favorite ? "★  Quitar de favoritos" : "☆  Favorito";
        PlayButton.IsEnabled = true;
        CoverStatus.Text = "";
        if (game.IsDemo)
        {
            CoverStatus.Text = "Demo de EmulaGames (hecha para la app)";
            return;
        }

        var path = Covers.FindLocal(game, State.Settings.Carpeta);
        if (path == null && State.Settings.CaratulasInternet)
        {
            await Task.Delay(200); // si se pasa por la lista deprisa, no se busca cada juego
            if (request != _coverRequest) return;
            CoverStatus.Text = "Buscando la carátula…";
            try
            {
                path = await Covers.FindOnlineAsync(game);
            }
            catch (Exception e)
            {
                AppLog.Write("Carátula: " + e.Message);
            }
            if (request != _coverRequest) return;
        }
        if (path == null)
        {
            CoverStatus.Text = State.Settings.CaratulasInternet
                ? "Sin carátula. Puedes poner una imagen con el mismo nombre que el juego a su lado (.png o .jpg)."
                : "Sin carátula: la búsqueda en internet está desactivada (menú ⋮). Puedes poner una imagen con el mismo nombre que el juego a su lado.";
            return;
        }
        var image = await Task.Run(() => LoadImage(path));
        if (request != _coverRequest) return;
        if (image == null)
        {
            CoverStatus.Text = "La carátula no se pudo abrir";
            return;
        }
        CoverImage.Source = image;
        CoverPlaceholder.Visibility = Visibility.Collapsed;
        CoverImage.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220)));
    }

    private static BitmapImage? LoadImage(string path)
    {
        try
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad; // así el archivo no se queda abierto
            image.UriSource = new Uri(path);
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch (Exception e)
        {
            AppLog.Write($"No se pudo abrir la carátula {path}: {e.Message}");
            return null;
        }
    }

    // ---- ratón en la lista: clic elige, doble clic juega, mantener 3 s = favorito, clic derecho = menú

    private GameRow? RowAt(object source)
    {
        var container = ItemsControl.ContainerFromElement(Games, source as DependencyObject) as ListBoxItem;
        return container?.DataContext as GameRow;
    }

    private void OnRowMouseDown(object sender, MouseButtonEventArgs e)
    {
        var row = RowAt(e.OriginalSource);
        if (row == null) return;
        Games.SelectedItem = row;
        if (e.ClickCount >= 2)
        {
            CancelHold();
            Play(row.Game);
            e.Handled = true;
            return;
        }
        _holdRow = row;
        _holdStart = DateTime.Now;
        _holdFired = false;
        _holdTimer.Start();
        e.Handled = true;
    }

    private void OnHoldTick(object? sender, EventArgs e)
    {
        if (_holdRow == null) return;
        var t = (DateTime.Now - _holdStart).TotalMilliseconds;
        if (t < 200) return; // un clic normal no enseña la barra
        _holdRow.HoldProgress = Math.Min(1, t / HoldTime.TotalMilliseconds);
        if (t >= HoldTime.TotalMilliseconds && !_holdFired)
        {
            _holdFired = true;
            var game = _holdRow.Game;
            CancelHold();
            ToggleFavorite(game);
        }
    }

    private void CancelHold()
    {
        _holdTimer.Stop();
        if (_holdRow != null) _holdRow.HoldProgress = 0;
        _holdRow = null;
    }

    private void OnRowMouseUp(object sender, MouseButtonEventArgs e) => CancelHold();

    private void OnRowMouseLeave(object sender, MouseEventArgs e) => CancelHold();

    private void OnRowRightClick(object sender, MouseButtonEventArgs e)
    {
        var row = RowAt(e.OriginalSource);
        if (row == null) return;
        Games.SelectedItem = row;
        var game = row.Game;
        var menu = new ContextMenu();
        menu.Items.Add(Item("▶  Jugar", () => Play(game), "Intro"));
        menu.Items.Add(Item(game.Favorite ? "Quitar de favoritos" : "Marcar como favorito", () => ToggleFavorite(game), "F"));
        if (!game.IsInternal) menu.Items.Add(Item("Ver el archivo en su carpeta", () => OpenFolder(game.Path, select: true)));
        if (game.IsInternal) menu.Items.Add(Item("Eliminar", () => DeleteGame(game), "Supr"));
        menu.PlacementTarget = Games;
        menu.IsOpen = true;
        e.Handled = true;
    }

    private static MenuItem Item(string header, Action action, string? gesture = null, bool? isChecked = null)
    {
        var item = new MenuItem { Header = header, InputGestureText = gesture ?? "" };
        if (isChecked != null) item.IsChecked = isChecked.Value;
        item.Click += (_, _) => action();
        return item;
    }

    // ---------------------------------------------------------------- menú ⋮

    private void OnMenu(object sender, RoutedEventArgs e) => OpenMenu(sender as Button ?? MenuButton);

    public void OpenMenu(Button? anchor = null)
    {
        var folder = State.Settings.Carpeta;
        var menu = new ContextMenu();

        var folderHeader = new StackPanel();
        folderHeader.Children.Add(new TextBlock { Text = "Selecciona tu carpeta de juegos" });
        folderHeader.Children.Add(new TextBlock
        {
            Text = folder == null ? "Todavía no has elegido ninguna" : $"{new DirectoryInfo(folder).Name} · {_snapshot.FoundInFolder} juegos",
            FontSize = 12, Foreground = Pal.Brush(folder == null ? Pal.TextDim : Pal.Good), Margin = new Thickness(0, 2, 0, 0),
        });
        var choose = new MenuItem { Header = folderHeader, IsChecked = folder != null };
        choose.Click += (_, _) => ChooseFolder();
        menu.Items.Add(choose);
        var open = Item("Abrir carpeta de juegos", () => OpenFolder(folder));
        open.IsEnabled = folder != null;
        menu.Items.Add(open);
        menu.Items.Add(Item("Volver a buscar juegos", () => Rescan(report: folder != null), "F5"));
        menu.Items.Add(new Separator());
        menu.Items.Add(Item($"Controles de {SelectedConsole.Name}…", () => _host.ShowControls(SelectedConsole), "F1"));
        menu.Items.Add(Item("Dos jugadores con dos mandos (PlayStation, MAME y NEO-GEO)", () =>
        {
            State.Settings.DosJugadores = !State.Settings.DosJugadores;
            State.SaveSettings();
        }, isChecked: State.Settings.DosJugadores));
        menu.Items.Add(Item("Buscar carátulas en internet (colección de libretro)", () =>
        {
            State.Settings.CaratulasInternet = !State.Settings.CaratulasInternet;
            State.SaveSettings();
            ShowCover(SelectedGame, force: true);
            StartPrefetch(Math.Max(0, Games.SelectedIndex));
        }, isChecked: State.Settings.CaratulasInternet));
        menu.Items.Add(Item("Pantalla completa", () => _host.ToggleFullscreen(), "F11", _host.IsFullscreen));
        menu.Items.Add(new Separator());
        menu.Items.Add(Item("Acerca de EmulaGames", ShowAbout));
        menu.PlacementTarget = anchor ?? (_gamesOpen ? GamesMenuButton : MenuButton);
        menu.Placement = PlacementMode.Bottom;
        menu.IsOpen = true;
    }

    private async void ShowAbout()
    {
        var version = typeof(HomeView).Assembly.GetName().Version;
        await _host.ShowMessage("EmulaGames para Windows",
            $"Versión {version?.ToString(3)}. La versión de escritorio de EmulaGames Android: Game Boy, Game Boy Color, Game Boy Advance, " +
            "PlayStation, PSP, recreativas (MAME) y NEO-GEO.\n\n" +
            "Emuladores (libretro): mGBA, PCSX ReARMed, PPSSPP y MAME 2003-Plus. Carátulas: libretro-thumbnails.\n" +
            $"Tus partidas y ajustes: {AppPaths.Roaming}\n" +
            $"Núcleos, BIOS, carátulas y registro: {AppPaths.Local}\n\n" +
            "La app no trae ni descarga juegos ni BIOS: usa solo copias de juegos que tengas en propiedad. Licencia GPL-3.0.",
            "Entendido");
    }

    // ---------------------------------------------------------------- teclado y mando

    /** Una tecla mientras se ve la pantalla principal (la manda la ventana). Devuelve si se ha usado. */
    public bool HandleKey(Key key)
    {
        switch (key)
        {
            case Key.F1: _host.ShowControls(SelectedConsole); return true;
            case Key.F5: Rescan(report: State.Settings.Carpeta != null); return true;
            case Key.Apps: OpenMenu(); return true;
        }
        if (!_gamesOpen)
        {
            switch (key)
            {
                case Key.Left: Move(-1); break;
                case Key.Right: Move(1); break;
                case Key.Enter:
                case Key.Space:
                case Key.Down: OpenGames(); break;
                default: return false;
            }
            return true;
        }
        switch (key)
        {
            case Key.Up: MoveGame(-1); break;
            case Key.Down: MoveGame(1); break;
            case Key.PageUp: MoveGame(-8); break;
            case Key.PageDown: MoveGame(8); break;
            case Key.Home: MoveGame(-100000); break;
            case Key.End: MoveGame(100000); break;
            case Key.Left: Move(-1); break;
            case Key.Right: Move(1); break;
            case Key.Enter:
            case Key.Space: PlaySelected(); break;
            case Key.F: ToggleFavoriteSelected(); break;
            case Key.Delete:
                if (SelectedGame is { Game.IsInternal: true } row) DeleteGame(row.Game);
                break;
            case Key.Escape:
            case Key.Back: CloseGames(); break;
            default: return false;
        }
        return true;
    }

    /** Un botón del mando (ya con su repetición al mantenerlo) mientras se ve la pantalla principal. */
    public void OnPad(PadKey key)
    {
        if (!_gamesOpen)
        {
            switch (key)
            {
                case PadKey.DpadLeft:
                case PadKey.LeftShoulder: Move(-1); break;
                case PadKey.DpadRight:
                case PadKey.RightShoulder: Move(1); break;
                case PadKey.A:
                case PadKey.Start:
                case PadKey.DpadDown: OpenGames(); break;
            }
            return;
        }
        switch (key)
        {
            case PadKey.DpadUp: MoveGame(-1); break;
            case PadKey.DpadDown: MoveGame(1); break;
            case PadKey.LeftTrigger: MoveGame(-8); break;
            case PadKey.RightTrigger: MoveGame(8); break;
            case PadKey.LeftShoulder:
            case PadKey.DpadLeft: Move(-1); break;
            case PadKey.RightShoulder:
            case PadKey.DpadRight: Move(1); break;
            case PadKey.A:
            case PadKey.Start: PlaySelected(); break;
            case PadKey.Y: ToggleFavoriteSelected(); break;
            case PadKey.B:
            case PadKey.Back: CloseGames(); break;
        }
    }
}
