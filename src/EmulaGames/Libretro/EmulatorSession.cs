using System.Diagnostics;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Windows.Input;
using EmulaGames.Data;

namespace EmulaGames.Libretro;

/**
 * Una partida en marcha: el núcleo corre en un hilo propio (con mucha pila), al ritmo del sonido; cada fotograma se
 * deja listo para que la interfaz lo enseñe, y los mandos (teclado y mandos de Xbox) se leen en cada fotograma.
 * Como en EmulaGames Android: la partida se guarda sola al salir (autoguardado) y la «pila» del cartucho se vuelca
 * cada 15 segundos y al salir.
 */
public sealed unsafe class EmulatorSession : IRetroFrontend, IDisposable
{
    private const double TargetAudioMs = 70;
    private const int SramFlushMs = 15_000;

    public Game Game { get; }
    public ConsoleDef Console => Game.Console;
    private readonly string _romPath;
    private readonly AppSettings _settings;
    private readonly GameLibrary _library;
    private readonly GameSaves _saves;

    private Thread? _thread;
    private volatile bool _stop;
    private volatile bool _paused;
    private volatile bool _resetRequested;
    private volatile bool _fast;
    private LibretroCore? _core;
    private WaveAudio? _audio;
    private byte[]? _lastSram;
    private bool _suppressOutput;
    private int _audioFrameIndex;

    public bool Muted { get; set; }
    public bool Paused { get => _paused; set => _paused = value; }
    public bool Fast { get => _fast; set => _fast = value; }
    public bool Interacted { get; private set; }

    /** La partida arrancó (ya hay imagen). */
    public event Action? Started;
    /** No se pudo abrir el juego: el texto es para el usuario. */
    public event Action<string>? Failed;
    /** Un aviso del núcleo («Disco cambiado»...). */
    public event Action<string>? Message;
    /** El hilo del emulador terminó (después de guardar). */
    public event Action? Ended;

    public EmulatorSession(Game game, string romPath, AppSettings settings, GameLibrary library)
    {
        Game = game;
        _romPath = romPath;
        _settings = settings;
        _library = library;
        _saves = new GameSaves(game.Id);
        Muted = settings.Silencio;
        _map = InputMap.For(game.Console, settings);
    }

    // ---------------------------------------------------------------- imagen

    private readonly object _frameLock = new();
    private int[] _back = new int[640 * 480];
    private int _backW, _backH;
    private bool _backReady;
    private int[] _front = new int[640 * 480];
    private int _frontW, _frontH;
    private long _frameCount;
    private static int[]? _rgb565, _rgb1555;

    /** Cuántos fotogramas se han publicado (la interfaz copia la imagen cuando cambia). */
    public long FrameCount => Interlocked.Read(ref _frameCount);

    /** Ancho/alto con que se debe ver la imagen. */
    public double AspectRatio { get; private set; } = 4.0 / 3.0;

    /** Copia el último fotograma con [copy](píxeles BGRA, ancho, alto). */
    public void ReadFrame(Action<int[], int, int> copy)
    {
        lock (_frameLock)
        {
            if (_frontW > 0) copy(_front, _frontW, _frontH);
        }
    }

    void IRetroFrontend.OnVideo(IntPtr data, uint width, uint height, nuint pitch)
    {
        if (data == IntPtr.Zero || width == 0 || height == 0 || _suppressOutput) return; // repetir el anterior
        var w = (int)width;
        var h = (int)height;
        if (_back.Length < w * h) _back = new int[w * h];
        if (data == Retro.HwFrameBufferValid)
        {
            if (_core?.Gl == null) return;
            if (w > _core.Gl.Width || h > _core.Gl.Height) return;
            _core.Gl.ReadPixels(w, h, _back, _core.HwBottomLeft);
        }
        else
        {
            var src = (byte*)data;
            var p = (int)pitch;
            fixed (int* dst = _back)
            {
                switch (_core?.PixelFormat ?? Retro.Pixel0Rgb1555)
                {
                    case Retro.PixelXrgb8888:
                        for (var y = 0; y < h; y++)
                            Buffer.MemoryCopy(src + y * p, dst + y * w, w * 4L, w * 4L);
                        break;
                    case Retro.PixelRgb565:
                    {
                        var table = _rgb565 ??= BuildTable(true);
                        for (var y = 0; y < h; y++)
                        {
                            var row = (ushort*)(src + y * p);
                            var o = dst + y * w;
                            for (var x = 0; x < w; x++) o[x] = table[row[x]];
                        }
                        break;
                    }
                    default:
                    {
                        var table = _rgb1555 ??= BuildTable(false);
                        for (var y = 0; y < h; y++)
                        {
                            var row = (ushort*)(src + y * p);
                            var o = dst + y * w;
                            for (var x = 0; x < w; x++) o[x] = table[row[x] & 0x7FFF];
                        }
                        break;
                    }
                }
            }
        }
        _backW = w;
        _backH = h;
        _backReady = true;
    }

