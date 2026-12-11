using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;
using NAudio.Wave;

namespace Cueflow.Audio;

/// <summary>
/// Captures the audio of one process (and its child processes) only: Windows 10 2004+ application
/// loopback ("VAD\Process_Loopback"). Delivers 48 kHz stereo float on a capture thread.
/// </summary>
internal sealed class ProcessLoopbackCapture : IDisposable
{
    public static readonly WaveFormat Format = WaveFormat.CreateIeeeFloatWaveFormat(48000, 2);

    private readonly AudioClient _client;
    private readonly AudioCaptureClient _capture;
    private readonly Thread _thread;
    private volatile bool _stop;

    /// <summary>Interleaved float samples (count = frames × 2). The buffer is reused; copy what you keep.</summary>
    public event Action<float[], int>? Data;

    public int ProcessId { get; }

    private ProcessLoopbackCapture(int pid, IAudioClient raw)
    {
        ProcessId = pid;
        _client = new AudioClient(raw);
        const AudioClientStreamFlags flags = AudioClientStreamFlags.Loopback
            | (AudioClientStreamFlags)0x80000000   // AUTOCONVERTPCM
            | (AudioClientStreamFlags)0x08000000;  // SRC_DEFAULT_QUALITY
        _client.Initialize(AudioClientShareMode.Shared, flags, 200 * 10000, 0, Format, Guid.Empty);
        _capture = _client.AudioCaptureClient;
        _thread = new Thread(Loop) { IsBackground = true, Name = $"Cueflow process capture {pid}", Priority = ThreadPriority.AboveNormal };
    }

    public static async Task<ProcessLoopbackCapture> CreateAsync(int processId, bool includeTree = true)
    {
        var raw = await ActivateAsync(processId, includeTree);
        return new ProcessLoopbackCapture(processId, raw);
    }

    public void Start()
    {
        _client.Start();
        _thread.Start();
    }

    private void Loop()
    {
        var buffer = new float[48000];
        while (!_stop)
        {
            Thread.Sleep(5);
            try
            {
                int packet;
                while (!_stop && (packet = _capture.GetNextPacketSize()) > 0)
                {
                    var ptr = _capture.GetBuffer(out int frames, out var bufferFlags);
                    int count = frames * 2;
                    if (buffer.Length < count) buffer = new float[count];
                    if ((bufferFlags & AudioClientBufferFlags.Silent) != 0) Array.Clear(buffer, 0, count);
                    else Marshal.Copy(ptr, buffer, 0, count);
                    _capture.ReleaseBuffer(frames);
                    Data?.Invoke(buffer, count);
                }
            }
            catch (COMException) { if (!_stop) Thread.Sleep(50); }
        }
    }

    public void Dispose()
    {
        _stop = true;
        if (_thread.IsAlive) _thread.Join(500);
        try { _client.Stop(); } catch { }
        _client.Dispose();
    }

    // ---------- activation ----------

    [DllImport("Mmdevapi.dll", ExactSpelling = true, PreserveSig = false)]
    private static extern void ActivateAudioInterfaceAsync(
        [MarshalAs(UnmanagedType.LPWStr)] string deviceInterfacePath,
        [MarshalAs(UnmanagedType.LPStruct)] Guid riid,
        IntPtr activationParams,
        IActivateAudioInterfaceCompletionHandler completionHandler,
        out IActivateAudioInterfaceAsyncOperation activationOperation);

    [ComImport, Guid("41D949AB-9862-444A-80F6-C261334DA5EB"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IActivateAudioInterfaceCompletionHandler
    {
        void ActivateCompleted(IActivateAudioInterfaceAsyncOperation activateOperation);
    }

    [ComImport, Guid("72A22D78-CDE4-431D-B8CC-843A71199B6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IActivateAudioInterfaceAsyncOperation
    {
        void GetActivateResult(out int activateResult, [MarshalAs(UnmanagedType.IUnknown)] out object activatedInterface);
    }

    [ComImport, Guid("94ea2b94-e9cc-49e0-c0ff-ee64ca8f5b90"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAgileObject { }

    [ComVisible(true)]
    private sealed class Completion : IActivateAudioInterfaceCompletionHandler, IAgileObject
    {
        public readonly TaskCompletionSource<IAudioClient> Result = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public void ActivateCompleted(IActivateAudioInterfaceAsyncOperation op)
        {
            try
            {
                op.GetActivateResult(out int hr, out object iface);
                if (hr < 0) Result.TrySetException(Marshal.GetExceptionForHR(hr) ?? new COMException("Activation failed", hr));
                else Result.TrySetResult((IAudioClient)iface);
            }
            catch (Exception ex) { Result.TrySetException(ex); }
        }
    }

    private static async Task<IAudioClient> ActivateAsync(int pid, bool includeTree)
    {
        // AUDIOCLIENT_ACTIVATION_PARAMS { type = PROCESS_LOOPBACK, { pid, mode } } inside a VT_BLOB PROPVARIANT.
        var paramsPtr = Marshal.AllocHGlobal(12);
        var propVariant = Marshal.AllocHGlobal(24);
        try
        {
            Marshal.WriteInt32(paramsPtr, 0, 1);                       // AUDIOCLIENT_ACTIVATION_TYPE_PROCESS_LOOPBACK
            Marshal.WriteInt32(paramsPtr, 4, pid);
            Marshal.WriteInt32(paramsPtr, 8, includeTree ? 0 : 1);     // INCLUDE / EXCLUDE target process tree
            for (int i = 0; i < 24; i += 4) Marshal.WriteInt32(propVariant, i, 0);
            Marshal.WriteInt16(propVariant, 0, 65);                     // VT_BLOB
            Marshal.WriteInt32(propVariant, 8, 12);                     // blob.cbSize
            Marshal.WriteIntPtr(propVariant, IntPtr.Size == 8 ? 16 : 12, paramsPtr);

            var done = new Completion();
            ActivateAudioInterfaceAsync("VAD\\Process_Loopback", typeof(IAudioClient).GUID, propVariant, done, out var op);
            var client = await done.Result.Task.WaitAsync(TimeSpan.FromSeconds(5));
            GC.KeepAlive(op);
            return client;
        }
        finally
        {
            Marshal.FreeHGlobal(propVariant);
            Marshal.FreeHGlobal(paramsPtr);
        }
    }
}
