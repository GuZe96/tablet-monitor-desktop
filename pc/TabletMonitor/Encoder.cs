using System.Runtime.InteropServices;
using SharpGen.Runtime;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.MediaFoundation;

namespace TabletMonitor;

/// <summary>
/// BGRA texture → NV12 (with scaling) → H.264 with Media Foundation: hardware encoder,
/// or the Windows software one if there is no hardware.
/// </summary>
public sealed class Encoder : IDisposable
{
    const int RingSize = 6;
    const int StreamChange = unchecked((int)0xC00D6D61); // MF_E_TRANSFORM_STREAM_CHANGE
    const int NeedMoreInput = unchecked((int)0xC00D6D72); // MF_E_TRANSFORM_NEED_MORE_INPUT

    readonly ID3D11Device _device;
    readonly ID3D11VideoDevice _videoDevice;
    readonly ID3D11VideoContext _videoContext;
    readonly int _width, _height, _fps;
    readonly ID3D11Texture2D[] _ring = new ID3D11Texture2D[RingSize];
    readonly object _lock = new();

    ID3D11VideoProcessorEnumerator? _enumerator;
    ID3D11VideoProcessor? _processor;
    ID3D11VideoProcessorOutputView[] _outputs = [];
    (uint, uint) _inputSize;

    IMFDXGIDeviceManager? _manager;
    IMFTransform _transform = null!;
    IMFMediaEventGenerator? _events;
    ICodecAPI _codec = null!;
    Thread? _eventThread;                 // hardware only: the software MFT is synchronous
    ID3D11Texture2D? _staging;            // software only: the image must be copied to system memory
    int _outputSize;

    int _next, _needInput, _pending = -1, _last = -1;
    long _pendingUs, _lastSubmittedUs;
    bool _forceKey, _disposed;
    byte[] _sequenceHeader = [];

    public string Name { get; private set; } = "";
    /// <summary>It gave up by itself (for example the graphics driver restarted): it must be recreated.</summary>
    public bool Stopped { get; private set; }

    /// <summary>(Annex B access unit, timestamp µs, keyframe)</summary>
    public event Action<byte[], long, bool>? Encoded;

    public Encoder(ID3D11Device device, int width, int height, int fps, int bitrate, bool software = false)
    {
        _device = device;
        _width = width;
        _height = height;
        _fps = fps;
        _videoDevice = device.QueryInterface<ID3D11VideoDevice>();
        _videoContext = device.ImmediateContext.QueryInterface<ID3D11VideoContext>();
        try
        {
            for (int i = 0; i < RingSize; i++)
                _ring[i] = device.CreateTexture2D(new Texture2DDescription(Format.NV12, (uint)width, (uint)height, 1, 1, BindFlags.RenderTarget));
            if (!software)
            {
                try { CreateHardware(bitrate); }
                catch (Exception e) { Console.WriteLine($"{e.Message} Switching to the software encoder."); }
            }
            if (_transform == null) CreateSoftware(bitrate);
            _transform!.ProcessMessage(TMessageType.MessageNotifyBeginStreaming, UIntPtr.Zero);
            _transform.ProcessMessage(TMessageType.MessageNotifyStartOfStream, UIntPtr.Zero);
            _eventThread?.Start();
        }
        catch
        {
            Release(); // the tablet tries again every few seconds: the memory would only grow
            throw;
        }
    }

    void CreateHardware(int bitrate)
    {
        var input = new RegisterTypeInfo { GuidMajorType = MediaTypeGuids.Video, GuidSubtype = VideoFormatGuids.NV12 };
        var output = new RegisterTypeInfo { GuidMajorType = MediaTypeGuids.Video, GuidSubtype = VideoFormatGuids.H264 };
        const uint Hardware = 0x04, SortAndFilter = 0x40;
        using var activates = MediaFactory.MFTEnumEx(TransformCategoryGuids.VideoEncoder, Hardware | SortAndFilter, input, output);
        _manager = MediaFactory.MFCreateDXGIDeviceManager();
        _manager.ResetDevice(_device).CheckError();

        var errors = new List<string>();
        foreach (var activate in activates)
        {
            string name = activate.GetString(TransformAttributeKeys.MftFriendlyNameAttribute);
            IMFTransform? transform = null;
            try
            {
                transform = activate.ActivateObject<IMFTransform>();
                transform.Attributes.Set(TransformAttributeKeys.TransformAsyncUnlock, 1u).CheckError();
                // fails for the encoder of a GPU other than the device's
                transform.ProcessMessage(TMessageType.MessageSetD3DManager, (UIntPtr)(nuint)_manager.NativePointer);
                Configure(transform, bitrate);
                _transform = transform;
                Name = name;
                break;
            }
            catch (Exception e)
            {
                errors.Add($"{name}: {e.Message}");
                transform?.Dispose();
            }
        }
        if (_transform == null)
            throw new InvalidOperationException("No usable hardware H.264 encoder. " + string.Join(" | ", errors));

        _events = _transform.QueryInterface<IMFMediaEventGenerator>();
        _eventThread = new Thread(Events) { IsBackground = true, Priority = ThreadPriority.AboveNormal };
    }