    private static int[] BuildTable(bool rgb565)
    {
        var table = new int[rgb565 ? 65536 : 32768];
        for (var v = 0; v < table.Length; v++)
        {
            int r, g, b;
            if (rgb565)
            {
                r = (v >> 11) & 31; g = (v >> 5) & 63; b = v & 31;
                r = (r << 3) | (r >> 2); g = (g << 2) | (g >> 4); b = (b << 3) | (b >> 2);
            }
            else
            {
                r = (v >> 10) & 31; g = (v >> 5) & 31; b = v & 31;
                r = (r << 3) | (r >> 2); g = (g << 3) | (g >> 2); b = (b << 3) | (b >> 2);
            }
            table[v] = unchecked((int)0xFF000000) | (r << 16) | (g << 8) | b;
        }
        return table;
    }

    private void PublishFrame()
    {
        if (!_backReady) return;
        _backReady = false;
        lock (_frameLock)
        {
            (_front, _back) = (_back, _front);
            _frontW = _backW;
            _frontH = _backH;
        }
        if (_back.Length < _front.Length) _back = new int[_front.Length];
        Interlocked.Increment(ref _frameCount);
    }

    // ---------------------------------------------------------------- sonido

    private short[] _audioBuffer = new short[8192];
    private int _audioCount;

    void IRetroFrontend.OnAudio(short* data, int frames)
    {
        if (_suppressOutput || frames <= 0) return;
        if (_fast && _audioFrameIndex > 0) return; // en avance rápido suena solo uno de cada dos fotogramas
        var needed = (_audioCount + frames) * 2;
        if (needed > _audioBuffer.Length) Array.Resize(ref _audioBuffer, Math.Max(needed, _audioBuffer.Length * 2));
        new ReadOnlySpan<short>(data, frames * 2).CopyTo(_audioBuffer.AsSpan(_audioCount * 2));
        _audioCount += frames;
    }

    private void FlushAudio()
    {
        if (_audio != null && _audioCount > 0) _audio.Write(_audioBuffer.AsSpan(0, _audioCount * 2), Muted);
        _audioCount = 0;
    }

    // ---------------------------------------------------------------- mandos

    private InputMap _map;
    private readonly bool[] _keys = new bool[256];
    private readonly uint[] _buttons = new uint[2];
    private readonly short[,] _analog = new short[2, 4]; // por jugador: izquierda X, Y, derecha X, Y
    private readonly (bool Up, bool Down, bool Left, bool Right)[] _stickDpad = new (bool, bool, bool, bool)[Pads.Count];

    /** La tecla [key] se ha pulsado o soltado (lo manda la ventana). */
    public void SetKey(Key key, bool down)
    {
        var i = (int)key;
        if (i is > 0 and < 256) _keys[i] = down;
    }

    public void ClearKeys() => Array.Clear(_keys);

    /** Vuelve a leer las teclas y botones elegidos (tras cambiarlos en «Controles»). */
    public void ReloadInputMap() => _map = InputMap.For(Console, _settings);

    /** Los mandos conectados ahora mismo: los de Xbox (0–3) y luego los USB genéricos (4–7). */
    public static List<(int Index, XInputPads.PadState State)> ConnectedPads()
    {
        var list = new List<(int, XInputPads.PadState)>();
        for (var i = 0; i < Pads.Count; i++)
        {
            var s = Pads.Read(i);
            if (s.Connected) list.Add((i, s));
        }
        return list;
    }

