using System.Runtime.InteropServices;
using System.Windows.Input;
using EmulaGames.Data;

namespace EmulaGames.Libretro;

/** Los botones del mando de libretro («RetroPad»): todas las consolas se manejan con ellos. */
public enum PadButton
{
    Up = Retro.JoyUp, Down = Retro.JoyDown, Left = Retro.JoyLeft, Right = Retro.JoyRight,
    A = Retro.JoyA, B = Retro.JoyB, X = Retro.JoyX, Y = Retro.JoyY,
    L = Retro.JoyL, R = Retro.JoyR, L2 = Retro.JoyL2, R2 = Retro.JoyR2, L3 = Retro.JoyL3, R3 = Retro.JoyR3,
    Start = Retro.JoyStart, Select = Retro.JoySelect,
}

/** Botones de un mando de Xbox (XInput); los demás mandos «de Xbox» de Windows usan los mismos. */
public enum PadKey
{
    DpadUp, DpadDown, DpadLeft, DpadRight, Start, Back, LeftThumb, RightThumb, LeftShoulder, RightShoulder,
    A, B, X, Y, LeftTrigger, RightTrigger,
}

/** Lo que hace cada tecla y cada botón del mando en una consola, con los nombres que lleva en esa consola. */
public sealed class InputMap
{
    public sealed record Entry(PadButton Button, string Label);

    /** Los botones que tiene cada consola, con su nombre (✕ ○ △ □ en las de Sony, 1–6 en MAME...). */
    public static IReadOnlyList<Entry> ButtonsOf(ConsoleDef c)
    {
        var dpad = new List<Entry> { new(PadButton.Up, "Arriba"), new(PadButton.Down, "Abajo"), new(PadButton.Left, "Izquierda"), new(PadButton.Right, "Derecha") };
        return c.Pad switch
        {
            PadStyle.GameBoy => [.. dpad, new(PadButton.A, "A"), new(PadButton.B, "B"), new(PadButton.Start, "Start"), new(PadButton.Select, "Select")],
            PadStyle.GameBoyAdvance => [.. dpad, new(PadButton.A, "A"), new(PadButton.B, "B"), new(PadButton.L, "L"), new(PadButton.R, "R"), new(PadButton.Start, "Start"), new(PadButton.Select, "Select")],
            PadStyle.PlayStation =>
            [
                .. dpad, new(PadButton.B, "✕"), new(PadButton.A, "○"), new(PadButton.X, "△"), new(PadButton.Y, "□"),
                new(PadButton.L, "L1"), new(PadButton.R, "R1"), new(PadButton.L2, "L2"), new(PadButton.R2, "R2"),
                new(PadButton.L3, "L3"), new(PadButton.R3, "R3"), new(PadButton.Start, "Start"), new(PadButton.Select, "Select"),
            ],
            PadStyle.Psp =>
            [
                .. dpad, new(PadButton.B, "✕"), new(PadButton.A, "○"), new(PadButton.X, "△"), new(PadButton.Y, "□"),
                new(PadButton.L, "L"), new(PadButton.R, "R"), new(PadButton.Start, "Start"), new(PadButton.Select, "Select"),
            ],
            // Mega Drive (Genesis Plus GX): A = Y, B = B, C = A del RetroPad; X Y Z = L X R; Mode = Select. Con el mando de
            // Xbox, por posición: X A B son A B C (izquierda, abajo, derecha), como en el mando de la Mega Drive.
            PadStyle.MegaDrive =>
            [
                .. dpad, new(PadButton.Y, "A"), new(PadButton.B, "B"), new(PadButton.A, "C"),
                new(PadButton.L, "X"), new(PadButton.X, "Y"), new(PadButton.R, "Z"),
                new(PadButton.Start, "Start"), new(PadButton.Select, "Mode"),
            ],
            // NEO-GEO: A B C D son los botones 1–4 de MAME (en el mando, por posición: abajo A, derecha B, izquierda C, arriba D).
            PadStyle.NeoGeo =>
            [
                .. dpad, new(PadButton.B, "A"), new(PadButton.A, "B"), new(PadButton.Y, "C"), new(PadButton.X, "D"),
                new(PadButton.Select, "Moneda"), new(PadButton.Start, "Start"),
            ],
            _ =>
            [
                .. dpad, new(PadButton.B, "1"), new(PadButton.A, "2"), new(PadButton.Y, "3"), new(PadButton.X, "4"),
                new(PadButton.L, "5"), new(PadButton.R, "6"), new(PadButton.Select, "Moneda"), new(PadButton.Start, "Start"),
            ],
        };
    }