    void CreateSoftware(int bitrate)
    {
        var input = new RegisterTypeInfo { GuidMajorType = MediaTypeGuids.Video, GuidSubtype = VideoFormatGuids.NV12 };
        var output = new RegisterTypeInfo { GuidMajorType = MediaTypeGuids.Video, GuidSubtype = VideoFormatGuids.H264 };
        const uint Synchronous = 0x01, SortAndFilter = 0x40;
        using var activates = MediaFactory.MFTEnumEx(TransformCategoryGuids.VideoEncoder, Synchronous | SortAndFilter, input, output);
        var activate = activates.FirstOrDefault() ?? throw new InvalidOperationException("No software H.264 encoder");
        Name = activate.GetString(TransformAttributeKeys.MftFriendlyNameAttribute) + " (software)";
        _transform = activate.ActivateObject<IMFTransform>();
        Configure(_transform, bitrate);
        _outputSize = (int)_transform.GetOutputStreamInfo(0).Size;
        var desc = _ring[0].Description;
        desc.Usage = ResourceUsage.Staging;
        desc.BindFlags = BindFlags.None;
        desc.CPUAccessFlags = CpuAccessFlags.Read;
        _staging = _device.CreateTexture2D(desc);
    }

    void Configure(IMFTransform transform, int bitrate)
    {
        _codec = (ICodecAPI)Marshal.GetObjectForIUnknown(transform.NativePointer);
        Set(CodecApi.RateControlMode, 0u); // CBR
        Set(CodecApi.MeanBitRate, (uint)bitrate);
        Set(CodecApi.LowLatency, true);
        Set(CodecApi.BPictureCount, 0u);
        Set(CodecApi.GopSize, (uint)(_fps * 60)); // keyframes only when needed
        using (var type = OutputType(bitrate)) transform.SetOutputType(0, type, 0);
        using (var type = VideoType(VideoFormatGuids.NV12)) transform.SetInputType(0, type, 0);
    }

    public void SetBitrate(int bitrate)
    {
        lock (_lock)
            if (!_disposed) Set(CodecApi.MeanBitRate, (uint)bitrate);
    }

    IMFMediaType VideoType(Guid subtype)
    {
        var type = MediaFactory.MFCreateMediaType();
        type.Set(MediaTypeAttributeKeys.MajorType, MediaTypeGuids.Video);
        type.Set(MediaTypeAttributeKeys.Subtype, subtype);
        type.Set(MediaTypeAttributeKeys.FrameSize, ((ulong)_width << 32) | (uint)_height);
        type.Set(MediaTypeAttributeKeys.FrameRate, ((ulong)_fps << 32) | 1u);
        type.Set(MediaTypeAttributeKeys.InterlaceMode, 2u); // progressive
        return type;
    }

    IMFMediaType OutputType(int bitrate)
    {
        var type = VideoType(VideoFormatGuids.H264);
        type.Set(MediaTypeAttributeKeys.AvgBitrate, (uint)bitrate);
        type.Set(MediaTypeAttributeKeys.Mpeg2Profile, 100u); // High
        return type;
    }

    void Set(Guid api, object value)
    {
        int hr = _codec.SetValue(api, ref value);
        if (hr < 0) Console.WriteLine($"Encoder option {api} not accepted (0x{hr:X8})");
    }

    public void Encode(ID3D11Texture2D bgra, long timestampUs)
    {
        lock (_lock)
        {
            if (_disposed) return;
            int i = _next = (_next + 1) % RingSize;
            Convert(bgra, i);
            _pending = i;
            _pendingUs = timestampUs;
            Feed();
        }
    }

    /// <summary>The next frame will be a keyframe; on a still screen the last image is re-encoded at once.</summary>
    public void RequestKeyframe()
    {
        lock (_lock)
        {
            if (_disposed) return;
            _forceKey = true;
            if (_pending < 0 && _last >= 0)
            {
                _pending = _last;
                _pendingUs = Capture.NowUs();
            }
            Feed();
        }
    }

