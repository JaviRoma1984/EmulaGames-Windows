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