    /** Teclas de serie (las mismas que RetroArch, para quien ya las conozca). */
    public static readonly IReadOnlyDictionary<PadButton, Key> DefaultKeys = new Dictionary<PadButton, Key>
    {
        [PadButton.Up] = Key.Up, [PadButton.Down] = Key.Down, [PadButton.Left] = Key.Left, [PadButton.Right] = Key.Right,
        [PadButton.A] = Key.X, [PadButton.B] = Key.Z, [PadButton.X] = Key.S, [PadButton.Y] = Key.A,
        [PadButton.L] = Key.Q, [PadButton.R] = Key.W, [PadButton.L2] = Key.E, [PadButton.R2] = Key.R,
        [PadButton.L3] = Key.D, [PadButton.R3] = Key.C,
        [PadButton.Start] = Key.Enter, [PadButton.Select] = Key.RightShift,
    };

    /** Botones del mando por POSICIÓN, como el RetroPad: el de abajo es B (la ✕), el de la derecha A, el de la izquierda Y, el de arriba X. */
    public static readonly IReadOnlyDictionary<PadButton, PadKey> DefaultPad = new Dictionary<PadButton, PadKey>
    {
        [PadButton.Up] = PadKey.DpadUp, [PadButton.Down] = PadKey.DpadDown, [PadButton.Left] = PadKey.DpadLeft, [PadButton.Right] = PadKey.DpadRight,
        [PadButton.B] = PadKey.A, [PadButton.A] = PadKey.B, [PadButton.Y] = PadKey.X, [PadButton.X] = PadKey.Y,
        [PadButton.L] = PadKey.LeftShoulder, [PadButton.R] = PadKey.RightShoulder,
        [PadButton.L2] = PadKey.LeftTrigger, [PadButton.R2] = PadKey.RightTrigger,
        [PadButton.L3] = PadKey.LeftThumb, [PadButton.R3] = PadKey.RightThumb,
        [PadButton.Start] = PadKey.Start, [PadButton.Select] = PadKey.Back,
    };

    public Dictionary<PadButton, Key> Keys { get; } = new();
    public Dictionary<PadButton, PadKey> Pad { get; } = new();

    /** Lo de serie con los cambios que haya hecho el jugador para la consola [c]. */
    public static InputMap For(ConsoleDef c, AppSettings settings)
    {
        var map = new InputMap();
        foreach (var e in ButtonsOf(c))
        {
            map.Keys[e.Button] = DefaultKeys[e.Button];
            map.Pad[e.Button] = DefaultPad[e.Button];
        }
        if (settings.Teclas.TryGetValue(c.Id, out var keys))
            foreach (var (b, k) in keys)
                if (Enum.TryParse<PadButton>(b, out var button) && map.Keys.ContainsKey(button) && Enum.TryParse<Key>(k, out var key))
                    map.Keys[button] = key;
        if (settings.BotonesMando.TryGetValue(c.Id, out var pad))
            foreach (var (b, k) in pad)
                if (Enum.TryParse<PadButton>(b, out var button) && map.Pad.ContainsKey(button) && Enum.TryParse<PadKey>(k, out var key))
                    map.Pad[button] = key;
        return map;
    }

    /** Pone [key] en [button]; si otro botón la tenía, se intercambian (así ninguno se queda sin tecla). */
    public void AssignKey(PadButton button, Key key)
    {
        var other = Keys.FirstOrDefault(kv => kv.Value == key && kv.Key != button);
        if (Keys.ContainsKey(other.Key) && other.Value == key) Keys[other.Key] = Keys[button];
        Keys[button] = key;
    }

    public void AssignPad(PadButton button, PadKey key)
    {
        var other = Pad.FirstOrDefault(kv => kv.Value == key && kv.Key != button);
        if (Pad.ContainsKey(other.Key) && other.Value == key) Pad[other.Key] = Pad[button];
        Pad[button] = key;
    }

    /** Lo que se guarda en ajustes.json: solo lo que es distinto de lo de serie. */
    public void SaveTo(ConsoleDef c, AppSettings settings)
    {
        settings.Teclas[c.Id] = Keys.Where(kv => DefaultKeys[kv.Key] != kv.Value).ToDictionary(kv => kv.Key.ToString(), kv => kv.Value.ToString());
        settings.BotonesMando[c.Id] = Pad.Where(kv => DefaultPad[kv.Key] != kv.Value).ToDictionary(kv => kv.Key.ToString(), kv => kv.Value.ToString());
    }

