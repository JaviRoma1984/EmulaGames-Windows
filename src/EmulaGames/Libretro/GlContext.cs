using System.Runtime.InteropServices;

namespace EmulaGames.Libretro;

/**
 * Un contexto OpenGL propio, en una ventana oculta, para los núcleos que pintan con la tarjeta gráfica (la PSP). El
 * núcleo dibuja en un «framebuffer» de la app y, en cada fotograma, la imagen se lee (glReadPixels) para enseñarla en
 * la ventana como la de cualquier otra consola. Todo se usa desde el hilo del emulador.
 */
internal sealed unsafe class GlContext : IDisposable
{
    private const uint CsOwnDc = 0x0020;
    private const uint WsPopup = 0x80000000;
    private const uint PfdDrawToWindow = 4, PfdSupportOpenGl = 0x20, PfdDoubleBuffer = 1;

    private const int WglContextMajor = 0x2091, WglContextMinor = 0x2092, WglContextFlags = 0x2094, WglContextProfileMask = 0x9126;
    private const int WglCoreProfile = 1, WglCompatibilityProfile = 2, WglDebugBit = 1;

    private const uint GlTexture2D = 0x0DE1, GlRgba8 = 0x8058, GlRgba = 0x1908, GlUnsignedByte = 0x1401, GlBgra = 0x80E1;
    private const uint GlFramebuffer = 0x8D40, GlRenderbuffer = 0x8D41, GlColorAttachment0 = 0x8CE0;
    private const uint GlDepth24Stencil8 = 0x88F0, GlDepthStencilAttachment = 0x821A, GlDepthComponent24 = 0x81A6, GlDepthAttachment = 0x8D00;
    private const uint GlFramebufferComplete = 0x8CD5, GlTextureMinFilter = 0x2801, GlTextureMagFilter = 0x2800, GlNearest = 0x2600;
    private const uint GlPackAlignment = 0x0D05, GlVersion = 0x1F02, GlRenderer = 0x1F01;

