using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using EmulaGames.Data;

namespace EmulaGames.Libretro;

/** Lo que el núcleo le pide a la app mientras corre (imagen, sonido, mandos, avisos). */
internal unsafe interface IRetroFrontend
{
    void OnVideo(IntPtr data, uint width, uint height, nuint pitch);
    void OnAudio(short* data, int frames);
    void OnInputPoll();
    short OnInputState(uint port, uint device, uint index, uint id);
    void OnMessage(string text);
}

/** Una opción del núcleo («ppsspp_cpu_core», «mgba_gb_colors»...) con sus valores posibles. */
public sealed class CoreOption
{
    public required string Key { get; init; }
    public string Description { get; init; } = "";
    public List<string> Values { get; init; } = [];
    public string Default { get; init; } = "";
    public string Value { get; set; } = "";
}

/** El registro de la app (%LOCALAPPDATA%\EmulaGames\registro.txt): lo que dicen los núcleos y los fallos. */
public static class AppLog
{
    private static readonly object Lock = new();
    private static bool _started;

    public static void Write(string text)
    {
        lock (Lock)
        {
            try
            {
                Directory.CreateDirectory(AppPaths.Local);
                if (!_started)
                {
                    _started = true;
                    // Un registro por sesión de la app; el anterior se guarda como registro-anterior.txt.
                    if (File.Exists(AppPaths.LogFile)) File.Move(AppPaths.LogFile, Path.Combine(AppPaths.Local, "registro-anterior.txt"), true);
                }
                File.AppendAllText(AppPaths.LogFile, $"{DateTime.Now:dd-MM-yyyy HH:mm:ss.fff} {text}{Environment.NewLine}");
            }
            catch (Exception)
            {
                // sin registro no pasa nada
            }
        }
        System.Diagnostics.Debug.WriteLine(text);
    }
}

/**
 * Un núcleo libretro (una DLL de 64 bits) cargado en la app: sus funciones, lo que pide por «environment» (carpetas,
 * opciones, formato de imagen, OpenGL...) y las llamadas de vuelta. Solo hay uno cargado a la vez; todo se llama
 * desde el hilo del emulador.
 */
internal sealed unsafe class LibretroCore : IDisposable
{
    internal static LibretroCore? Current;

    private IntPtr _lib;
    private readonly IRetroFrontend _frontend;
    private readonly Dictionary<string, string> _overrides;
    private readonly Dictionary<string, IntPtr> _strings = new();
    private IntPtr _gameData;
    private bool _gameLoaded;
    private bool _initialized;

    public string CorePath { get; }
    public string LibraryName { get; private set; } = "";
    public string LibraryVersion { get; private set; } = "";
    public bool NeedFullpath { get; private set; }
    public RetroSystemAvInfo Av;
    public volatile bool AvChanged;
    public int PixelFormat { get; private set; } = Retro.Pixel0Rgb1555;
    public Dictionary<string, CoreOption> Options { get; } = new();
    private volatile bool _optionsChanged;
    public bool ShutdownRequested { get; private set; }
    public volatile bool FastForwarding;

    /** Los tipos de mando que ofrece el núcleo en cada puerto (PlayStation: normal, analógico, DualShock...). */
    public List<(string Description, uint Id)>[] ControllerTypes { get; } = [[], [], [], []];

    // ---- pintar con la tarjeta gráfica (OpenGL), solo si [_allowHw]
    private readonly bool _allowHw;
    private RetroHwRenderCallback _hw;
    public GlContext? Gl { get; private set; }
    public bool HwActive { get; private set; }
    public bool HwBottomLeft => _hw.BottomLeftOrigin != 0;