    // call with _lock held
    void Feed()
    {
        if (_pending < 0 || (_staging == null && _needInput == 0)) return;
        if (_forceKey)
        {
            Set(CodecApi.ForceKeyFrame, 1u);
            _forceKey = false;
        }
        using var buffer = _staging == null
            ? MediaFactory.MFCreateDXGISurfaceBuffer(typeof(ID3D11Texture2D).GUID, _ring[_pending], 0, false)
            : CopyToMemory(_ring[_pending]);
        using var sample = MediaFactory.MFCreateSample();
        sample.AddBuffer(buffer);
        _lastSubmittedUs = Math.Max(_pendingUs, _lastSubmittedUs + 1);
        sample.SampleTime = _lastSubmittedUs * 10;
        sample.SampleDuration = 10_000_000 / _fps;
        _transform.ProcessInput(0, sample, 0);
        _last = _pending;
        _pending = -1;
        if (_staging == null) _needInput--;
        else Drain();
    }

    IMFMediaBuffer CopyToMemory(ID3D11Texture2D nv12)
    {
        var context = _device.ImmediateContext;
        context.CopyResource(_staging!, nv12);
        var mapped = context.Map(_staging!, 0, MapMode.Read);
        int length = _width * _height * 3 / 2;
        var buffer = MediaFactory.MFCreateMemoryBuffer(length);
        buffer.Lock(out IntPtr target, out _, out _);
        // NV12: the chroma rows follow the luma rows, with the same stride
        for (int y = 0; y < _height * 3 / 2; y++)
            unsafe
            {
                Buffer.MemoryCopy((byte*)mapped.DataPointer + y * mapped.RowPitch, (byte*)target + y * _width, _width, _width);
            }
        buffer.Unlock();
        buffer.CurrentLength = length;
        context.Unmap(_staging!, 0);
        return buffer;
    }

    // synchronous MFT: collect the output right after every input
    void Drain()
    {
        var frames = new List<(byte[], long, bool)>();
        while (true)
        {
            using var buffer = MediaFactory.MFCreateMemoryBuffer(_outputSize);
            var sample = MediaFactory.MFCreateSample();
            sample.AddBuffer(buffer);
            var data = new OutputDataBuffer { StreamID = 0, Sample = sample };
            var result = _transform.ProcessOutput(ProcessOutputFlags.None, 1, ref data, out _);
            if (result.Code == NeedMoreInput) { sample.Dispose(); break; }
            if (result.Code == StreamChange) { sample.Dispose(); AcceptNewType(); continue; }
            result.CheckError();
            frames.Add(Read(sample));
            sample.Dispose();
        }
        // after the loop: the listener may ask for a keyframe and re-enter here
        foreach (var (bytes, us, key) in frames) Encoded?.Invoke(bytes, us, key);
    }

    void AcceptNewType()
    {
        using var type = _transform.GetOutputAvailableType(0, 0);
        _transform.SetOutputType(0, type, 0);
    }

    void Convert(ID3D11Texture2D source, int target)
    {
        var desc = source.Description;
        if (_inputSize != (desc.Width, desc.Height)) CreateProcessor(desc.Width, desc.Height);
        using var view = _videoDevice.CreateVideoProcessorInputView(source, _enumerator!, new VideoProcessorInputViewDescription
        {
            ViewDimension = VideoProcessorInputViewDimension.Texture2D,
        });
        var stream = new VideoProcessorStream { Enable = true, InputSurface = view };
        _videoContext.VideoProcessorBlt(_processor!, _outputs[target], 0, 1, [stream]).CheckError();
    }

    void CreateProcessor(uint width, uint height)
    {
        DisposeProcessor();
        _inputSize = (width, height);
        _enumerator = _videoDevice.CreateVideoProcessorEnumerator(new VideoProcessorContentDescription
        {
            InputFrameFormat = VideoFrameFormat.Progressive,
            InputWidth = width, InputHeight = height,
            OutputWidth = (uint)_width, OutputHeight = (uint)_height,
            Usage = VideoUsage.PlaybackNormal,
        });
        _processor = _videoDevice.CreateVideoProcessor(_enumerator, 0);
        // full range RGB input, BT.709 limited output (what the decoder expects)
        _videoContext.VideoProcessorSetStreamColorSpace(_processor, 0, new VideoProcessorColorSpace());
        _videoContext.VideoProcessorSetOutputColorSpace(_processor, new VideoProcessorColorSpace { YCbCr_Matrix = 1, Nominal_Range = 1 });
        _outputs = _ring.Select(t => _videoDevice.CreateVideoProcessorOutputView(t, _enumerator, new VideoProcessorOutputViewDescription
        {
            ViewDimension = VideoProcessorOutputViewDimension.Texture2D,
        })).ToArray();
    }

