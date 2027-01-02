using System.Runtime.InteropServices;
using Windows.Devices.Enumeration;
using Windows.Foundation;
using Windows.Media;
using Windows.Media.Audio;
using Windows.Media.Render;
using Windows.Storage;
using WinRT;

namespace Wamp.Services;

public sealed record AudioDeviceInfo(string Id, string Name);

public sealed class AudioEngine : IDisposable
{
    private const int RingCapacity = 4096; // Power of 2
    private const int RingMask = RingCapacity - 1;

    private static readonly Guid MemoryBufferByteAccessIid =
        new("5B0D3235-4DBA-4D44-865E-8F1D0E4FD04D");

    private readonly float[] _ringBuffer = new float[RingCapacity];
    private readonly object _stateLock = new();
    private int _writeIndex; // Monotonically increasing, masked on access.

    private AudioGraph? _graph;
    private AudioDeviceOutputNode? _outputNode;
    private AudioFrameOutputNode? _frameOutputNode;
    private AudioFileInputNode? _fileNode;

    private int _graphSampleRate = 48000;
    private int _graphChannels = 2;
    private string? _activeDeviceId;
    private int _loadGeneration;
    private double _volume = 0.5;
    private bool _isMuted;
    private volatile bool _isPlaying;
    private volatile bool _visualizerActive = true;
    private bool _disposed;

    public event EventHandler? TrackEnded;
    public event EventHandler<string>? EngineError;

    public int SampleRate => _graphSampleRate;
    public bool IsPlaying => _isPlaying;
    public bool HasLoadedTrack => _fileNode is not null;

    public static async Task<List<AudioDeviceInfo>> GetOutputDevicesAsync()
    {
        var result = new List<AudioDeviceInfo> { new(string.Empty, "System default") };
        try
        {
            var devices = await DeviceInformation.FindAllAsync(DeviceClass.AudioRender);
            foreach (var device in devices)
            {
                if (!string.IsNullOrWhiteSpace(device.Id) && !string.IsNullOrWhiteSpace(device.Name))
                {
                    result.Add(new AudioDeviceInfo(device.Id, device.Name));
                }
            }
        }
        catch
        {
            // Keep just System default when enumeration fails.
        }
        return result;
    }

    public async Task<bool> InitializeAsync(string? deviceId = null)
    {
        ThrowIfDisposed();

        string normalizedId = deviceId ?? string.Empty;
        if (_graph is not null && _activeDeviceId == normalizedId)
            return true;

        var savedTrackPath = _fileNode?.SourceFile?.Path;
        var savedPosition = _fileNode?.Position ?? TimeSpan.Zero;
        bool wasPlaying = _isPlaying;

        DisposeGraph();

        try
        {
            var settings = new AudioGraphSettings(AudioRenderCategory.Media)
            {
                QuantumSizeSelectionMode = QuantumSizeSelectionMode.SystemDefault
            };

            if (!string.IsNullOrEmpty(normalizedId))
            {
                try
                {
                    settings.PrimaryRenderDevice = await DeviceInformation.CreateFromIdAsync(normalizedId);
                }
                catch
                {
                    // Device disconnected; fall back to system default.
                    normalizedId = string.Empty;
                }
            }

            var graphResult = await AudioGraph.CreateAsync(settings);
            if (graphResult.Status != AudioGraphCreationStatus.Success)
            {
                // Retry with system default if specific device failed.
                if (!string.IsNullOrEmpty(normalizedId))
                {
                    settings.PrimaryRenderDevice = null;
                    normalizedId = string.Empty;
                    graphResult = await AudioGraph.CreateAsync(settings);
                }

                if (graphResult.Status != AudioGraphCreationStatus.Success)
                {
                    EngineError?.Invoke(this, $"Audio engine failed to initialize ({graphResult.Status}).");
                    return false;
                }
            }

            _graph = graphResult.Graph;
            _activeDeviceId = normalizedId;

            if (_graph.EncodingProperties is not null)
            {
                _graphSampleRate = (int)_graph.EncodingProperties.SampleRate;
                _graphChannels = (int)Math.Max(1u, _graph.EncodingProperties.ChannelCount);
            }

            var outputResult = await _graph.CreateDeviceOutputNodeAsync();
            if (outputResult.Status != AudioDeviceNodeCreationStatus.Success)
            {
                EngineError?.Invoke(this, $"Could not open audio output device ({outputResult.Status}).");
                DisposeGraph();
                return false;
            }

            _outputNode = outputResult.DeviceOutputNode;
            ApplyGain();

            // Create frame output node stopped by default — only runs while playing AND visualizer is visible.
            // Leaving AudioFrameOutputNode running without draining GetFrame() leaks ~3 MB/sec of native frames.
            _frameOutputNode = _graph.CreateFrameOutputNode();
            _frameOutputNode.Stop();
            _graph.QuantumStarted += OnQuantumStarted;
            _graph.UnrecoverableErrorOccurred += OnUnrecoverableError;

            if (!string.IsNullOrEmpty(savedTrackPath))
            {
                await LoadTrackAsync(savedTrackPath, wasPlaying);
                if (savedPosition > TimeSpan.Zero)
                {
                    Seek(savedPosition);
                }
            }

            return true;
        }
        catch (Exception ex)
        {
            EngineError?.Invoke(this, $"Audio engine error: {ex.Message}");
            DisposeGraph();
            return false;
        }
    }