    // ---- funciones del núcleo
    private delegate* unmanaged[Cdecl]<void> _init, _deinit, _run, _reset, _unloadGame;
    private delegate* unmanaged[Cdecl]<uint> _apiVersion;
    private delegate* unmanaged[Cdecl]<RetroSystemInfo*, void> _getSystemInfo;
    private delegate* unmanaged[Cdecl]<RetroSystemAvInfo*, void> _getAvInfo;
    private delegate* unmanaged[Cdecl]<RetroGameInfo*, byte> _loadGame;
    private delegate* unmanaged[Cdecl]<nuint> _serializeSize;
    private delegate* unmanaged[Cdecl]<void*, nuint, byte> _serialize, _unserialize;
    private delegate* unmanaged[Cdecl]<uint, void*> _getMemoryData;
    private delegate* unmanaged[Cdecl]<uint, nuint> _getMemorySize;
    private delegate* unmanaged[Cdecl]<uint, uint, void> _setControllerPortDevice;
    private delegate* unmanaged[Cdecl]<IntPtr, void> _setEnvironment, _setVideoRefresh, _setAudioSample, _setAudioSampleBatch, _setInputPoll, _setInputState;

    public LibretroCore(string corePath, IRetroFrontend frontend, Dictionary<string, string> overrides, bool allowHw)
    {
        CorePath = corePath;
        _frontend = frontend;
        _overrides = overrides;
        _allowHw = allowHw;
    }

    private IntPtr Export(string name) =>
        NativeLibrary.TryGetExport(_lib, name, out var p) ? p : throw new InvalidOperationException($"el núcleo no tiene {name}");

