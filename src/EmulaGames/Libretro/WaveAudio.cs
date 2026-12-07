using System.Runtime.InteropServices;

namespace EmulaGames.Libretro;

/**
 * Salida de sonido con waveOut (la de siempre de Windows, sin librerías aparte): estéreo de 16 bits a la frecuencia del
 * núcleo, en trozos de ~10 ms. El emulador mira cuánto sonido queda por sonar para ir a su ritmo (ver EmulatorSession).
 */
internal sealed unsafe class WaveAudio : IDisposable
{
    private const int WaveMapper = -1;
    private const uint WhdrDone = 1;

    [StructLayout(LayoutKind.Sequential)]
    private struct WaveFormatEx
    {
        public ushort FormatTag, Channels;
        public uint SamplesPerSec, AvgBytesPerSec;
        public ushort BlockAlign, BitsPerSample, Size;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WaveHdr
    {
        public IntPtr Data;
        public uint BufferLength, BytesRecorded;
        public IntPtr User;
        public uint Flags, Loops;
        public IntPtr Next, Reserved;
    }

    [DllImport("winmm.dll")] private static extern int waveOutOpen(out IntPtr hwo, int device, ref WaveFormatEx fmt, IntPtr callback, IntPtr instance, uint flags);
    [DllImport("winmm.dll")] private static extern int waveOutPrepareHeader(IntPtr hwo, WaveHdr* hdr, int size);
    [DllImport("winmm.dll")] private static extern int waveOutUnprepareHeader(IntPtr hwo, WaveHdr* hdr, int size);
    [DllImport("winmm.dll")] private static extern int waveOutWrite(IntPtr hwo, WaveHdr* hdr, int size);
    [DllImport("winmm.dll")] private static extern int waveOutReset(IntPtr hwo);
    [DllImport("winmm.dll")] private static extern int waveOutClose(IntPtr hwo);

    private const int BufferCount = 48;

    private IntPtr _handle;
    private readonly WaveHdr* _headers;
    private readonly short* _data;
    private readonly int _chunkFrames;
    private int _current;
    private int _fill; // muestras (frames estéreo) ya puestas en el trozo actual

    public int SampleRate { get; }

    /** Milisegundos que dura un trozo. */
    public double ChunkMs => _chunkFrames * 1000.0 / SampleRate;

    private WaveAudio(IntPtr handle, int rate)
    {
        _handle = handle;
        SampleRate = rate;
        _chunkFrames = Math.Max(128, rate / 100);
        _headers = (WaveHdr*)NativeMemory.AllocZeroed((nuint)(sizeof(WaveHdr) * BufferCount));
        _data = (short*)NativeMemory.AllocZeroed((nuint)(_chunkFrames * 2 * sizeof(short) * BufferCount));
        for (var i = 0; i < BufferCount; i++)
        {
            _headers[i].Data = (IntPtr)(_data + i * _chunkFrames * 2);
            _headers[i].BufferLength = (uint)(_chunkFrames * 4);
            _headers[i].Flags = WhdrDone; // libre
        }
    }

    public static WaveAudio? Open(int sampleRate)
    {
        if (sampleRate < 8000 || sampleRate > 192000) return null;
        var fmt = new WaveFormatEx
        {
            FormatTag = 1, // PCM
            Channels = 2,
            SamplesPerSec = (uint)sampleRate,
            BitsPerSample = 16,
            BlockAlign = 4,
            AvgBytesPerSec = (uint)sampleRate * 4,
        };
        return waveOutOpen(out var h, WaveMapper, ref fmt, IntPtr.Zero, IntPtr.Zero, 0) == 0 ? new WaveAudio(h, sampleRate) : null;
    }

    /** Cuántos trozos están todavía por sonar. */
    public int QueuedChunks
    {
        get
        {
            var n = 0;
            for (var i = 0; i < BufferCount; i++)
                if ((Volatile.Read(ref _headers[i].Flags) & WhdrDone) == 0) n++;
            return n;
        }
    }

    public double QueuedMs => QueuedChunks * ChunkMs + _fill * 1000.0 / SampleRate;

    /** Añade [frames] muestras estéreo (izquierda, derecha, izquierda...). Si no cabe nada más, se descarta. */
    public void Write(ReadOnlySpan<short> samples, bool silent)
    {
        var frames = samples.Length / 2;
        var offset = 0;
        while (frames > 0)
        {
            var hdr = &_headers[_current];
            if ((Volatile.Read(ref hdr->Flags) & WhdrDone) == 0) return; // todo lleno: se pierde (no debería pasar)
            var dest = (short*)hdr->Data + _fill * 2;
            var n = Math.Min(frames, _chunkFrames - _fill);
            if (silent) new Span<short>(dest, n * 2).Clear();
            else samples.Slice(offset * 2, n * 2).CopyTo(new Span<short>(dest, n * 2));
            _fill += n;
            offset += n;
            frames -= n;
            if (_fill == _chunkFrames) Submit();
        }
    }

    private void Submit()
    {
        var hdr = &_headers[_current];
        if ((hdr->Flags & 2) != 0) waveOutUnprepareHeader(_handle, hdr, sizeof(WaveHdr)); // WHDR_PREPARED
        hdr->Flags = 0;
        hdr->BufferLength = (uint)(_fill * 4);
        waveOutPrepareHeader(_handle, hdr, sizeof(WaveHdr));
        waveOutWrite(_handle, hdr, sizeof(WaveHdr));
        _fill = 0;
        _current = (_current + 1) % BufferCount;
    }

    /** Corta lo que quede por sonar (al pausar). */
    public void Flush()
    {
        waveOutReset(_handle);
        _fill = 0;
    }

    public void Dispose()
    {
        if (_handle == IntPtr.Zero) return;
        waveOutReset(_handle);
        for (var i = 0; i < BufferCount; i++)
            if ((_headers[i].Flags & 2) != 0) waveOutUnprepareHeader(_handle, &_headers[i], sizeof(WaveHdr));
        waveOutClose(_handle);
        _handle = IntPtr.Zero;
        NativeMemory.Free(_headers);
        NativeMemory.Free(_data);
    }
}
