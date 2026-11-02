using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using OpenEngine.Contracts.Audio;

namespace OpenEngine.Audio;

/// <summary>
/// <see cref="IAudioDevice"/> over WASAPI in shared mode: the mixer runs on a dedicated render
/// thread that pulls buffers from the endpoint's event. The whole COM surface is declared by
/// hand — the same choice as the Win32 window and input, so no native build and no package.
/// </summary>
/// <remarks>
/// Shared mode plays float32 at the endpoint's own mix rate; the adapter refuses endpoints that
/// are not float stereo or mono, which on a desktop is practically never. Creation fails
/// gracefully through <c>TryCreate</c> when there is no usable endpoint (a CI runner, a
/// muted session): audio is optional, the game is not.
/// </remarks>
[SupportedOSPlatform("windows")]
public sealed class WasapiAudioDevice : IAudioDevice
{
    private const int StreamFlagsEventCallback = 0x00040000;
    private const int SharedMode = 0;

    private readonly Mixer _mixer;
    private readonly IAudioClient _client;
    private readonly IAudioRenderClient _render;
    private readonly IMMDevice _endpoint;
    private readonly AutoResetEvent _event;
    private readonly Thread _thread;
    private readonly float[] _scratch;
    private readonly uint _bufferFrames;

    private volatile bool _running = true;

    private WasapiAudioDevice(
        Mixer mixer,
        IAudioClient client,
        IAudioRenderClient render,
        IMMDevice endpoint,
        AutoResetEvent renderEvent,
        uint bufferFrames,
        int scratchFrames)
    {
        _mixer = mixer;
        _client = client;
        _render = render;
        _endpoint = endpoint;
        _event = renderEvent;
        _bufferFrames = bufferFrames;
        _scratch = new float[scratchFrames * 2];
        _thread = new Thread(RenderLoop)
        {
            Name = "audio.render",
            IsBackground = true,
            Priority = ThreadPriority.AboveNormal,
        };
    }

    /// <summary>
    /// Creates a device on the default render endpoint; returns false without throwing when
    /// WASAPI cannot deliver one. The overload with <c>error</c> reports why.
    /// </summary>
    /// <param name="device">The device, or null when creation failed.</param>
    /// <returns>Whether a device was created.</returns>
    public static bool TryCreate(out IAudioDevice? device) =>
        TryCreate(out device, out _);

    /// <summary>Same as the two-argument version but reports why creation failed.</summary>
    /// <param name="device">The device, or null when creation failed.</param>
    /// <param name="error">The exception that stopped creation, or null on success.</param>
    /// <returns>Whether a device was created.</returns>
    public static bool TryCreate(out IAudioDevice? device, out Exception? error)
    {
        device = null;
        error = null;
        IAudioClient? client = null;
        IAudioRenderClient? render = null;
        IMMDevice? endpoint = null;
        var renderEvent = new AutoResetEvent(false);
        try
        {
            // The cast goes through the runtime's QueryInterface; the ComImport class does not
            // statically implement our private interface declaration.
            var enumerator = (IMMDeviceEnumerator)(object)new MMDeviceEnumerator();
            enumerator.GetDefaultAudioEndpoint(DataFlowRender, RoleMultimedia, out endpoint);
            endpoint.Activate(ref IidAudioClient, ClsCtxAll, IntPtr.Zero, out client);

            client.GetMixFormat(out var formatPtr);
            try
            {
                var format = Marshal.PtrToStructure<WaveFormatEx>(formatPtr);
                var isFloat = format.FormatTag switch
                {
                    WaveFormatIeeeFloat => true,

                    // Extensible is the desktop norm; the real format lives in SubFormat.
                    WaveFormatExtensible => Marshal.PtrToStructure<Guid>(formatPtr + SubFormatOffset)
                        == IidIeeeFloat,
                    _ => false,
                };
                if (!isFloat
                    || format.BitsPerSample != 32
                    || format.Channels is not (1 or 2))
                {
                    return false;
                }

                // 10 ms of buffer in 100 ns units; shared mode may round it.
                client.Initialize(SharedMode, StreamFlagsEventCallback, 100_000, 0, formatPtr, IntPtr.Zero);
            }
            finally
            {
                Marshal.FreeCoTaskMem(formatPtr);
            }

            client.SetEventHandle(renderEvent.SafeWaitHandle.DangerousGetHandle());
            client.GetBufferSize(out var bufferFrames);
            client.GetService(ref IidAudioRenderClient, out render);

            var mixFormat = GetMixFormat(client);
            var mixer = new Mixer(mixFormat.SamplesPerSec);
            var deviceInstance = new WasapiAudioDevice(
                mixer, client, render, endpoint, renderEvent, bufferFrames, (int)bufferFrames);
            client.Start();
            deviceInstance._thread.Start();
            device = deviceInstance;
            return true;
        }
        catch (Exception exception) when (exception is COMException
            or InvalidCastException
            or EntryPointNotFoundException
            or NotSupportedException)
        {
            error = exception;
            if (render is not null)
            {
                Marshal.ReleaseComObject(render);
            }

            if (client is not null)
            {
                Marshal.ReleaseComObject(client);
            }

            if (endpoint is not null)
            {
                Marshal.ReleaseComObject(endpoint);
            }

            renderEvent.Dispose();
            return false;
        }
    }

    private static WaveFormatEx GetMixFormat(IAudioClient client)
    {
        client.GetMixFormat(out var formatPtr);
        try
        {
            return Marshal.PtrToStructure<WaveFormatEx>(formatPtr);
        }
        finally
        {
            Marshal.FreeCoTaskMem(formatPtr);
        }
    }