    /** Carga la DLL, la prepara y abre el juego [romPath]. Devuelve null si todo fue bien o el motivo del fallo. */
    public string? Load(string romPath)
    {
        Current = this;
        try
        {
            _lib = NativeLibrary.Load(CorePath);
        }
        catch (Exception e)
        {
            return "No se pudo cargar el emulador: " + e.Message;
        }
        _init = (delegate* unmanaged[Cdecl]<void>)Export("retro_init");
        _deinit = (delegate* unmanaged[Cdecl]<void>)Export("retro_deinit");
        _run = (delegate* unmanaged[Cdecl]<void>)Export("retro_run");
        _reset = (delegate* unmanaged[Cdecl]<void>)Export("retro_reset");
        _unloadGame = (delegate* unmanaged[Cdecl]<void>)Export("retro_unload_game");
        _apiVersion = (delegate* unmanaged[Cdecl]<uint>)Export("retro_api_version");
        _getSystemInfo = (delegate* unmanaged[Cdecl]<RetroSystemInfo*, void>)Export("retro_get_system_info");
        _getAvInfo = (delegate* unmanaged[Cdecl]<RetroSystemAvInfo*, void>)Export("retro_get_system_av_info");
        _loadGame = (delegate* unmanaged[Cdecl]<RetroGameInfo*, byte>)Export("retro_load_game");
        _serializeSize = (delegate* unmanaged[Cdecl]<nuint>)Export("retro_serialize_size");
        _serialize = (delegate* unmanaged[Cdecl]<void*, nuint, byte>)Export("retro_serialize");
        _unserialize = (delegate* unmanaged[Cdecl]<void*, nuint, byte>)Export("retro_unserialize");
        _getMemoryData = (delegate* unmanaged[Cdecl]<uint, void*>)Export("retro_get_memory_data");
        _getMemorySize = (delegate* unmanaged[Cdecl]<uint, nuint>)Export("retro_get_memory_size");
        _setControllerPortDevice = (delegate* unmanaged[Cdecl]<uint, uint, void>)Export("retro_set_controller_port_device");
        _setEnvironment = (delegate* unmanaged[Cdecl]<IntPtr, void>)Export("retro_set_environment");
        _setVideoRefresh = (delegate* unmanaged[Cdecl]<IntPtr, void>)Export("retro_set_video_refresh");
        _setAudioSample = (delegate* unmanaged[Cdecl]<IntPtr, void>)Export("retro_set_audio_sample");
        _setAudioSampleBatch = (delegate* unmanaged[Cdecl]<IntPtr, void>)Export("retro_set_audio_sample_batch");
        _setInputPoll = (delegate* unmanaged[Cdecl]<IntPtr, void>)Export("retro_set_input_poll");
        _setInputState = (delegate* unmanaged[Cdecl]<IntPtr, void>)Export("retro_set_input_state");

        if (_apiVersion() != 1) return "Este emulador es de otra versión de libretro";

        _setEnvironment((IntPtr)(delegate* unmanaged[Cdecl]<uint, void*, byte>)&EnvironmentCb);
        _setVideoRefresh((IntPtr)(delegate* unmanaged[Cdecl]<void*, uint, uint, nuint, void>)&VideoCb);
        _setAudioSample((IntPtr)(delegate* unmanaged[Cdecl]<short, short, void>)&AudioSampleCb);
        _setAudioSampleBatch((IntPtr)(delegate* unmanaged[Cdecl]<short*, nuint, nuint>)&AudioBatchCb);
        _setInputPoll((IntPtr)(delegate* unmanaged[Cdecl]<void>)&InputPollCb);
        _setInputState((IntPtr)(delegate* unmanaged[Cdecl]<uint, uint, uint, uint, short>)&InputStateCb);

        _init();
        _initialized = true;

        RetroSystemInfo info;
        _getSystemInfo(&info);
        LibraryName = Retro.Str(info.LibraryName) ?? "";
        LibraryVersion = Retro.Str(info.LibraryVersion) ?? "";
        NeedFullpath = info.NeedFullpath != 0;
        AppLog.Write($"Núcleo {LibraryName} {LibraryVersion} (necesita ruta: {NeedFullpath})");

        var game = new RetroGameInfo { Path = Utf8(romPath) };
        if (!NeedFullpath)
        {
            var bytes = File.ReadAllBytes(romPath);
            _gameData = (IntPtr)NativeMemory.Alloc((nuint)Math.Max(1, bytes.Length));
            Marshal.Copy(bytes, 0, _gameData, bytes.Length);
            game.Data = _gameData;
            game.Size = (nuint)bytes.Length;
        }
        if (_loadGame(&game) == 0) return "";
        _gameLoaded = true;

        RetroSystemAvInfo av;
        _getAvInfo(&av);
        Av = av;
        AppLog.Write($"Imagen {av.Geometry.BaseWidth}x{av.Geometry.BaseHeight} (máx. {av.Geometry.MaxWidth}x{av.Geometry.MaxHeight}, " +
                     $"aspecto {av.Geometry.AspectRatio:0.###}), {av.Timing.Fps:0.###} fps, sonido {av.Timing.SampleRate:0} Hz");

        if (HwActive && Gl != null)
        {
            Gl.EnsureFramebuffer((int)Math.Max(av.Geometry.MaxWidth, av.Geometry.BaseWidth), (int)Math.Max(av.Geometry.MaxHeight, av.Geometry.BaseHeight),
                _hw.Depth != 0, _hw.Stencil != 0);
            if (_hw.ContextReset != IntPtr.Zero) ((delegate* unmanaged[Cdecl]<void>)_hw.ContextReset)();
        }
        return null;
    }

    public void Run() => _run();

    public void Reset() => _reset();

    public void SetControllerPortDevice(uint port, uint device) => _setControllerPortDevice(port, device);

    public byte[]? Serialize()
    {
        var size = (int)_serializeSize();
        if (size <= 0) return null;
        var buffer = new byte[size];
        fixed (byte* p = buffer) return _serialize(p, (nuint)size) != 0 ? buffer : null;
    }

    public bool Unserialize(byte[] state)
    {
        fixed (byte* p = state) return _unserialize(p, (nuint)state.Length) != 0;
    }

    /** La «memoria de pilas» del cartucho (o la tarjeta de memoria): dónde está y cuánto mide. */
    public Span<byte> SaveRam
    {
        get
        {
            var p = _getMemoryData(Retro.MemorySaveRam);
            var size = (int)_getMemorySize(Retro.MemorySaveRam);
            return p == null || size <= 0 ? Span<byte>.Empty : new Span<byte>(p, size);
        }
    }

