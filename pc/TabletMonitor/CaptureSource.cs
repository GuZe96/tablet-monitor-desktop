using Vortice.Direct3D11;

namespace TabletMonitor;

/// <summary>Monitor → Capture → Encoder, creati quando un tablet si collega.</summary>
public sealed class CaptureSource(Func<Hello, MonitorInfo> pickMonitor, int bitrate, int maxFps = 60, bool software = false) : IFrameSource
{
    ID3D11Device? _device;
    Capture? _capture;
    Encoder? _encoder;
    Timer? _watch;
    BitrateControl? _rate;
    int _frames;
    long _bytes, _encodeUs;

    /// <summary>Il monitor che si sta trasmettendo; null senza tablet.</summary>
    public string? MonitorName { get; private set; }

    public event Action<byte[], long, bool>? Encoded;
    public event Action? Lost;

    public StreamConfig Start(Hello hello)
    {
        var monitor = pickMonitor(hello);
        MonitorName = monitor.Name;
        var (width, height) = H264.FitSize(monitor.Width, monitor.Height, hello.Width, hello.Height);
        int fps = Math.Clamp(hello.Fps, 1, maxFps);
        _device = Monitors.CreateDevice(monitor);
        _encoder = new Encoder(_device, width, height, fps, bitrate, software);
        _rate = new BitrateControl(bitrate);
        _encoder.Encoded += (data, us, key) =>
        {
            Interlocked.Increment(ref _frames);
            Interlocked.Add(ref _bytes, data.Length);
            Interlocked.Add(ref _encodeUs, Capture.NowUs() - us);
            Encoded?.Invoke(data, us, key);
        };
        _capture = new Capture(monitor, _device, fps);
        _capture.Frame += _encoder.Encode;
        _capture.Lost += () => Lost?.Invoke();
        // Windows.Graphics.Capture non avvisa se il monitor viene staccato dal desktop: si controlla a parte
        _watch = new Timer(_ =>
        {
            Apply(_rate?.Tick(Environment.TickCount64));
            try
            {
                var now = Monitors.List().Find(m => m.Name == monitor.Name);
                if (now == null || (now.Handle, now.Width, now.Height) != (monitor.Handle, monitor.Width, monitor.Height))
                    Lost?.Invoke();
            }
            // durante un cambio di monitor l'elenco può fallire: un'eccezione qui chiuderebbe il programma
            catch (Exception e) { Console.WriteLine($"Controllo del monitor: {e.Message}"); }
        }, null, 1000, 1000);
        Console.WriteLine($"{monitor.Name} {monitor.Width}x{monitor.Height} -> {width}x{height}@{fps}, {_encoder.Name}");
        return new StreamConfig(width, height, fps);
    }

    public void RequestKeyframe() => _encoder?.RequestKeyframe();

    public void Refresh() => _capture?.Refresh();

    public void Congested() => Apply(_rate?.Congested(Environment.TickCount64));

    void Apply(int? changed)
    {
        if (changed is not { } value) return;
        _encoder?.SetBitrate(value);
        Console.WriteLine($"Bitrate a {value / 1e6:F1} Mbit/s");
    }

    public void Stop()
    {
        MonitorName = null;
        _watch?.Dispose();
        _capture?.Dispose();
        _encoder?.Dispose();
        _device?.Dispose();
        _capture = null;
        _encoder = null;
        _device = null;
    }

    /// <summary>Statistiche dall'ultima chiamata; null se non è uscito nulla.</summary>
    public string? Stats(double seconds)
    {
        int frames = Interlocked.Exchange(ref _frames, 0);
        long bytes = Interlocked.Exchange(ref _bytes, 0), us = Interlocked.Exchange(ref _encodeUs, 0);
        return frames == 0 ? null
            : $"{frames / seconds:F0} fps, cattura->encode {us / 1000.0 / frames:F1} ms, {bytes * 8 / seconds / 1e6:F1} Mbit/s";
    }
}