    void IRetroFrontend.OnInputPoll()
    {
        _buttons[0] = _buttons[1] = 0;
        Array.Clear(_analog);

        // Teclado: siempre del jugador 1.
        uint kb = 0;
        foreach (var (button, key) in _map.Keys)
            if (_keys[(int)key]) kb |= 1u << (int)button;
        _buttons[0] |= kb;
        if (Console.Analog)
        {
            // Como la palanca de la pantalla del móvil: las flechas también mueven la palanca izquierda.
            var x = ((kb >> (int)PadButton.Right) & 1) - (int)((kb >> (int)PadButton.Left) & 1);
            var y = ((kb >> (int)PadButton.Down) & 1) - (int)((kb >> (int)PadButton.Up) & 1);
            _analog[0, 0] = (short)(x * 32767);
            _analog[0, 1] = (short)(y * 32767);
        }

        // Mandos: el primero es del jugador 1 y el segundo del 2 (en las consolas de dos jugadores).
        var pads = ConnectedPads();
        var twoPlayers = Console.MaxPlayers >= 2 && _settings.DosJugadores;
        if (twoPlayers && _padCount >= 0 && pads.Count != _padCount)
            Message?.Invoke(PadsMessage(pads.Count, _settings.JugadoresCambiados)); // se ha enchufado o quitado un mando
        _padCount = pads.Count;
        for (var k = 0; k < pads.Count; k++)
        {
            var (index, s) = pads[k];
            var player = PlayerOf(k, twoPlayers, _settings.JugadoresCambiados);
            uint b = 0;
            foreach (var (button, padKey) in _map.Pad)
                if (s.Has(padKey)) b |= 1u << (int)button;
            if (Console.Analog)
            {
                SetStick(player, 0, s.LX, s.LY);
                SetStick(player, 2, s.RX, s.RY);
            }
            else
            {
                // En las consolas sin palanca, la palanca izquierda hace de cruceta.
                var d = _stickDpad[index] = StickMath.ToDpad(s.LX, s.LY, _stickDpad[index]);
                if (d.Up) b |= 1u << (int)PadButton.Up;
                if (d.Down) b |= 1u << (int)PadButton.Down;
                if (d.Left) b |= 1u << (int)PadButton.Left;
                if (d.Right) b |= 1u << (int)PadButton.Right;
            }
            _buttons[player] |= b;
        }

        if (!Interacted && (_buttons[0] | _buttons[1]) != 0) Interacted = true;
        if (!Interacted && (_analog[0, 0] != 0 || _analog[0, 1] != 0 || _analog[1, 0] != 0 || _analog[1, 1] != 0)) Interacted = true;
        CheckExitCombo(pads);
    }

    private void SetStick(int player, int axis, float x, float y)
    {
        var rx = StickMath.ToRetro(x);
        var ry = StickMath.ToRetro(y);
        // Manda la palanca más movida (si hay teclado y mando a la vez).
        if (Math.Abs((int)rx) + Math.Abs((int)ry) >= Math.Abs((int)_analog[player, axis]) + Math.Abs((int)_analog[player, axis + 1]))
        {
            _analog[player, axis] = rx;
            _analog[player, axis + 1] = ry;
        }
    }

    short IRetroFrontend.OnInputState(uint port, uint device, uint index, uint id)
    {
        if (port > 1) return 0;
        switch (device & Retro.DeviceTypeMask)
        {
            case Retro.DeviceJoypad:
                if (id == Retro.JoyMask) return (short)(_buttons[port] & 0xFFFF);
                return id < 16 ? (short)((_buttons[port] >> (int)id) & 1) : (short)0;
            case Retro.DeviceAnalog:
                if (index == Retro.AnalogLeft && id < 2) return _analog[port, (int)id];
                if (index == Retro.AnalogRight && id < 2) return _analog[port, 2 + (int)id];
                if (index == 2 && id < 16) return (short)(((_buttons[port] >> (int)id) & 1) != 0 ? 0x7FFF : 0); // botones analógicos
                return 0;
            default:
                return 0;
        }
    }

    private int _padCount = -1;

    /**
     * El jugador (0 = J1, 1 = J2) que maneja el mando [k] de los conectados, en orden: primero los de Xbox y luego los USB
     * genéricos, cada uno en su hueco. Con dos jugadores, el primero es J1 y el segundo J2 (al revés si se han cambiado);
     * los demás, y todos con un jugador, manejan a J1.
     */
    public static int PlayerOf(int k, bool twoPlayers, bool swapped) => twoPlayers && k < 2 ? k ^ (swapped ? 1 : 0) : 0;