    public async Task<bool> LoadTrackAsync(string filePath, bool autoPlay)
    {
        ThrowIfDisposed();

        if (_graph is null || _outputNode is null)
        {
            bool ok = await InitializeAsync(_activeDeviceId);
            if (!ok || _graph is null || _outputNode is null)
                return false;
        }

        int generation = Interlocked.Increment(ref _loadGeneration);
        UnloadFileNode();
        Array.Clear(_ringBuffer);

        try
        {
            var storageFile = await StorageFile.GetFileFromPathAsync(filePath);
            var fileResult = await _graph.CreateFileInputNodeAsync(storageFile);
            if (generation != Volatile.Read(ref _loadGeneration))
            {
                // A newer load superseded this one.
                fileResult.FileInputNode?.Dispose();
                return false;
            }

            if (fileResult.Status != AudioFileNodeCreationStatus.Success)
            {
                EngineError?.Invoke(this, $"Cannot play file ({fileResult.Status}).");
                return false;
            }

            var node = fileResult.FileInputNode;
            node.OutgoingGain = 1.0;
            node.AddOutgoingConnection(_outputNode);
            if (_frameOutputNode is not null)
            {
                node.AddOutgoingConnection(_frameOutputNode);
            }

            int capturedGen = generation;
            node.FileCompleted += (_, _) =>
            {
                bool shouldRaise = false;
                lock (_stateLock)
                {
                    if (capturedGen == Volatile.Read(ref _loadGeneration))
                    {
                        _isPlaying = false;
                        StopGraphAndDrain();
                        shouldRaise = true;
                    }
                }
                if (shouldRaise)
                {
                    TrackEnded?.Invoke(this, EventArgs.Empty);
                }
            };

            lock (_stateLock)
            {
                _fileNode = node;
                if (autoPlay)
                {
                    StartPlaybackInternal();
                }
                else
                {
                    node.Stop();
                    _isPlaying = false;
                    StopGraphAndDrain();
                }
            }

            return true;
        }
        catch (Exception ex)
        {
            if (generation == Volatile.Read(ref _loadGeneration))
            {
                EngineError?.Invoke(this, $"Failed to load audio: {ex.Message}");
            }
            return false;
        }
    }

    public void Play()
    {
        lock (_stateLock)
        {
            if (_fileNode is null) return;
            StartPlaybackInternal();
        }
    }

    public void Pause()
    {
        lock (_stateLock)
        {
            if (_fileNode is null) return;
            _fileNode.Stop();
            _isPlaying = false;
            StopGraphAndDrain();
        }
    }

    public void Stop()
    {
        lock (_stateLock)
        {
            if (_fileNode is null) return;
            _fileNode.Stop();
            _fileNode.Seek(TimeSpan.Zero);
            _isPlaying = false;
            StopGraphAndDrain();
            Array.Clear(_ringBuffer);
        }
    }

    public void SetVisualizerActive(bool active)
    {
        lock (_stateLock)
        {
            _visualizerActive = active;

            if (_frameOutputNode is null) return;
            if (active && _isPlaying)
            {
                _frameOutputNode.Start();
            }
            else
            {
                _frameOutputNode.Stop();
                DrainPendingFrame();
            }
        }
    }

    private void StartPlaybackInternal()
    {
        if (_fileNode is null || _graph is null) return;
        _isPlaying = true;
        if (_frameOutputNode is not null)
        {
            if (_visualizerActive) _frameOutputNode.Start();
            else
            {
                _frameOutputNode.Stop();
                DrainPendingFrame();
            }
        }
        _fileNode.Start();
        _graph.Start();
    }

    private void StopGraphAndDrain()
    {
        try { _frameOutputNode?.Stop(); } catch { }
        DrainPendingFrame();
        try { _graph?.Stop(); } catch { }
    }

    private void DrainPendingFrame()
    {
        var frameNode = _frameOutputNode;
        if (frameNode is null) return;
        try
        {
            using AudioFrame frame = frameNode.GetFrame();
        }
        catch { }
    }

    public void Seek(TimeSpan position)
    {
        if (_fileNode is null) return;
        var duration = _fileNode.Duration;
        if (position < TimeSpan.Zero) position = TimeSpan.Zero;
        if (duration > TimeSpan.Zero && position > duration) position = duration;
        _fileNode.Seek(position);
    }