    /// <inheritdoc />
    public int SampleRate => _mixer.SampleRate;

    /// <inheritdoc />
    public SoundHandle CreateSound(ReadOnlySpan<float> samples, int channels, int sampleRate) =>
        _mixer.CreateSound(samples, channels, sampleRate);

    /// <inheritdoc />
    public void DestroySound(SoundHandle sound) => _mixer.DestroySound(sound);

    /// <inheritdoc />
    public VoiceHandle Play(SoundHandle sound, in PlayDesc desc) => _mixer.Play(sound, in desc);

    /// <inheritdoc />
    public void Stop(VoiceHandle voice) => _mixer.Stop(voice);

    /// <inheritdoc />
    public void SetPaused(VoiceHandle voice, bool paused) => _mixer.SetPaused(voice, paused);

    /// <inheritdoc />
    public void SetVolume(VoiceHandle voice, float volume) => _mixer.SetVolume(voice, volume);

    /// <inheritdoc />
    public bool IsPlaying(VoiceHandle voice) => _mixer.IsPlaying(voice);

    /// <inheritdoc />
    public void SetBusVolume(AudioBus bus, float volume) => _mixer.SetBusVolume(bus, volume);

    /// <inheritdoc />
    public System.Numerics.Vector2 ListenerPosition
    {
        get => _mixer.ListenerPosition;
        set => _mixer.ListenerPosition = value;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _running = false;
        _event.Set();
        _thread.Join(500);
        _client.Stop();
        Marshal.ReleaseComObject(_render);
        Marshal.ReleaseComObject(_client);
        Marshal.ReleaseComObject(_endpoint);
        _event.Dispose();
    }

    private void RenderLoop()
    {
        _ = CoInitializeEx(IntPtr.Zero, CoInitMultithreaded);
        while (_running)
        {
            _event.WaitOne();
            if (!_running)
            {
                break;
            }

            _client.GetCurrentPadding(out var padding);
            var available = (int)(_bufferFrames - padding);
            if (available <= 0)
            {
                continue;
            }

            _mixer.Mix(_scratch, available);
            _render.GetBuffer((uint)available, out var data);
            Marshal.Copy(_scratch, 0, data, available * 2);
            _render.ReleaseBuffer((uint)available, 0);
        }
    }

    private const uint ClsCtxAll = 4;
    private const int DataFlowRender = 0;
    private const int RoleMultimedia = 1;
    private const short WaveFormatIeeeFloat = 3;
    private const short WaveFormatExtensible = unchecked((short)0xFFFE);

    // WAVEFORMATEXTENSIBLE = WAVEFORMATEX (18 bytes) + valid bits (2) + channel mask (4), then
    // the SubFormat guid that names the real encoding.
    private const int SubFormatOffset = 24;
    private static readonly Guid IidIeeeFloat = new("00000003-0000-0010-8000-00AA00389B71");

    private const uint CoInitMultithreaded = 0;

    // Not readonly: the COM interfaces take the service ids by ref.
    private static Guid IidAudioClient = new("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2");
    private static Guid IidAudioRenderClient = new("F294ACFC-3146-4483-A7BF-ADDCA7C260E2");

    [StructLayout(LayoutKind.Sequential)]
    private struct WaveFormatEx
    {
        public short FormatTag;
        public short Channels;
        public int SamplesPerSec;
        public int AvgBytesPerSec;
        public short BlockAlign;
        public short BitsPerSample;
        public short ExtraSize;
    }

    [ComImport]
    [Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    private sealed class MMDeviceEnumerator
    {
    }

    [ComImport]
    [Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        [PreserveSig]
        int EnumAudioEndpoints(int dataFlow, int stateMask, out IntPtr devices);

        void GetDefaultAudioEndpoint(int dataFlow, int role, [MarshalAs(UnmanagedType.Interface)] out IMMDevice device);

        void GetDevice(string id, [MarshalAs(UnmanagedType.Interface)] out IMMDevice device);

        void RegisterEndpointNotificationCallback(IntPtr callback);

        void UnregisterEndpointNotificationCallback(IntPtr callback);
    }

    [ComImport]
    [Guid("D666063F-1587-4E43-81F1-B948E807363F")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        void Activate(ref Guid iid, uint classContext, IntPtr activationParameters, [MarshalAs(UnmanagedType.Interface)] out IAudioClient client);

        void OpenPropertyStore(int access, out IntPtr store);

        void GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);

        void GetState(out int state);
    }

    [ComImport]
    [Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioClient
    {
        void Initialize(int shareMode, int streamFlags, long bufferDuration, long periodicity, IntPtr format, IntPtr audioSessionGuid);

        void GetBufferSize(out uint bufferFrames);

        void GetStreamLatency(out long latency);

        void GetCurrentPadding(out uint padding);

        void IsFormatSupported(int shareMode, IntPtr format, out IntPtr closestMatch);

        void GetMixFormat(out IntPtr format);

        void GetDevicePeriod(out long defaultPeriod, out long minimumPeriod);

        void Start();

        void Stop();

        void Reset();

        void SetEventHandle(IntPtr eventHandle);

        void GetService(ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out IAudioRenderClient service);
    }

    [ComImport]
    [Guid("F294ACFC-3146-4483-A7BF-ADDCA7C260E2")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioRenderClient
    {
        void GetBuffer(uint frames, out IntPtr data);

        void ReleaseBuffer(uint frames, int flags);
    }

    [DllImport("ole32.dll")]
    private static extern int CoInitializeEx(IntPtr reserved, uint apartmentType);
}