    [StructLayout(LayoutKind.Sequential)]
    private struct PixelFormatDescriptor
    {
        public ushort Size, Version;
        public uint Flags;
        public byte PixelType, ColorBits, RedBits, RedShift, GreenBits, GreenShift, BlueBits, BlueShift, AlphaBits, AlphaShift;
        public byte AccumBits, AccumRedBits, AccumGreenBits, AccumBlueBits, AccumAlphaBits, DepthBits, StencilBits, AuxBuffers;
        public byte LayerType, Reserved;
        public uint LayerMask, VisibleMask, DamageMask;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WndClassEx
    {
        public uint Size, Style;
        public IntPtr WndProc;
        public int ClsExtra, WndExtra;
        public IntPtr Instance, Icon, Cursor, Background;
        public string? MenuName;
        public string ClassName;
        public IntPtr IconSm;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern ushort RegisterClassExW(ref WndClassEx wc);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateWindowExW(uint exStyle, string className, string name, uint style, int x, int y, int w, int h,
        IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);

    [DllImport("user32.dll")] private static extern bool DestroyWindow(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
    [DllImport("gdi32.dll")] private static extern int ChoosePixelFormat(IntPtr dc, ref PixelFormatDescriptor pfd);
    [DllImport("gdi32.dll")] private static extern bool SetPixelFormat(IntPtr dc, int format, ref PixelFormatDescriptor pfd);
    [DllImport("opengl32.dll")] private static extern IntPtr wglCreateContext(IntPtr dc);
    [DllImport("opengl32.dll")] private static extern bool wglMakeCurrent(IntPtr dc, IntPtr ctx);
    [DllImport("opengl32.dll")] private static extern bool wglDeleteContext(IntPtr ctx);
    [DllImport("opengl32.dll", CharSet = CharSet.Ansi)] private static extern IntPtr wglGetProcAddress(string name);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr GetModuleHandleW(string? name);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr LoadLibraryW(string name);
    [DllImport("kernel32.dll", CharSet = CharSet.Ansi)] private static extern IntPtr GetProcAddress(IntPtr module, string name);

    private static bool _classRegistered;
    private const string ClassName = "EmulaGamesGL";

    private IntPtr _hwnd, _dc, _ctx;
    private readonly IntPtr _opengl32;
    private uint _fbo, _tex, _rb;

    public int Width { get; private set; }
    public int Height { get; private set; }
    public uint Framebuffer => _fbo;
    public string Description { get; private set; } = "";

    // Funciones de OpenGL (las de la 1.1 salen de opengl32.dll; las demás, de wglGetProcAddress).
    private delegate* unmanaged[Stdcall]<int, uint*, void> _genFramebuffers;
    private delegate* unmanaged[Stdcall]<uint, uint, void> _bindFramebuffer;
    private delegate* unmanaged[Stdcall]<uint, uint, uint, uint, int, void> _framebufferTexture2D;
    private delegate* unmanaged[Stdcall]<int, uint*, void> _genRenderbuffers;
    private delegate* unmanaged[Stdcall]<uint, uint, void> _bindRenderbuffer;
    private delegate* unmanaged[Stdcall]<uint, uint, int, int, void> _renderbufferStorage;
    private delegate* unmanaged[Stdcall]<uint, uint, uint, uint, void> _framebufferRenderbuffer;
    private delegate* unmanaged[Stdcall]<uint, uint> _checkFramebufferStatus;
    private delegate* unmanaged[Stdcall]<int, uint*, void> _deleteFramebuffers;
    private delegate* unmanaged[Stdcall]<int, uint*, void> _deleteRenderbuffers;
    private delegate* unmanaged[Stdcall]<int, uint*, void> _genTextures;
    private delegate* unmanaged[Stdcall]<int, uint*, void> _deleteTextures;
    private delegate* unmanaged[Stdcall]<uint, uint, void> _bindTexture;
    private delegate* unmanaged[Stdcall]<uint, int, int, int, int, int, uint, uint, void*, void> _texImage2D;
    private delegate* unmanaged[Stdcall]<uint, uint, int, void> _texParameteri;
    private delegate* unmanaged[Stdcall]<int, int, int, int, uint, uint, void*, void> _readPixels;
    private delegate* unmanaged[Stdcall]<uint, int, void> _pixelStorei;
    private delegate* unmanaged[Stdcall]<uint, byte*> _getString;

    private GlContext()
    {
        _opengl32 = LoadLibraryW("opengl32.dll");
    }

    /** Crea el contexto (versión [major].[minor], perfil «core» si [core]) y lo deja activo en este hilo; null si no se puede. */
    public static GlContext? Create(int major, int minor, bool core, bool debug, out string error)
    {
        var gl = new GlContext();
        try
        {
            gl.Init(major, minor, core, debug);
            error = "";
            return gl;
        }
        catch (Exception e)
        {
            error = e.Message;
            gl.Dispose();
            return null;
        }
    }

    private void Init(int major, int minor, bool core, bool debug)
    {
        var instance = GetModuleHandleW(null);
        if (!_classRegistered)
        {
            var wc = new WndClassEx
            {
                Size = (uint)Marshal.SizeOf<WndClassEx>(),
                Style = CsOwnDc,
                WndProc = GetProcAddress(GetModuleHandleW("user32.dll"), "DefWindowProcW"),
                Instance = instance,
                ClassName = ClassName,
            };
            RegisterClassExW(ref wc); // si ya estaba registrada, falla sin más
            _classRegistered = true;
        }
        _hwnd = CreateWindowExW(0, ClassName, "EmulaGames GL", WsPopup, 0, 0, 64, 64, IntPtr.Zero, IntPtr.Zero, instance, IntPtr.Zero);
        if (_hwnd == IntPtr.Zero) throw new InvalidOperationException("no se pudo crear la ventana de OpenGL");
        _dc = GetDC(_hwnd);
        var pfd = new PixelFormatDescriptor
        {
            Size = (ushort)Marshal.SizeOf<PixelFormatDescriptor>(),
            Version = 1,
            Flags = PfdDrawToWindow | PfdSupportOpenGl | PfdDoubleBuffer,
            ColorBits = 32,
            AlphaBits = 8,
            DepthBits = 24,
            StencilBits = 8,
        };
        var format = ChoosePixelFormat(_dc, ref pfd);
        if (format == 0 || !SetPixelFormat(_dc, format, ref pfd)) throw new InvalidOperationException("formato de píxel de OpenGL no disponible");

        var legacy = wglCreateContext(_dc);
        if (legacy == IntPtr.Zero || !wglMakeCurrent(_dc, legacy)) throw new InvalidOperationException("OpenGL no disponible");
        var createAttribs = (delegate* unmanaged[Stdcall]<IntPtr, IntPtr, int*, IntPtr>)wglGetProcAddress("wglCreateContextAttribsARB");
        if (createAttribs != null)
        {
            if (core && (major < 3 || (major == 3 && minor < 2)))
            {
                major = 3;
                minor = 2;
            }
            var attribs = stackalloc int[]
            {
                WglContextMajor, Math.Max(major, 2), WglContextMinor, minor,
                WglContextFlags, debug ? WglDebugBit : 0,
                WglContextProfileMask, core ? WglCoreProfile : WglCompatibilityProfile,
                0,
            };
            var modern = createAttribs(_dc, IntPtr.Zero, attribs);
            if (modern != IntPtr.Zero)
            {
                wglMakeCurrent(_dc, modern);
                wglDeleteContext(legacy);
                _ctx = modern;
            }
        }
        if (_ctx == IntPtr.Zero)
        {
            if (core) throw new InvalidOperationException("la tarjeta no da OpenGL " + major + "." + minor);
            _ctx = legacy;
        }
        LoadFunctions();
        Description = $"{Retro.Str(_getString(GlVersion))} · {Retro.Str(_getString(GlRenderer))}";
    }

    private void LoadFunctions()
    {
        _genFramebuffers = (delegate* unmanaged[Stdcall]<int, uint*, void>)Need("glGenFramebuffers");
        _bindFramebuffer = (delegate* unmanaged[Stdcall]<uint, uint, void>)Need("glBindFramebuffer");
        _framebufferTexture2D = (delegate* unmanaged[Stdcall]<uint, uint, uint, uint, int, void>)Need("glFramebufferTexture2D");
        _genRenderbuffers = (delegate* unmanaged[Stdcall]<int, uint*, void>)Need("glGenRenderbuffers");
        _bindRenderbuffer = (delegate* unmanaged[Stdcall]<uint, uint, void>)Need("glBindRenderbuffer");
        _renderbufferStorage = (delegate* unmanaged[Stdcall]<uint, uint, int, int, void>)Need("glRenderbufferStorage");
        _framebufferRenderbuffer = (delegate* unmanaged[Stdcall]<uint, uint, uint, uint, void>)Need("glFramebufferRenderbuffer");
        _checkFramebufferStatus = (delegate* unmanaged[Stdcall]<uint, uint>)Need("glCheckFramebufferStatus");
        _deleteFramebuffers = (delegate* unmanaged[Stdcall]<int, uint*, void>)Need("glDeleteFramebuffers");
        _deleteRenderbuffers = (delegate* unmanaged[Stdcall]<int, uint*, void>)Need("glDeleteRenderbuffers");
        _genTextures = (delegate* unmanaged[Stdcall]<int, uint*, void>)Need("glGenTextures");
        _deleteTextures = (delegate* unmanaged[Stdcall]<int, uint*, void>)Need("glDeleteTextures");
        _bindTexture = (delegate* unmanaged[Stdcall]<uint, uint, void>)Need("glBindTexture");
        _texImage2D = (delegate* unmanaged[Stdcall]<uint, int, int, int, int, int, uint, uint, void*, void>)Need("glTexImage2D");
        _texParameteri = (delegate* unmanaged[Stdcall]<uint, uint, int, void>)Need("glTexParameteri");
        _readPixels = (delegate* unmanaged[Stdcall]<int, int, int, int, uint, uint, void*, void>)Need("glReadPixels");
        _pixelStorei = (delegate* unmanaged[Stdcall]<uint, int, void>)Need("glPixelStorei");
        _getString = (delegate* unmanaged[Stdcall]<uint, byte*>)Need("glGetString");
    }

    private IntPtr Need(string name)
    {
        var p = GetProc(name);
        if (p == IntPtr.Zero) throw new InvalidOperationException("falta la función de OpenGL " + name);
        return p;
    }

    /** Lo que pide el núcleo con get_proc_address. */
    public IntPtr GetProc(string name)
    {
        var p = wglGetProcAddress(name);
        var v = p.ToInt64();
        if (v is 0 or 1 or 2 or 3 or -1) p = GetProcAddress(_opengl32, name);
        return p;
    }

    /** Deja listo el framebuffer donde pinta el núcleo, de [w]x[h] (el tamaño máximo de su imagen). */
    public void EnsureFramebuffer(int w, int h, bool depth, bool stencil)
    {
        if (_fbo != 0 && w <= Width && h <= Height) return;
        DeleteFramebuffer();
        Width = Math.Max(w, 16);
        Height = Math.Max(h, 16);
        uint id;
        _genTextures(1, &id);
        _tex = id;
        _bindTexture(GlTexture2D, _tex);
        _texParameteri(GlTexture2D, GlTextureMinFilter, (int)GlNearest);
        _texParameteri(GlTexture2D, GlTextureMagFilter, (int)GlNearest);
        _texImage2D(GlTexture2D, 0, (int)GlRgba8, Width, Height, 0, GlRgba, GlUnsignedByte, null);
        _bindTexture(GlTexture2D, 0);
        _genFramebuffers(1, &id);
        _fbo = id;
        _bindFramebuffer(GlFramebuffer, _fbo);
        _framebufferTexture2D(GlFramebuffer, GlColorAttachment0, GlTexture2D, _tex, 0);
        if (depth || stencil)
        {
            _genRenderbuffers(1, &id);
            _rb = id;
            _bindRenderbuffer(GlRenderbuffer, _rb);
            if (stencil)
            {
                _renderbufferStorage(GlRenderbuffer, GlDepth24Stencil8, Width, Height);
                _framebufferRenderbuffer(GlFramebuffer, GlDepthStencilAttachment, GlRenderbuffer, _rb);
            }
            else
            {
                _renderbufferStorage(GlRenderbuffer, GlDepthComponent24, Width, Height);
                _framebufferRenderbuffer(GlFramebuffer, GlDepthAttachment, GlRenderbuffer, _rb);
            }
            _bindRenderbuffer(GlRenderbuffer, 0);
        }
        var status = _checkFramebufferStatus(GlFramebuffer);
        _bindFramebuffer(GlFramebuffer, 0);
        if (status != GlFramebufferComplete) throw new InvalidOperationException($"framebuffer incompleto (0x{status:x})");
    }

    /** Lee la imagen de [w]x[h] que acaba de pintar el núcleo, en BGRA, y la da la vuelta si OpenGL la dejó al revés. */
    public void ReadPixels(int w, int h, int[] dest, bool bottomLeftOrigin)
    {
        _bindFramebuffer(GlFramebuffer, _fbo);
        _pixelStorei(GlPackAlignment, 4);
        fixed (int* p = dest) _readPixels(0, 0, w, h, GlBgra, GlUnsignedByte, p);
        if (!bottomLeftOrigin) return;
        var row = new int[w];
        for (int top = 0, bottom = h - 1; top < bottom; top++, bottom--)
        {
            Array.Copy(dest, top * w, row, 0, w);
            Array.Copy(dest, bottom * w, dest, top * w, w);
            Array.Copy(row, 0, dest, bottom * w, w);
        }
    }

    public void MakeCurrent() => wglMakeCurrent(_dc, _ctx);

    private void DeleteFramebuffer()
    {
        uint id;
        if (_fbo != 0) { id = _fbo; _deleteFramebuffers(1, &id); _fbo = 0; }
        if (_rb != 0) { id = _rb; _deleteRenderbuffers(1, &id); _rb = 0; }
        if (_tex != 0) { id = _tex; _deleteTextures(1, &id); _tex = 0; }
    }

    public void Dispose()
    {
        try
        {
            if (_ctx != IntPtr.Zero)
            {
                if (_deleteFramebuffers != null) DeleteFramebuffer();
                wglMakeCurrent(IntPtr.Zero, IntPtr.Zero);
                wglDeleteContext(_ctx);
                _ctx = IntPtr.Zero;
            }
            if (_dc != IntPtr.Zero) ReleaseDC(_hwnd, _dc);
            if (_hwnd != IntPtr.Zero) DestroyWindow(_hwnd);
        }
        catch (Exception)
        {
            // al cerrar no importa
        }
        _dc = IntPtr.Zero;
        _hwnd = IntPtr.Zero;
    }
}