    /** Cambia una opción mientras se juega (la paleta de la Game Boy...). */
    public void SetOption(string key, string value)
    {
        _overrides[key] = value;
        if (Options.TryGetValue(key, out var o)) o.Value = value;
        _optionsChanged = true;
    }

    // ---------------------------------------------------------------- environment

    private bool Environment(uint cmd, void* data)
    {
        var experimental = (cmd & Retro.Experimental) != 0;
        var c = cmd & ~(Retro.Experimental | Retro.Private);
        switch (c)
        {
            case Retro.EnvSetRotation:
                return data != null && *(uint*)data == 0;
            case Retro.EnvGetOverscan:
                if (data != null) *(byte*)data = 0;
                return true;
            case Retro.EnvGetCanDupe:
                if (data != null) *(byte*)data = 1;
                return true;
            case Retro.EnvSetMessage:
                if (data != null && Retro.Str(((RetroMessage*)data)->Msg) is { } msg) _frontend.OnMessage(msg);
                return true;
            case Retro.EnvShutdown:
                ShutdownRequested = true;
                return true;
            case Retro.EnvSetPerformanceLevel:
                return true;
            case Retro.EnvGetSystemDirectory:
                if (data == null) return false;
                *(IntPtr*)data = Utf8(AppPaths.System);
                return true;
            case Retro.EnvSetPixelFormat:
            {
                if (data == null) return false;
                var f = *(int*)data;
                if (f is < 0 or > 2) return false;
                PixelFormat = f;
                return true;
            }
            case Retro.EnvSetInputDescriptors:
            case Retro.EnvSetDiskControlInterface:
            case Retro.EnvSetSupportNoGame:
            case Retro.EnvSetProcAddressCallback:
            case Retro.EnvSetSubsystemInfo:
            case Retro.EnvSetMemoryMaps:
            case Retro.EnvSetSupportAchievements:
            case Retro.EnvSetSerializationQuirks: // también SET_HW_SHARED_CONTEXT (44 experimental)
            case Retro.EnvSetCoreOptionsDisplay:
            case Retro.EnvSetDiskControlExtInterface:
            case Retro.EnvSetMinimumAudioLatency:
            case Retro.EnvSetContentInfoOverride:
            case Retro.EnvSetCoreOptionsUpdateDisplayCallback:
                return true;
            case Retro.EnvSetHwRender:
                return data != null && SetHwRender((RetroHwRenderCallback*)data);
            case Retro.EnvGetVariable:
            {
                if (data == null) return false;
                var v = (RetroVariable*)data;
                var key = Retro.Str(v->Key);
                if (key != null && TryGetOption(key, out var value))
                {
                    v->Value = Utf8(value);
                    return true;
                }
                v->Value = IntPtr.Zero;
                return false;
            }
            case Retro.EnvSetVariables:
                if (data != null) ParseVariables((RetroVariable*)data);
                return true;
            case Retro.EnvGetVariableUpdate:
                if (data == null) return false;
                *(byte*)data = (byte)(_optionsChanged ? 1 : 0);
                _optionsChanged = false;
                return true;
            case Retro.EnvGetLibretroPath:
                if (data == null) return false;
                *(IntPtr*)data = Utf8(CorePath);
                return true;
            case Retro.EnvGetInputDeviceCapabilities:
                if (data == null) return false;
                *(ulong*)data = (1UL << (int)Retro.DeviceJoypad) | (1UL << (int)Retro.DeviceAnalog);
                return true;
            case Retro.EnvGetLogInterface:
                if (data == null) return false;
                *(IntPtr*)data = (IntPtr)(delegate* unmanaged[Cdecl]<int, byte*, long, long, long, long, long, long, long, long, long, long, void>)&LogCb;
                return true;
            case Retro.EnvGetCoreAssetsDirectory:
                if (data == null) return false;
                *(IntPtr*)data = Utf8(AppPaths.System);
                return true;
            case Retro.EnvGetSaveDirectory:
                if (data == null) return false;
                Directory.CreateDirectory(AppPaths.CoreSaves);
                *(IntPtr*)data = Utf8(AppPaths.CoreSaves);
                return true;
            case Retro.EnvSetSystemAvInfo:
                if (data == null) return false;
                Av = *(RetroSystemAvInfo*)data;
                AvChanged = true;
                return true;
            case Retro.EnvSetControllerInfo:
                if (data != null) ParseControllerInfo((RetroControllerInfo*)data);
                return true;
            case Retro.EnvSetGeometry:
                if (data == null) return false;
                Av.Geometry = *(RetroGameGeometry*)data;
                AvChanged = true;
                return true;
            case Retro.EnvGetUsername:
                if (data == null) return false;
                *(IntPtr*)data = Utf8("Jugador");
                return true;
            case Retro.EnvGetLanguage:
                if (data == null) return false;
                *(uint*)data = Retro.LanguageSpanish;
                return true;
            case Retro.EnvGetAudioVideoEnable:
                if (data != null) *(int*)data = 3;
                return true;
            case Retro.EnvGetFastforwarding:
                if (data == null) return false;
                *(byte*)data = (byte)(FastForwarding ? 1 : 0);
                return true;
            case Retro.EnvGetTargetRefreshRate:
                if (data == null) return false;
                *(float*)data = 60f;
                return true;
            case Retro.EnvGetInputBitmasks:
                return true;
            case Retro.EnvGetCoreOptionsVersion:
                if (data == null) return false;
                *(uint*)data = 2;
                return true;
            case Retro.EnvSetCoreOptions:
                if (data != null) ParseOptionsV1((byte*)data);
                return true;
            case Retro.EnvSetCoreOptionsIntl:
                if (data != null) ParseOptionsV1(*(byte**)data); // la versión en inglés (us)
                return true;
            case Retro.EnvSetCoreOptionsV2:
                if (data != null) ParseOptionsV2((byte*)data);
                return true;
            case Retro.EnvSetCoreOptionsV2Intl:
                if (data != null) ParseOptionsV2(*(byte**)data);
                return true;
            case Retro.EnvGetPreferredHwRender:
                if (data == null || !_allowHw) return false;
                *(uint*)data = Retro.HwContextOpenGlCore;
                return true;
            case Retro.EnvGetDiskControlInterfaceVersion:
            case Retro.EnvGetMessageInterfaceVersion:
                if (data == null) return false;
                *(uint*)data = 1;
                return true;
            case Retro.EnvSetMessageExt:
                if (data != null)
                {
                    var m = (RetroMessageExt*)data;
                    var text = Retro.Str(m->Msg);
                    if (text != null && m->Target != 2) _frontend.OnMessage(text); // 2 = solo para el registro
                    else if (text != null) AppLog.Write("[núcleo] " + text);
                }
                return true;
            case Retro.EnvGetInputMaxUsers:
                if (data == null) return false;
                *(uint*)data = 2;
                return true;
            case Retro.EnvSetVariable:
            {
                if (data == null) return true;
                var v = (RetroVariable*)data;
                var key = Retro.Str(v->Key);
                var value = Retro.Str(v->Value);
                if (key == null || value == null) return false;
                if (Options.TryGetValue(key, out var o)) o.Value = value;
                return true;
            }
            case Retro.EnvGetSavestateContext:
                if (data != null) *(int*)data = 0;
                return true;
            case Retro.EnvGetJitCapable:
                if (data != null) *(byte*)data = 1;
                return true;
            default:
                _ = experimental;
                return false;
        }
    }

