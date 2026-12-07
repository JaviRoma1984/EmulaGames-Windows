using System.Runtime.InteropServices;
using System.Text;

namespace EmulaGames.Libretro;

/** Constantes y estructuras de la interfaz libretro (libretro.h), las que usa la app. */
internal static class Retro
{
    public const uint DeviceNone = 0, DeviceJoypad = 1, DeviceMouse = 2, DeviceKeyboard = 3, DeviceAnalog = 5;
    public const uint DeviceTypeMask = 0xff;

    public const int JoyB = 0, JoyY = 1, JoySelect = 2, JoyStart = 3, JoyUp = 4, JoyDown = 5, JoyLeft = 6, JoyRight = 7,
        JoyA = 8, JoyX = 9, JoyL = 10, JoyR = 11, JoyL2 = 12, JoyR2 = 13, JoyL3 = 14, JoyR3 = 15;
    public const uint JoyMask = 256;

    public const uint AnalogLeft = 0, AnalogRight = 1, AnalogX = 0, AnalogY = 1;

    public const uint MemorySaveRam = 0;

    public const int Pixel0Rgb1555 = 0, PixelXrgb8888 = 1, PixelRgb565 = 2;

    public const int HwContextNone = 0, HwContextOpenGl = 1, HwContextOpenGlEs2 = 2, HwContextOpenGlCore = 3, HwContextOpenGlEs3 = 4;

    public static readonly IntPtr HwFrameBufferValid = new(-1);

    public const int LanguageSpanish = 3;

    public const uint Experimental = 0x10000;
    public const uint Private = 0x20000;

    // Órdenes de «environment» (sin la marca de experimental).
    public const uint EnvSetRotation = 1, EnvGetOverscan = 2, EnvGetCanDupe = 3, EnvSetMessage = 6, EnvShutdown = 7,
        EnvSetPerformanceLevel = 8, EnvGetSystemDirectory = 9, EnvSetPixelFormat = 10, EnvSetInputDescriptors = 11,
        EnvSetKeyboardCallback = 12, EnvSetDiskControlInterface = 13, EnvSetHwRender = 14, EnvGetVariable = 15,
        EnvSetVariables = 16, EnvGetVariableUpdate = 17, EnvSetSupportNoGame = 18, EnvGetLibretroPath = 19,
        EnvSetFrameTimeCallback = 21, EnvSetAudioCallback = 22, EnvGetRumbleInterface = 23,
        EnvGetInputDeviceCapabilities = 24, EnvGetSensorInterface = 25, EnvGetCameraInterface = 26, EnvGetLogInterface = 27,
        EnvGetPerfInterface = 28, EnvGetLocationInterface = 29, EnvGetCoreAssetsDirectory = 30, EnvGetSaveDirectory = 31,
        EnvSetSystemAvInfo = 32, EnvSetProcAddressCallback = 33, EnvSetSubsystemInfo = 34, EnvSetControllerInfo = 35,
        EnvSetMemoryMaps = 36, EnvSetGeometry = 37, EnvGetUsername = 38, EnvGetLanguage = 39,
        EnvGetCurrentSoftwareFramebuffer = 40, EnvGetHwRenderInterface = 41, EnvSetSupportAchievements = 42,
        EnvSetHwRenderContextNegotiationInterface = 43, EnvSetSerializationQuirks = 44, EnvSetHwSharedContext = 45,
        EnvGetVfsInterface = 45, EnvGetLedInterface = 46, EnvGetAudioVideoEnable = 47, EnvGetMidiInterface = 48,
        EnvGetFastforwarding = 49, EnvGetTargetRefreshRate = 50, EnvGetInputBitmasks = 51, EnvGetCoreOptionsVersion = 52,
        EnvSetCoreOptions = 53, EnvSetCoreOptionsIntl = 54, EnvSetCoreOptionsDisplay = 55, EnvGetPreferredHwRender = 56,
        EnvGetDiskControlInterfaceVersion = 57, EnvSetDiskControlExtInterface = 58, EnvGetMessageInterfaceVersion = 59,
        EnvSetMessageExt = 60, EnvGetInputMaxUsers = 61, EnvSetAudioBufferStatusCallback = 62,
        EnvSetMinimumAudioLatency = 63, EnvSetFastforwardingOverride = 64, EnvSetContentInfoOverride = 65,
        EnvGetGameInfoExt = 66, EnvSetCoreOptionsV2 = 67, EnvSetCoreOptionsV2Intl = 68,
        EnvSetCoreOptionsUpdateDisplayCallback = 69, EnvSetVariable = 70, EnvGetThrottleState = 71,
        EnvGetSavestateContext = 72, EnvGetHwRenderContextNegotiationInterfaceSupport = 73, EnvGetJitCapable = 74,
        EnvGetMicrophoneInterface = 75, EnvGetDevicePower = 77, EnvSetNetpacketInterface = 78, EnvGetPlaylistDirectory = 79,
        EnvGetFileBrowserStartDirectory = 80;