    public static string KeyLabel(Key k) => k switch
    {
        Key.Up => "↑", Key.Down => "↓", Key.Left => "←", Key.Right => "→",
        Key.Enter => "Intro", Key.RightShift => "Mayús dcha.", Key.LeftShift => "Mayús izda.", Key.Space => "Espacio",
        Key.Back => "Retroceso", Key.Tab => "Tab", Key.LeftCtrl => "Ctrl izda.", Key.RightCtrl => "Ctrl dcha.",
        Key.LeftAlt => "Alt", Key.RightAlt => "Alt Gr",
        >= Key.D0 and <= Key.D9 => ((int)(k - Key.D0)).ToString(),
        >= Key.NumPad0 and <= Key.NumPad9 => "Num " + (int)(k - Key.NumPad0),
        _ => k.ToString(),
    };

    public static string PadLabel(PadKey k) => k switch
    {
        PadKey.DpadUp => "Cruceta ↑", PadKey.DpadDown => "Cruceta ↓", PadKey.DpadLeft => "Cruceta ←", PadKey.DpadRight => "Cruceta →",
        PadKey.Start => "Start / Menú", PadKey.Back => "Back / Vista", PadKey.LeftThumb => "Palanca izda. (pulsar)", PadKey.RightThumb => "Palanca dcha. (pulsar)",
        PadKey.LeftShoulder => "LB", PadKey.RightShoulder => "RB", PadKey.LeftTrigger => "LT", PadKey.RightTrigger => "RT",
        _ => k.ToString(),
    };
}

/** Lectura de los mandos de Xbox (y compatibles) con XInput: hasta 4 a la vez. */
public static class XInputPads
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Gamepad
    {
        public ushort Buttons;
        public byte LeftTrigger, RightTrigger;
        public short ThumbLX, ThumbLY, ThumbRX, ThumbRY;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct State
    {
        public uint PacketNumber;
        public Gamepad Pad;
    }

    [DllImport("xinput1_4.dll", EntryPoint = "XInputGetState")]
    private static extern int GetState14(int index, out State state);

    [DllImport("xinput9_1_0.dll", EntryPoint = "XInputGetState")]
    private static extern int GetState910(int index, out State state);

    private static bool _use910;
    private static readonly long[] NextProbe = new long[4];

    /** Lo que tiene pulsado un mando ahora mismo. */
    public readonly record struct PadState(bool Connected, uint Buttons, float LX, float LY, float RX, float RY)
    {
        public bool Has(PadKey k) => (Buttons & (1u << (int)k)) != 0;
    }

    /**
     * Lee el mando [index] (0–3). Un mando que no está se vuelve a buscar cada 2 segundos (preguntar por uno que no está
     * es lento).
     */
    public static PadState Read(int index)
    {
        var now = Environment.TickCount64;
        if (NextProbe[index] > now) return default;
        State s;
        int result;
        try
        {
            result = _use910 ? GetState910(index, out s) : GetState14(index, out s);
        }
        catch (DllNotFoundException)
        {
            if (_use910) return default;
            _use910 = true;
            return Read(index);
        }
        if (result != 0)
        {
            NextProbe[index] = now + 2000;
            return default;
        }
        var p = s.Pad;
        uint b = 0;
        void Set(PadKey k, bool on) { if (on) b |= 1u << (int)k; }
        Set(PadKey.DpadUp, (p.Buttons & 0x0001) != 0);
        Set(PadKey.DpadDown, (p.Buttons & 0x0002) != 0);
        Set(PadKey.DpadLeft, (p.Buttons & 0x0004) != 0);
        Set(PadKey.DpadRight, (p.Buttons & 0x0008) != 0);
        Set(PadKey.Start, (p.Buttons & 0x0010) != 0);
        Set(PadKey.Back, (p.Buttons & 0x0020) != 0);
        Set(PadKey.LeftThumb, (p.Buttons & 0x0040) != 0);
        Set(PadKey.RightThumb, (p.Buttons & 0x0080) != 0);
        Set(PadKey.LeftShoulder, (p.Buttons & 0x0100) != 0);
        Set(PadKey.RightShoulder, (p.Buttons & 0x0200) != 0);
        Set(PadKey.A, (p.Buttons & 0x1000) != 0);
        Set(PadKey.B, (p.Buttons & 0x2000) != 0);
        Set(PadKey.X, (p.Buttons & 0x4000) != 0);
        Set(PadKey.Y, (p.Buttons & 0x8000) != 0);
        Set(PadKey.LeftTrigger, p.LeftTrigger > 60);
        Set(PadKey.RightTrigger, p.RightTrigger > 60);
        // En XInput la Y de las palancas es positiva hacia arriba; en libretro, hacia abajo.
        return new PadState(true, b, Axis(p.ThumbLX), -Axis(p.ThumbLY), Axis(p.ThumbRX), -Axis(p.ThumbRY));
    }

    private static float Axis(short v) => Math.Clamp(v / 32767f, -1f, 1f);
}