    private bool TryGetOption(string key, out string value)
    {
        if (Options.TryGetValue(key, out var o))
        {
            value = o.Value;
            return true;
        }
        return _overrides.TryGetValue(key, out value!);
    }

    private void AddOption(string key, string description, List<string> values, string? defaultValue)
    {
        var def = defaultValue ?? values.FirstOrDefault() ?? "";
        Options[key] = new CoreOption
        {
            Key = key,
            Description = description,
            Values = values,
            Default = def,
            Value = _overrides.TryGetValue(key, out var v) ? v : def,
        };
    }

    /** SET_VARIABLES: «Descripción; valor1|valor2|valor3» (el primero es el de serie). */
    private void ParseVariables(RetroVariable* vars)
    {
        for (var v = vars; v->Key != IntPtr.Zero; v++)
        {
            var key = Retro.Str(v->Key)!;
            var text = Retro.Str(v->Value) ?? "";
            var semi = text.IndexOf(';');
            var desc = semi >= 0 ? text[..semi].Trim() : "";
            var values = (semi >= 0 ? text[(semi + 1)..] : text).Trim().Split('|').ToList();
            AddOption(key, desc, values, null);
        }
    }

    private const int ValuesBytes = Retro.NumCoreOptionValuesMax * 16;

    /** retro_core_option_definition: clave, descripción, información, 128 valores (valor, etiqueta) y el de serie. */
    private void ParseOptionsV1(byte* defs)
    {
        if (defs == null) return;
        const int size = 3 * 8 + ValuesBytes + 8;
        for (var p = defs; *(IntPtr*)p != IntPtr.Zero; p += size)
            AddOption(Retro.Str(*(IntPtr*)p)!, Retro.Str(*(IntPtr*)(p + 8)) ?? "", ReadValues(p + 24), Retro.Str(*(IntPtr*)(p + 24 + ValuesBytes)));
    }