    public void SetVolume(double volume, bool isMuted)
    {
        _volume = Math.Clamp(volume, 0.0, 1.0);
        _isMuted = isMuted;
        ApplyGain();
    }

    public TimeSpan GetPosition() => _fileNode?.Position ?? TimeSpan.Zero;

    public TimeSpan GetDuration() => _fileNode?.Duration ?? TimeSpan.Zero;

    /// <summary>
    /// Copies the most recent PCM mono samples into destination in chronological order.
    /// Zero allocations and lock-free.
    /// </summary>
    public void CopyLatestSamples(Span<float> destination)
    {
        int count = Math.Min(destination.Length, RingCapacity);
        int end = Volatile.Read(ref _writeIndex);
        int start = end - count;

        for (int i = 0; i < count; i++)
        {
            destination[i] = _ringBuffer[(start + i) & RingMask];
        }
    }

    private void ApplyGain()
    {
        if (_outputNode is null) return;
        // Perceptual volume curve; only applied to device output so visualizer stays lively at low volumes.
        _outputNode.OutgoingGain = _isMuted || _volume <= 0.001
            ? 0.0
            : Math.Pow(_volume, 1.8);
    }

    private unsafe void OnQuantumStarted(AudioGraph sender, object args)
    {
        var frameNode = _frameOutputNode;
        if (frameNode is null || !_isPlaying || !_visualizerActive) return;

        try
        {
            using AudioFrame frame = frameNode.GetFrame();
            using AudioBuffer buffer = frame.LockBuffer(AudioBufferAccessMode.Read);
            using IMemoryBufferReference reference = buffer.CreateReference();

            nint thisPtr = ((IWinRTObject)reference).NativeObject.ThisPtr;
            Guid iid = MemoryBufferByteAccessIid;
            if (Marshal.QueryInterface(thisPtr, in iid, out nint byteAccessPtr) != 0 || byteAccessPtr == 0)
                return;

            try
            {
                // IMemoryBufferByteAccess inherits from IUnknown (slots 0..2), GetBuffer is slot 3.
                nint* vtable = *(nint**)byteAccessPtr;
                var getBuffer = (delegate* unmanaged[Stdcall]<nint, byte**, uint*, int>)vtable[3];

                byte* data = null;
                uint capacity = 0;
                if (getBuffer(byteAccessPtr, &data, &capacity) != 0 || data is null || capacity < sizeof(float))
                    return;

                float* samples = (float*)data;
                int totalFloats = (int)(capacity / sizeof(float));
                int channels = _graphChannels;
                int frameCount = totalFloats / channels;
                float invChannels = 1f / channels;

                int idx = _writeIndex;
                for (int f = 0; f < frameCount; f++)
                {
                    float mono = 0f;
                    int offset = f * channels;
                    for (int ch = 0; ch < channels; ch++)
                    {
                        mono += samples[offset + ch];
                    }
                    float sample = mono * invChannels;
                    _ringBuffer[idx & RingMask] = float.IsFinite(sample) ? sample : 0f;
                    idx++;
                }
                Volatile.Write(ref _writeIndex, idx);
            }
            finally
            {
                Marshal.Release(byteAccessPtr);
            }
        }
        catch
        {
            // Never allow transient audio-thread exceptions to tear down playback.
        }
    }

    private void OnUnrecoverableError(AudioGraph sender, AudioGraphUnrecoverableErrorOccurredEventArgs args)
    {
        _isPlaying = false;
        EngineError?.Invoke(this, $"Audio device lost ({args.Error}).");
    }

    private void UnloadFileNode()
    {
        AudioFileInputNode? old;
        lock (_stateLock)
        {
            old = _fileNode;
            _fileNode = null;
        }
        if (old is not null)
        {
            try
            {
                old.Stop();
                old.Dispose();
            }
            catch
            {
                // Ignore disposal errors on stale node.
            }
        }
    }

    private void DisposeGraph()
    {
        Interlocked.Increment(ref _loadGeneration);
        UnloadFileNode();

        AudioGraph? graph;
        AudioFrameOutputNode? frameNode;
        AudioDeviceOutputNode? outputNode;
        lock (_stateLock)
        {
            graph = _graph;
            frameNode = _frameOutputNode;
            outputNode = _outputNode;
            _frameOutputNode = null;
            _outputNode = null;
            _graph = null;
            _isPlaying = false;
        }

        if (graph is not null)
        {
            graph.QuantumStarted -= OnQuantumStarted;
            graph.UnrecoverableErrorOccurred -= OnUnrecoverableError;
            try { graph.Stop(); } catch { }
        }

        try { frameNode?.Dispose(); } catch { }
        try { outputNode?.Dispose(); } catch { }
        try { graph?.Dispose(); } catch { }
    }

    private void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(_disposed, this);

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        DisposeGraph();
    }
}