/**
 * Todos los mandos: los 4 primeros huecos son los de Xbox (XInput) y los 4 siguientes, los mandos USB genéricos
 * (DirectInput/HID). El orden decide quién es el jugador 1 y el 2.
 */
public static class Pads
{
    public const int Count = 4 + GenericPads.Max;

    public static XInputPads.PadState Read(int index) => index < 4 ? XInputPads.Read(index) : GenericPads.Read(index - 4);
}

/**
 * Los mandos USB «genéricos» que XInput no ve (los DragonRise baratos de estilo PlayStation o Super Nintendo, y en
 * general los que Windows llama «dispositivo de juego compatible con HID»), leídos con la API de joystick de Windows
 * (winmm). Sus botones pasan a los del mando de Xbox por posición, como en un mando de PlayStation: ✕ (abajo) = A,
 * ○ = B, □ = X, △ = Y, L1/R1 = LB/RB, L2/R2 = LT/RT, Select = Back. Si alguno no cuadra, se cambia en «Controles».
 * Los mandos de Xbox también salen en winmm: esos se saltan, porque ya se leen con XInput.
 */
public static class GenericPads
{
    public const int Max = 4;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct JoyCaps
    {
        public ushort Mid, Pid;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name;
        public uint XMin, XMax, YMin, YMax, ZMin, ZMax, NumButtons, PeriodMin, PeriodMax, RMin, RMax, UMin, UMax, VMin, VMax;
        public uint Caps, MaxAxes, NumAxes, MaxButtons;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string RegKey;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string OemVxd;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct JoyInfoEx
    {
        public uint Size, Flags, X, Y, Z, R, U, V, Buttons, ButtonNumber, Pov, Reserved1, Reserved2;
    }

    [DllImport("winmm.dll", CharSet = CharSet.Unicode)] private static extern uint joyGetDevCapsW(uint id, ref JoyCaps caps, uint size);
    [DllImport("winmm.dll")] private static extern uint joyGetPosEx(uint id, ref JoyInfoEx info);
    [DllImport("winmm.dll")] private static extern uint joyGetNumDevs();
    [DllImport("winmm.dll")] private static extern uint joyConfigChanged(uint flags);

    private const uint ReturnAll = 0xFF;
    private const uint CapsHasZ = 0x01, CapsHasR = 0x02, CapsHasPov = 0x10;
    private const uint PovCentered = 0xFFFF;
    private const ushort MicrosoftVid = 0x045E;

    /** Un mando encontrado: su número en winmm y sus medidas (rango de los ejes, si tiene cruceta...). */
    private sealed record Device(uint Id, JoyCaps Caps, string Name);

    private static volatile Device?[] _slots = new Device?[Max];
    private static System.Threading.Timer? _scanner;
    private static readonly object ScanLock = new();

    /**
     * Hasta cuándo hay que pedirle a winmm que vuelva a mirar qué hay enchufado. Pedírselo congela la lectura de los mandos
     * unos 20 ms (medido: más que un fotograma), así que solo se hace al abrir la app y cuando Windows avisa de que se ha
     * enchufado o quitado algo, no cada 2 segundos.
     */
    private static long _refreshUntil = long.MaxValue;
    private static readonly long RefreshWindow = 6 * System.Diagnostics.Stopwatch.Frequency;

    /** Lee el mando genérico [slot] (0–3). Los mandos se buscan de fondo cada 2 segundos (enchufar y desenchufar). */
    public static XInputPads.PadState Read(int slot)
    {
        if (_scanner == null) StartScanner();
        var d = _slots[slot];
        if (d == null) return default;
        var info = new JoyInfoEx { Size = (uint)Marshal.SizeOf<JoyInfoEx>(), Flags = ReturnAll };
        if (joyGetPosEx(d.Id, ref info) != 0) return default;
        var c = d.Caps;
        return Convert(info.Buttons, (c.Caps & CapsHasPov) != 0 ? info.Pov : PovCentered,
            Norm(info.X, c.XMin, c.XMax), Norm(info.Y, c.YMin, c.YMax),
            (c.Caps & CapsHasZ) != 0 ? Norm(info.Z, c.ZMin, c.ZMax) : 0,
            (c.Caps & CapsHasR) != 0 ? Norm(info.R, c.RMin, c.RMax) : 0);
    }

    /** Los nombres de los mandos genéricos conectados (para el registro y la ayuda). */
    public static IReadOnlyList<string> Connected() => _slots.Where(d => d != null).Select(d => d!.Name).ToList();

    /**
     * Botones (bit 0 = botón 1), cruceta (en centésimas de grado, 0xFFFF = suelta) y ejes (−1…1, Y hacia abajo) de un
     * mando genérico, pasados al mando de Xbox.
     */
    public static XInputPads.PadState Convert(uint buttons, uint pov, float x, float y, float z, float r)
    {
        uint b = 0;
        void Set(PadKey k, bool on) { if (on) b |= 1u << (int)k; }
        bool Btn(int n) => (buttons & (1u << n)) != 0;
        Set(PadKey.Y, Btn(0));
        Set(PadKey.B, Btn(1));
        Set(PadKey.A, Btn(2));
        Set(PadKey.X, Btn(3));
        Set(PadKey.LeftShoulder, Btn(4));
        Set(PadKey.RightShoulder, Btn(5));
        Set(PadKey.LeftTrigger, Btn(6));
        Set(PadKey.RightTrigger, Btn(7));
        Set(PadKey.Back, Btn(8));
        Set(PadKey.Start, Btn(9));
        Set(PadKey.LeftThumb, Btn(10));
        Set(PadKey.RightThumb, Btn(11));
        if (pov <= 36000)
        {
            Set(PadKey.DpadUp, pov >= 31500 || pov <= 4500);
            Set(PadKey.DpadRight, pov is >= 4500 and <= 13500);
            Set(PadKey.DpadDown, pov is >= 13500 and <= 22500);
            Set(PadKey.DpadLeft, pov is >= 22500 and <= 31500);
        }
        return new XInputPads.PadState(true, b, x, y, z, r);
    }

    private static float Norm(uint v, uint min, uint max) =>
        max <= min ? 0 : Math.Clamp((v - (float)min) / (max - min) * 2f - 1f, -1f, 1f);

    private static void StartScanner()
    {
        lock (ScanLock)
        {
            if (_scanner != null) return;
            _refreshUntil = System.Diagnostics.Stopwatch.GetTimestamp() + RefreshWindow;
            Scan();
            _scanner = new System.Threading.Timer(_ => Scan(), null, 2000, 2000);
        }
    }

    /**
     * Windows avisa de que se ha enchufado o quitado un aparato (lo manda la ventana). Durante unos segundos se vuelve a
     * mirar con winmm, que tarda un poco en ver un mando recién enchufado.
     */
    public static void DevicesChanged()
    {
        Interlocked.Exchange(ref _refreshUntil, System.Diagnostics.Stopwatch.GetTimestamp() + RefreshWindow);
        _scanner?.Change(500, 2000);
    }

    /** Busca los mandos conectados (fuera de los hilos del juego y de la ventana: preguntar por uno que no está es lento). */
    private static void Scan()
    {
        try
        {
            lock (ScanLock)
            {
                var old = _slots;
                // Así winmm ve también los recién enchufados (solo si cabe alguno más y Windows ha avisado hace poco).
                if (old.Any(d => d == null) && System.Diagnostics.Stopwatch.GetTimestamp() < Interlocked.Read(ref _refreshUntil))
                    joyConfigChanged(0);
                var found = new List<Device>();
                var count = joyGetNumDevs();
                for (uint id = 0; id < count && found.Count < Max; id++)
                {
                    var caps = new JoyCaps();
                    if (joyGetDevCapsW(id, ref caps, (uint)Marshal.SizeOf<JoyCaps>()) != 0) continue;
                    var info = new JoyInfoEx { Size = (uint)Marshal.SizeOf<JoyInfoEx>(), Flags = ReturnAll };
                    if (joyGetPosEx(id, ref info) != 0) continue;
                    var name = OemName(caps.Mid, caps.Pid) ?? caps.Name;
                    if (IsXInput(caps.Mid, name)) continue;
                    found.Add(old.FirstOrDefault(d => d?.Id == id && d.Caps.Pid == caps.Pid) ?? new Device(id, caps, name));
                }
                var ids = AssignSlots(old.Select(d => d?.Id).ToArray(), found.Select(d => d.Id).ToList());
                var slots = ids.Select(id => id == null ? null : found.First(d => d.Id == id)).ToArray();
                for (var i = 0; i < Max; i++)
                {
                    if (slots[i] is { } d && !old.Contains(d))
                        AppLog.Write($"Mando USB genérico {i + 1} conectado: «{d.Name}» (VID {d.Caps.Mid:X4}, PID {d.Caps.Pid:X4}, {d.Caps.NumButtons} botones, winmm {d.Id})");
                    if (old[i] is { } gone && !slots.Contains(gone))
                        AppLog.Write($"Mando USB genérico {i + 1} desconectado: «{gone.Name}»");
                }
                _slots = slots;
            }
        }
        catch (Exception e)
        {
            AppLog.Write("No se pudieron buscar mandos USB genéricos: " + e.Message);
        }
    }

    /**
     * Reparte los mandos encontrados ([found], por su número en winmm) en los huecos. Dos mandos iguales (mismo modelo y
     * nombre) tienen números distintos, así que no se confunden. Cada mando se queda en el hueco que tenía mientras siga
     * conectado, para no cambiar de jugador a media partida; los nuevos ocupan el primer hueco libre.
     */
    public static uint?[] AssignSlots(IReadOnlyList<uint?> old, IReadOnlyList<uint> found)
    {
        var slots = new uint?[Max];
        foreach (var id in found)
        {
            for (var i = 0; i < Math.Min(Max, old.Count); i++)
                if (old[i] == id && slots[i] == null) { slots[i] = id; break; }
        }
        foreach (var id in found)
        {
            if (slots.Contains(id)) continue;
            var free = Array.IndexOf(slots, null);
            if (free >= 0) slots[free] = id;
        }
        return slots;
    }

    /** El nombre del mando que guarda Windows («Generic   USB  Joystick»...), por su VID y PID. */
    private static string? OemName(ushort vid, ushort pid)
    {
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(
                $@"System\CurrentControlSet\Control\MediaProperties\PrivateProperties\Joystick\OEM\VID_{vid:X4}&PID_{pid:X4}");
            var name = (key?.GetValue("OEMName") as string)?.Trim();
            return string.IsNullOrEmpty(name) ? null : System.Text.RegularExpressions.Regex.Replace(name, @"\s+", " ");
        }
        catch (Exception)
        {
            return null;
        }
    }