    /** El aviso al enchufar o quitar un mando en una partida de dos jugadores. */
    public static string PadsMessage(int count, bool swapped) => count switch
    {
        0 => "Sin mandos: juega con el teclado",
        1 => $"1 mando: maneja al jugador {PlayerOf(0, true, swapped) + 1}",
        _ => $"{count} mandos: el primero es el jugador {PlayerOf(0, true, swapped) + 1} y el segundo el jugador {PlayerOf(1, true, swapped) + 1}",
    };

    /** Back + Start a la vez en un mando: abre «¿Salir de la partida?» (los mandos no tienen tecla Esc). */
    public event Action? ExitComboPressed;
    private bool _comboHeld;

    private void CheckExitCombo(List<(int Index, XInputPads.PadState State)> pads)
    {
        var held = pads.Any(p => p.State.Has(PadKey.Back) && p.State.Has(PadKey.Start));
        if (held && !_comboHeld) ExitComboPressed?.Invoke();
        _comboHeld = held;
    }

    void IRetroFrontend.OnMessage(string text)
    {
        AppLog.Write("[aviso del núcleo] " + text);
        Message?.Invoke(text);
    }

    // ---------------------------------------------------------------- ciclo de vida

    public void Start()
    {
        _thread = new Thread(Loop, 64 * 1024 * 1024) { IsBackground = true, Name = "EmulaGames - emulador" };
        _thread.Start();
    }

    /** Pide parar: el hilo guarda la partida, cierra el núcleo y avisa con [Ended]. */
    public void Stop() => _stop = true;

    public bool WaitForExit(int ms) => _thread?.Join(ms) ?? true;

    public void RequestReset() => _resetRequested = true;

    /** Cambia la paleta de la Game Boy mientras se juega. */
    public void SetOption(string key, string value)
    {
        lock (_pendingOptions) _pendingOptions[key] = value;
    }

    private readonly Dictionary<string, string> _pendingOptions = new();

    [DllImport("winmm.dll")] private static extern uint timeBeginPeriod(uint ms);
    [DllImport("winmm.dll")] private static extern uint timeEndPeriod(uint ms);

    private Dictionary<string, string> BuildOverrides()
    {
        var o = Console.CoreOptions.ToDictionary(p => p.Key, p => p.Value);
        if (Console.Id == Consoles.GB.Id) o["mgba_gb_colors"] = _settings.Palette(Console);
        if (Console.Id == Consoles.PSP.Id)
        {
            o["ppsspp_backend"] = "opengl";
            o["ppsspp_internal_resolution"] = "960x544"; // el doble que la PSP: en el PC se ve mucho mejor
            if (_library.HasFailed(Game.Id))
            {
                // Un juego que ya tumbó la app: «modo seguro», con la CPU interpretada (sin JIT) y sin memoria rápida.
                o["ppsspp_cpu_core"] = "Interpreter";
                o["ppsspp_fast_memory"] = "disabled";
            }
        }
        return o;
    }