    /** retro_core_options_v2: categorías y definiciones (clave, 5 textos, 128 valores y el de serie). */
    private void ParseOptionsV2(byte* options)
    {
        if (options == null) return;
        var defs = *(byte**)(options + 8);
        if (defs == null) return;
        const int size = 6 * 8 + ValuesBytes + 8;
        for (var p = defs; *(IntPtr*)p != IntPtr.Zero; p += size)
            AddOption(Retro.Str(*(IntPtr*)p)!, Retro.Str(*(IntPtr*)(p + 8)) ?? "", ReadValues(p + 48), Retro.Str(*(IntPtr*)(p + 48 + ValuesBytes)));
    }

    private static List<string> ReadValues(byte* p)
    {
        var values = new List<string>();
        for (var i = 0; i < Retro.NumCoreOptionValuesMax; i++)
        {
            var v = *(IntPtr*)(p + i * 16);
            if (v == IntPtr.Zero) break;
            values.Add(Retro.Str(v)!);
        }
        return values;
    }

    private void ParseControllerInfo(RetroControllerInfo* info)
    {
        for (var port = 0; port < ControllerTypes.Length && info[port].Types != IntPtr.Zero; port++)
        {
            ControllerTypes[port].Clear();
            var types = (RetroControllerDescription*)info[port].Types;
            for (var i = 0; i < info[port].NumTypes; i++)
                ControllerTypes[port].Add((Retro.Str(types[i].Desc) ?? "", types[i].Id));
        }
    }

    private bool SetHwRender(RetroHwRenderCallback* cb)
    {
        if (!_allowHw) return false;
        var type = cb->ContextType;
        if (type != Retro.HwContextOpenGl && type != Retro.HwContextOpenGlCore)
        {
            AppLog.Write($"El núcleo pide un contexto gráfico de tipo {type}: no disponible");
            return false;
        }
        Gl?.Dispose();
        Gl = GlContext.Create((int)cb->VersionMajor, (int)cb->VersionMinor, type == Retro.HwContextOpenGlCore, cb->DebugContext != 0, out var error);
        if (Gl == null)
        {
            AppLog.Write($"OpenGL {(type == Retro.HwContextOpenGlCore ? "core " : "")}{cb->VersionMajor}.{cb->VersionMinor} no disponible: {error}");
            return false;
        }
        cb->GetCurrentFramebuffer = (IntPtr)(delegate* unmanaged[Cdecl]<nuint>)&GetFramebufferCb;
        cb->GetProcAddress = (IntPtr)(delegate* unmanaged[Cdecl]<byte*, IntPtr>)&GetProcAddressCb;
        _hw = *cb;
        HwActive = true;
        AppLog.Write($"OpenGL listo: {Gl.Description}");
        return true;
    }