    public const int NumCoreOptionValuesMax = 128;

    public static string? Str(IntPtr p) => p == IntPtr.Zero ? null : Marshal.PtrToStringUTF8(p);

    public static unsafe string? Str(byte* p) => p == null ? null : Marshal.PtrToStringUTF8((IntPtr)p);
}

[StructLayout(LayoutKind.Sequential)]
internal struct RetroSystemInfo
{
    public IntPtr LibraryName;
    public IntPtr LibraryVersion;
    public IntPtr ValidExtensions;
    public byte NeedFullpath;
    public byte BlockExtract;
}

[StructLayout(LayoutKind.Sequential)]
internal struct RetroGameGeometry
{
    public uint BaseWidth;
    public uint BaseHeight;
    public uint MaxWidth;
    public uint MaxHeight;
    public float AspectRatio;
}

[StructLayout(LayoutKind.Sequential)]
internal struct RetroSystemTiming
{
    public double Fps;
    public double SampleRate;
}

[StructLayout(LayoutKind.Sequential)]
internal struct RetroSystemAvInfo
{
    public RetroGameGeometry Geometry;
    public RetroSystemTiming Timing;
}

[StructLayout(LayoutKind.Sequential)]
internal struct RetroGameInfo
{
    public IntPtr Path;
    public IntPtr Data;
    public nuint Size;
    public IntPtr Meta;
}

[StructLayout(LayoutKind.Sequential)]
internal struct RetroVariable
{
    public IntPtr Key;
    public IntPtr Value;
}

[StructLayout(LayoutKind.Sequential)]
internal struct RetroMessage
{
    public IntPtr Msg;
    public uint Frames;
}

[StructLayout(LayoutKind.Sequential)]
internal struct RetroMessageExt
{
    public IntPtr Msg;
    public uint Duration;
    public uint Priority;
    public int Level;
    public int Target;
    public int Type;
    public sbyte Progress;
}

[StructLayout(LayoutKind.Sequential)]
internal struct RetroControllerDescription
{
    public IntPtr Desc;
    public uint Id;
}

[StructLayout(LayoutKind.Sequential)]
internal struct RetroControllerInfo
{
    public IntPtr Types;
    public uint NumTypes;
}

[StructLayout(LayoutKind.Sequential)]
internal struct RetroHwRenderCallback
{
    public int ContextType;
    public IntPtr ContextReset;
    public IntPtr GetCurrentFramebuffer;
    public IntPtr GetProcAddress;
    public byte Depth;
    public byte Stencil;
    public byte BottomLeftOrigin;
    public uint VersionMajor;
    public uint VersionMinor;
    public byte CacheContext;
    public IntPtr ContextDestroy;
    public byte DebugContext;
}

/**
 * Los registros de los núcleos llegan como printf (con argumentos variables). En Windows de 64 bits los argumentos
 * variables van en el mismo sitio que los normales (registros y luego la pila, 8 bytes cada uno; los decimales también
 * en los registros enteros), así que se reciben como enteros y aquí se forman a mano.
 */
internal static class CFormat
{
    private static long NextArg(ReadOnlySpan<long> args, ref int arg) => arg < args.Length ? args[arg++] : 0;