    private void Loop()
    {
        timeBeginPeriod(1);
        var started = false;
        try
        {
            var corePath = Path.Combine(AppPaths.Cores, Console.Core);
            if (!EmbeddedFiles.Extract("nucleos/" + Console.Core, corePath))
                throw new CannotPlayException("Falta el emulador de " + Console.Name + " dentro de la app");
            Directory.CreateDirectory(AppPaths.System);
            Directory.CreateDirectory(AppPaths.CoreSaves);
            if (Console.IsMameCore) Directory.CreateDirectory(Path.Combine(AppPaths.System, "mame2003-plus"));
            if (Console.Id == Consoles.PSP.Id && !EnsurePspAssets())
                throw new CannotPlayException("No se pudieron preparar los archivos de sistema de la PSP");

            AppLog.Write($"Abriendo «{Game.Title}» ({Console.Name}): {_romPath}");
            _library.MarkPlaying(Game.Id);
            _core = new LibretroCore(corePath, this, BuildOverrides(), allowHw: Console.Id == Consoles.PSP.Id);
            var error = _core.Load(_romPath);
            if (error != null)
            {
                _library.ClearPlaying();
                var why = error.Length > 0 ? error : _library.ExplainLoadFailure(Game, _romPath) ??
                          $"El emulador de {Console.Name} no pudo abrir «{Game.Title}». Puede que el archivo esté estropeado o no sea de esta consola.";
                Failed?.Invoke(why);
                return;
            }
            UpdateAspect();
            SelectControllers();
            RestoreSram();
            _library.MarkPlayed(Game);

            if (Console.Resumable && _saves.CanResume())
            {
                // Continúa donde se dejó: un fotograma sin enseñar nada y se devuelve el emulador al autoguardado.
                _suppressOutput = true;
                _core.Run();
                _suppressOutput = false;
                var state = _saves.LoadAuto();
                if (state != null && !_core.Unserialize(state)) AppLog.Write("No se pudo continuar el autoguardado");
            }

            _audio = WaveAudio.Open((int)Math.Round(_core.Av.Timing.SampleRate));
            if (_audio == null) AppLog.Write("Sin sonido: no se pudo abrir la salida de audio a " + _core.Av.Timing.SampleRate + " Hz");

            RunLoop(ref started);
        }
        catch (CannotPlayException e)
        {
            _library.ClearPlaying();
            Failed?.Invoke(e.UserMessage);
        }
        catch (Exception e)
        {
            AppLog.Write("Fallo del emulador: " + e);
            _library.ClearPlaying();
            if (!started) Failed?.Invoke("No se pudo abrir el juego: " + e.Message);
        }
        finally
        {
            try
            {
                if (started)
                {
                    FlushSram();
                    AutoSave();
                }
            }
            catch (Exception e)
            {
                AppLog.Write("No se pudo guardar al salir: " + e.Message);
            }
            _audio?.Dispose();
            _audio = null;
            _core?.Dispose();
            _core = null;
            if (started) _library.ClearPlaying();
            if (started) AppLog.Write($"Fin de «{Game.Title}»: {FrameCount} fotogramas{(Interacted ? "" : ", sin pulsar nada")}");
            timeEndPeriod(1);
            Ended?.Invoke();
        }
    }

    private void RunLoop(ref bool started)
    {
        var core = _core!;
        var clock = Stopwatch.StartNew();
        var next = 0.0;
        var lastFlush = clock.ElapsedMilliseconds;
        var wasPaused = false;
        while (!_stop && !core.ShutdownRequested)
        {
            if (_paused)
            {
                if (!wasPaused) _audio?.Flush();
                wasPaused = true;
                Thread.Sleep(15);
                next = clock.Elapsed.TotalSeconds;
                continue;
            }
            wasPaused = false;
            ApplyPendingOptions(core);
            if (_resetRequested)
            {
                _resetRequested = false;
                core.Reset();
                Interacted = true; // al volver, empieza desde el principio (se autoguarda el juego recién reiniciado)
            }

            core.FastForwarding = _fast;
            var runs = _fast ? 2 : 1;
            for (_audioFrameIndex = 0; _audioFrameIndex < runs; _audioFrameIndex++) core.Run();
            _audioFrameIndex = 0;
            if (core.AvChanged) UpdateAspect();
            PublishFrame();
            FlushAudio();
            if (!started && FrameCount > 0)
            {
                started = true;
                Started?.Invoke();
            }

            if (clock.ElapsedMilliseconds - lastFlush > SramFlushMs)
            {
                lastFlush = clock.ElapsedMilliseconds;
                FlushSram();
            }

            // Ritmo: lo marca el sonido (se espera mientras quede bastante por sonar); sin sonido, el reloj.
            if (_audio != null)
            {
                while (!_stop && !_paused && _audio.QueuedMs > TargetAudioMs) Thread.Sleep(1);
            }
            else
            {
                var fps = core.Av.Timing.Fps > 1 ? core.Av.Timing.Fps : 60;
                next += 1.0 / fps;
                var now = clock.Elapsed.TotalSeconds;
                if (next < now - 0.1) next = now;
                while (clock.Elapsed.TotalSeconds < next)
                {
                    var left = (next - clock.Elapsed.TotalSeconds) * 1000;
                    if (left > 2) Thread.Sleep(1);
                    else Thread.SpinWait(200);
                }
            }
        }
    }