    void Events()
    {
        try
        {
            while (true)
            {
                using var e = _events!.GetEvent(0);
                switch (e.EventType)
                {
                    case MediaEventTypes.TransformNeedInput:
                        lock (_lock) { _needInput++; Feed(); }
                        break;
                    case MediaEventTypes.TransformHaveOutput:
                        Output();
                        break;
                    case MediaEventTypes.TransformDrainComplete:
                        return;
                }
            }
        }
        catch (Exception e)
        {
            if (_disposed) return;
            Stopped = true;
            Console.WriteLine($"Encoder stopped: {e.Message}");
        }
    }

    void Output()
    {
        var data = new OutputDataBuffer { StreamID = 0 };
        var result = _transform.ProcessOutput(ProcessOutputFlags.None, 1, ref data, out _);
        if (result.Code == StreamChange)
        {
            AcceptNewType();
            return;
        }
        result.CheckError();
        using var sample = data.Sample!;
        var (bytes, us, key) = Read(sample);
        Encoded?.Invoke(bytes, us, key);
    }

    (byte[], long, bool) Read(IMFSample sample)
    {
        using var buffer = sample.ConvertToContiguousBuffer();
        buffer.Lock(out IntPtr ptr, out _, out int length);
        var bytes = new byte[length];
        Marshal.Copy(ptr, bytes, 0, length);
        buffer.Unlock();

        bool key = sample.GetUInt32(SampleAttributeKeys.CleanPoint) is var clean && clean != 0;
        if (key && H264.ParameterSets(bytes).Length == 0)
        {
            if (_sequenceHeader.Length == 0)
            {
                using var type = _transform.GetOutputCurrentType(0);
                _sequenceHeader = type.GetBlob(MediaTypeAttributeKeys.MpegSequenceHeader);
            }
            bytes = [.. _sequenceHeader, .. bytes];
        }
        return (bytes, sample.SampleTime / 10, key);
    }

    void DisposeProcessor()
    {
        foreach (var view in _outputs) view.Dispose();
        _outputs = [];
        _processor?.Dispose();
        _enumerator?.Dispose();
    }

    public void Dispose()
    {
        lock (_lock) _disposed = true;
        try
        {
            _transform.ProcessMessage(TMessageType.MessageNotifyEndOfStream, UIntPtr.Zero);
            _transform.ProcessMessage(TMessageType.MessageCommandDrain, UIntPtr.Zero);
        }
        catch (SharpGenException) { } // an encoder that died by itself refuses: the memory must be released anyway
        _eventThread?.Join(1000);
        Release();
    }

    void Release()
    {
        _events?.Dispose();
        if (_codec != null) Marshal.ReleaseComObject(_codec); // otherwise it keeps the whole encoder alive until a garbage collection
        _transform?.Dispose();
        _manager?.Dispose();
        _staging?.Dispose();
        DisposeProcessor();
        foreach (var texture in _ring) texture?.Dispose();
        _videoContext.Dispose();
        _videoDevice.Dispose();
    }

    static class CodecApi
    {
        public static readonly Guid RateControlMode = new("1c0608e9-370c-4710-8a58-cb6181c42423");
        public static readonly Guid MeanBitRate = new("f7222374-2144-4815-b550-a37f8e12ee52");
        public static readonly Guid LowLatency = new("9c27891a-ed7a-40e1-88e8-b22727a024ee");
        public static readonly Guid BPictureCount = new("8d390aac-dc5c-4200-b57f-814d04babab2");
        public static readonly Guid GopSize = new("95f31b26-95a4-41aa-9303-246a7fc6eef1");
        public static readonly Guid ForceKeyFrame = new("398c1b98-8353-475a-9ef2-8f265d260345");
    }

    // only the methods up to SetValue: the order is that of the vtable
    [ComImport, Guid("901db4c7-31ce-41a2-85dc-8fa0bf41b8da"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ICodecAPI
    {
        [PreserveSig] int IsSupported(in Guid api);
        [PreserveSig] int IsModifiable(in Guid api);
        [PreserveSig] int GetParameterRange(in Guid api, [MarshalAs(UnmanagedType.Struct)] out object min, [MarshalAs(UnmanagedType.Struct)] out object max, [MarshalAs(UnmanagedType.Struct)] out object step);
        [PreserveSig] int GetParameterValues(in Guid api, out IntPtr values, out uint count);
        [PreserveSig] int GetDefaultValue(in Guid api, [MarshalAs(UnmanagedType.Struct)] out object value);
        [PreserveSig] int GetValue(in Guid api, [MarshalAs(UnmanagedType.Struct)] out object value);
        [PreserveSig] int SetValue(in Guid api, [MarshalAs(UnmanagedType.Struct)] ref object value);
    }
}