    public static unsafe string Format(byte* fmt, ReadOnlySpan<long> args)
    {
        var f = Retro.Str(fmt) ?? "";
        var sb = new StringBuilder(f.Length + 32);
        var arg = 0;
        for (var i = 0; i < f.Length; i++)
        {
            var ch = f[i];
            if (ch != '%' || i + 1 >= f.Length)
            {
                sb.Append(ch);
                continue;
            }
            i++;
            if (f[i] == '%')
            {
                sb.Append('%');
                continue;
            }
            var left = false;
            var zero = false;
            while (i < f.Length && f[i] is '-' or '+' or ' ' or '#' or '0')
            {
                if (f[i] == '-') left = true;
                if (f[i] == '0') zero = true;
                i++;
            }
            var width = 0;
            if (i < f.Length && f[i] == '*')
            {
                width = (int)NextArg(args, ref arg);
                i++;
            }
            while (i < f.Length && char.IsDigit(f[i])) width = width * 10 + (f[i++] - '0');
            var precision = -1;
            if (i < f.Length && f[i] == '.')
            {
                i++;
                precision = 0;
                if (i < f.Length && f[i] == '*')
                {
                    precision = (int)NextArg(args, ref arg);
                    i++;
                }
                while (i < f.Length && char.IsDigit(f[i])) precision = precision * 10 + (f[i++] - '0');
            }
            var size = "";
            while (i < f.Length && f[i] is 'l' or 'h' or 'z' or 'j' or 't' or 'L' or 'q' or 'I')
            {
                if (f[i] == 'I' && i + 2 < f.Length && f[i + 1] == '6' && f[i + 2] == '4') { size += "ll"; i += 3; continue; }
                size += f[i++];
            }
            if (i >= f.Length) break;
            var conv = f[i];
            string text;
            switch (conv)
            {
                case 'd':
                case 'i':
                {
                    var v = NextArg(args, ref arg);
                    if (size is "" or "h" or "hh") v = (int)v;
                    text = v.ToString();
                    break;
                }
                case 'u':
                {
                    var v = NextArg(args, ref arg);
                    text = (size is "" or "h" or "hh" ? (ulong)(uint)v : (ulong)v).ToString();
                    break;
                }
                case 'x':
                case 'X':
                {
                    var v = NextArg(args, ref arg);
                    var u = size is "" or "h" or "hh" ? (ulong)(uint)v : (ulong)v;
                    text = conv == 'x' ? u.ToString("x") : u.ToString("X");
                    break;
                }
                case 'o':
                    text = Convert.ToString(NextArg(args, ref arg), 8);
                    break;
                case 'c':
                    text = ((char)(byte)NextArg(args, ref arg)).ToString();
                    break;
                case 'p':
                    text = "0x" + NextArg(args, ref arg).ToString("x");
                    break;
                case 'f':
                case 'F':
                case 'e':
                case 'E':
                case 'g':
                case 'G':
                {
                    var d = BitConverter.Int64BitsToDouble(NextArg(args, ref arg));
                    var p = precision < 0 ? 6 : precision;
                    text = conv is 'f' or 'F'
                        ? d.ToString("F" + p, System.Globalization.CultureInfo.InvariantCulture)
                        : d.ToString(conv is 'e' or 'E' ? "E" + p : "G", System.Globalization.CultureInfo.InvariantCulture);
                    break;
                }
                case 's':
                {
                    var p = (IntPtr)NextArg(args, ref arg);
                    text = p == IntPtr.Zero ? "(null)" : SafeString(p, precision);
                    break;
                }
                default:
                    text = "%" + conv;
                    break;
            }
            if (precision >= 0 && conv is 'd' or 'i' or 'u' or 'x' or 'X' && text.Length < precision) text = text.PadLeft(precision, '0');
            if (text.Length < width) text = left ? text.PadRight(width) : text.PadLeft(width, zero && conv != 's' ? '0' : ' ');
            sb.Append(text);
        }
        return sb.ToString().TrimEnd('\r', '\n');
    }

    private static unsafe string SafeString(IntPtr p, int max)
    {
        var bytes = (byte*)p;
        var len = 0;
        var limit = max >= 0 ? max : 4096;
        while (len < limit && bytes[len] != 0) len++;
        return Encoding.UTF8.GetString(bytes, len);
    }
}