    private void ApplyPendingOptions(LibretroCore core)
    {
        lock (_pendingOptions)
        {
            foreach (var (k, v) in _pendingOptions) core.SetOption(k, v);
            _pendingOptions.Clear();
        }
    }

    private void UpdateAspect()
    {
        var core = _core!;
        core.AvChanged = false;
        var g = core.Av.Geometry;
        AspectRatio = g.AspectRatio > 0.1f ? g.AspectRatio : g.BaseHeight > 0 ? g.BaseWidth / (double)g.BaseHeight : Console.ScreenAspect;
    }

    /**
     * Los núcleos de PlayStation arrancan con el mando «normal» (solo botones): para que la palanca valga hay que pedirles
     * uno con palancas (DualShock o analógico) de los que ofrecen. Los demás, el mando de siempre.
     */
    private void SelectControllers()
    {
        var core = _core!;
        for (var port = 0; port < Math.Max(1, Console.MaxPlayers); port++)
        {
            var device = Retro.DeviceJoypad;
            if (Console.Pad == PadStyle.MegaDrive)
            {
                // El mando de 6 botones (Street Fighter II y compañía los necesitan; los demás juegos funcionan igual).
                var six = core.ControllerTypes[port].FirstOrDefault(t => t.Description.Contains('6') && t.Description.Contains("button", StringComparison.OrdinalIgnoreCase));
                if (six.Description != null) device = six.Id;
            }
            if (Console.Analog)
            {
                var types = core.ControllerTypes[port];
                var pick = types.FirstOrDefault(t => t.Description.Contains("dualshock", StringComparison.OrdinalIgnoreCase));
                if (pick.Description == null) pick = types.FirstOrDefault(t => t.Description.Contains("analog", StringComparison.OrdinalIgnoreCase));
                if (pick.Description != null) device = pick.Id;
            }
            core.SetControllerPortDevice((uint)port, device);
        }
    }

    private void RestoreSram()
    {
        var data = _saves.ReadSram();
        var ram = _core!.SaveRam;
        if (data != null && ram.Length > 0) data.AsSpan(0, Math.Min(data.Length, ram.Length)).CopyTo(ram);
        _lastSram = ram.Length > 0 ? ram.ToArray() : null;
    }

    private void FlushSram()
    {
        if (_core == null) return;
        var ram = _core.SaveRam;
        if (ram.Length == 0) return;
        if (_lastSram != null && ram.SequenceEqual(_lastSram)) return;
        var copy = ram.ToArray();
        _saves.WriteSram(copy);
        _lastSram = copy;
    }

    /** El momento exacto, para continuar al volver. Solo si se llegó a jugar (para no pisar un buen autoguardado). */
    private void AutoSave()
    {
        if (_core == null || !Console.Resumable || !Interacted) return;
        var state = _core.Serialize();
        if (state != null) _saves.SaveAuto(state);
    }

    /** Los archivos de sistema de PPSSPP (fuentes, atlas de la interfaz...), sacados del .exe la primera vez. */
    private static bool EnsurePspAssets()
    {
        var target = Path.Combine(AppPaths.System, "PPSSPP");
        var marker = Path.Combine(target, ".emulagames");
        var version = EmbeddedFiles.Length("sistema/PPSSPP.zip").ToString();
        if (File.Exists(marker) && File.ReadAllText(marker).Trim() == version && File.Exists(Path.Combine(target, "ppge_atlas.zim"))) return true;
        using var stream = EmbeddedFiles.Open("sistema/PPSSPP.zip");
        if (stream == null) return false;
        var root = Path.GetFullPath(AppPaths.System) + Path.DirectorySeparatorChar;
        using (var zip = new ZipArchive(stream))
        {
            foreach (var entry in zip.Entries)
            {
                var dest = Path.GetFullPath(Path.Combine(AppPaths.System, entry.FullName));
                if (!dest.StartsWith(root, StringComparison.OrdinalIgnoreCase)) continue; // ruta con «..»: fuera
                if (entry.FullName.EndsWith('/')) Directory.CreateDirectory(dest);
                else
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                    entry.ExtractToFile(dest, true);
                }
            }
        }
        File.WriteAllText(marker, version);
        return File.Exists(Path.Combine(target, "ppge_atlas.zim"));
    }

    public void Dispose()
    {
        Stop();
        WaitForExit(5000);
    }
}