    /** Los mandos de Xbox (y los que se hacen pasar por uno) se llaman «Controller (…)» o llevan el VID de Microsoft. */
    public static bool IsXInput(ushort vid, string name) =>
        vid == MicrosoftVid || name.StartsWith("Controller (", StringComparison.OrdinalIgnoreCase) ||
        name.Contains("XBOX", StringComparison.OrdinalIgnoreCase) || name.Contains("XINPUT", StringComparison.OrdinalIgnoreCase);
}

/** La palanca convertida en cruceta (8 direcciones), con zona muerta e histéresis para que no tiemble. */
public static class StickMath
{
    public const float DeadZone = 0.12f;
    private const float On = 0.45f, Off = 0.30f;

    /** Bits de la cruceta (arriba, abajo, izquierda, derecha) según la palanca y lo que ya estaba pulsado. */
    public static (bool Up, bool Down, bool Left, bool Right) ToDpad(float x, float y, (bool Up, bool Down, bool Left, bool Right) previous)
    {
        bool Axis(float v, bool was) => was ? v > Off : v > On;
        return (Axis(-y, previous.Up), Axis(y, previous.Down), Axis(-x, previous.Left), Axis(x, previous.Right));
    }

    /** La palanca con zona muerta, en la escala de libretro (−32767…32767). */
    public static short ToRetro(float v)
    {
        var a = Math.Abs(v);
        if (a < DeadZone) return 0;
        var scaled = (a - DeadZone) / (1 - DeadZone) * Math.Sign(v);
        return (short)Math.Clamp(scaled * 32767f, -32767f, 32767f);
    }
}