    /** Una cadena UTF-8 que sigue viva mientras el núcleo esté cargado. */
    private IntPtr Utf8(string s)
    {
        if (_strings.TryGetValue(s, out var p)) return p;
        p = Marshal.StringToCoTaskMemUTF8(s);
        _strings[s] = p;
        return p;
    }

    // ---------------------------------------------------------------- llamadas de vuelta (desde el núcleo)

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static byte EnvironmentCb(uint cmd, void* data)
    {
        try
        {
            return (byte)(Current?.Environment(cmd, data) == true ? 1 : 0);
        }
        catch (Exception e)
        {
            AppLog.Write($"Error en environment {cmd}: {e}");
            return 0;
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void VideoCb(void* data, uint width, uint height, nuint pitch)
    {
        try
        {
            Current?._frontend.OnVideo((IntPtr)data, width, height, pitch);
        }
        catch (Exception e)
        {
            AppLog.Write("Error al pintar: " + e.Message);
        }
    }

    [ThreadStatic] private static short[]? _single;

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void AudioSampleCb(short left, short right)
    {
        var s = _single ??= new short[2];
        s[0] = left;
        s[1] = right;
        fixed (short* p = s) Current?._frontend.OnAudio(p, 1);
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static nuint AudioBatchCb(short* data, nuint frames)
    {
        Current?._frontend.OnAudio(data, (int)frames);
        return frames;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void InputPollCb()
    {
        try
        {
            Current?._frontend.OnInputPoll();
        }
        catch (Exception e)
        {
            AppLog.Write("Error al leer los mandos: " + e.Message);
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static short InputStateCb(uint port, uint device, uint index, uint id) =>
        Current?._frontend.OnInputState(port, device, index, id) ?? 0;

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void LogCb(int level, byte* fmt, long a0, long a1, long a2, long a3, long a4, long a5, long a6, long a7, long a8, long a9)
    {
        try
        {
            if (level < 1) return; // los de depuración no
            Span<long> args = [a0, a1, a2, a3, a4, a5, a6, a7, a8, a9];
            var label = level switch { 1 => "info", 2 => "aviso", 3 => "ERROR", _ => "?" };
            AppLog.Write($"[núcleo {label}] {CFormat.Format(fmt, args)}");
        }
        catch (Exception)
        {
            // un registro mal formado no debe tirar nada
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static nuint GetFramebufferCb() => Current?.Gl?.Framebuffer ?? 0;

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static IntPtr GetProcAddressCb(byte* sym)
    {
        var name = Retro.Str(sym);
        return name == null || Current?.Gl == null ? IntPtr.Zero : Current.Gl.GetProc(name);
    }

    // ---------------------------------------------------------------- cierre

    public void Dispose()
    {
        try
        {
            if (_gameLoaded)
            {
                if (HwActive && _hw.ContextDestroy != IntPtr.Zero) ((delegate* unmanaged[Cdecl]<void>)_hw.ContextDestroy)();
                _unloadGame();
                _gameLoaded = false;
            }
            if (_initialized)
            {
                _deinit();
                _initialized = false;
            }
        }
        catch (Exception e)
        {
            AppLog.Write("Error al cerrar el núcleo: " + e.Message);
        }
        Gl?.Dispose();
        Gl = null;
        if (_gameData != IntPtr.Zero)
        {
            NativeMemory.Free((void*)_gameData);
            _gameData = IntPtr.Zero;
        }
        if (_lib != IntPtr.Zero)
        {
            NativeLibrary.Free(_lib);
            _lib = IntPtr.Zero;
        }
        foreach (var p in _strings.Values) Marshal.FreeCoTaskMem(p);
        _strings.Clear();
        if (Current == this) Current = null;
    }
}
