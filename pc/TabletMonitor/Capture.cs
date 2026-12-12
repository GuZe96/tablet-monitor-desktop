using System.Diagnostics;
using System.Runtime.InteropServices;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Windows.Graphics;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX;
using Windows.Graphics.DirectX.Direct3D11;
using WinRT;

namespace TabletMonitor;

public record MonitorInfo(string Name, int X, int Y, int Width, int Height, IntPtr Handle, string Adapter, long AdapterLuid);

public static class Monitors
{
    public static List<MonitorInfo> List()
    {
        var result = new List<MonitorInfo>();
        using var factory = DXGI.CreateDXGIFactory1<IDXGIFactory1>();
        for (uint a = 0; factory.EnumAdapters1(a, out var adapter).Success; a++)
            using (adapter)
                for (uint o = 0; adapter.EnumOutputs(o, out var output).Success; o++)
                    using (output)
                    {
                        var d = output.Description;
                        var r = d.DesktopCoordinates;
                        result.Add(new MonitorInfo(d.DeviceName, r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top,
                            d.Monitor, adapter.Description1.Description, adapter.Description1.Luid));
                    }
        return result;
    }

    /// <summary>Device D3D11 sull'adattatore che pilota il monitor.</summary>
    public static ID3D11Device CreateDevice(MonitorInfo monitor)
    {
        using var factory = DXGI.CreateDXGIFactory1<IDXGIFactory1>();
        for (uint a = 0; factory.EnumAdapters1(a, out var adapter).Success; a++)
            using (adapter)
            {
                if ((long)adapter.Description1.Luid != monitor.AdapterLuid) continue;
                D3D11.D3D11CreateDevice(adapter, DriverType.Unknown,
                    DeviceCreationFlags.BgraSupport | DeviceCreationFlags.VideoSupport,
                    [FeatureLevel.Level_11_1, FeatureLevel.Level_11_0], out ID3D11Device? device).CheckError();
                using var mt = device!.QueryInterface<ID3D11Multithread>();
                mt.SetMultithreadProtected(true); // cattura, conversione ed encoder usano thread diversi
                return device;
            }
        throw new InvalidOperationException($"Adattatore di {monitor.Name} non trovato");
    }
}

/// <summary>
/// Cattura un monitor con Windows.Graphics.Capture, puntatore incluso, al massimo a <c>fps</c>.
/// L'ultima immagine non va mai persa: se arriva troppo presto viene consegnata alla scadenza.
/// </summary>
public sealed class Capture : IDisposable
{
    readonly ID3D11Device _device;
    readonly IDirect3DDevice _winrtDevice;
    readonly long _interval;
    readonly object _lock = new();
    readonly AutoResetEvent _arrived = new(false);
    readonly Thread _pacer;
    ID3D11Texture2D? _latest;
    long _latestUs;
    Direct3D11CaptureFramePool? _pool;
    GraphicsCaptureSession? _session;
    readonly MonitorInfo _monitor;
    SizeInt32 _size;
    int _generation;
    volatile bool _lost, _disposed;

    public event Action<ID3D11Texture2D, long>? Frame;

    /// <summary>Monitor scollegato o risoluzione cambiata: la cattura va ricreata.</summary>
    public event Action? Lost;

    public static long NowUs() => Stopwatch.GetTimestamp() / (Stopwatch.Frequency / 1_000_000);

    public Capture(MonitorInfo monitor, ID3D11Device device, int fps)
    {
        _device = device;
        _monitor = monitor;
        _interval = 1_000_000 / fps - 1000; // 1 ms di tolleranza sul jitter della sorgente
        using var dxgi = device.QueryInterface<IDXGIDevice>();
        Marshal.ThrowExceptionForHR(CreateDirect3D11DeviceFromDXGIDevice(dxgi.NativePointer, out var ptr));
        _winrtDevice = MarshalInterface<IDirect3DDevice>.FromAbi(ptr);
        Marshal.Release(ptr);
        timeBeginPeriod(1);
        Start(monitor);
        _pacer = new Thread(Pace) { IsBackground = true, Priority = ThreadPriority.AboveNormal };
        _pacer.Start();
    }

    void Start(MonitorInfo monitor)
    {
        var interop = GraphicsCaptureItem.As<IGraphicsCaptureItemInterop>();
        var itemIid = new Guid("79C3F95B-31F7-4EC2-A464-632EF5D30760");
        var ptr = interop.CreateForMonitor(monitor.Handle, itemIid);
        var item = GraphicsCaptureItem.FromAbi(ptr);
        Marshal.Release(ptr);

        _size = item.Size;
        _pool = Direct3D11CaptureFramePool.CreateFreeThreaded(_winrtDevice, DirectXPixelFormat.B8G8R8A8UIntNormalized, 2, _size);
        int generation = ++_generation;
        _pool.FrameArrived += (pool, _) => OnFrame(pool, generation);
        item.Closed += (_, _) => { _lost = true; _arrived.Set(); };
        _session = _pool.CreateCaptureSession(item);
        _session.IsCursorCaptureEnabled = true;
        try { _session.IsBorderRequired = false; }
        catch (Exception e) { Console.WriteLine($"Bordo di cattura non disattivabile: {e.Message}"); }
        _session.StartCapture();
    }

    void OnFrame(Direct3D11CaptureFramePool pool, int generation)
    {
        lock (_lock)
        {
            if (_disposed || generation != _generation) return;
            using var frame = pool.TryGetNextFrame();
            if (frame == null) return;
            if (frame.ContentSize.Width != _size.Width || frame.ContentSize.Height != _size.Height)
            {
                _lost = true;
                _arrived.Set();
                return;
            }
            var iid = typeof(ID3D11Texture2D).GUID;
            using var texture = new ID3D11Texture2D(frame.Surface.As<IDirect3DDxgiInterfaceAccess>().GetInterface(iid));
            var desc = texture.Description;
            if (_latest == null || _latest.Description.Width != desc.Width || _latest.Description.Height != desc.Height)
            {
                _latest?.Dispose();
                desc.BindFlags = BindFlags.ShaderResource | BindFlags.RenderTarget;
                desc.MiscFlags = ResourceOptionFlags.None;
                _latest = _device.CreateTexture2D(desc);
            }
            _device.ImmediateContext.CopyResource(_latest, texture);
            _latestUs = NowUs();
        }
        _arrived.Set();
    }

    void Pace()
    {
        long last = 0;
        while (!_disposed)
        {
            _arrived.WaitOne();
            if (_disposed) break;
            if (_lost)
            {
                Task.Run(() => Lost?.Invoke()); // chi ascolta chiude la cattura: non sul nostro thread
                break;
            }
            long wait = last + _interval - NowUs();
            if (wait > 0) Thread.Sleep((int)(wait / 1000) + 1);
            lock (_lock)
            {
                if (_disposed || _latest == null) continue;
                last = NowUs();
                try { Frame?.Invoke(_latest, _latestUs); }
                catch (Exception e) { Console.WriteLine($"Errore di codifica: {e.Message}"); }
            }
        }
    }

    /// <summary>
    /// Ricomincia la cattura per avere un'immagine nuova: quando il cursore lascia il monitor non ne arriva
    /// una da sola, e sul tablet resterebbe la freccia.
    /// </summary>
    public void Refresh()
    {
        lock (_lock)
        {
            if (_disposed || _lost) return;
            Stop();
            try { Start(_monitor); }
            catch (Exception e) // monitor sparito nel frattempo: si ricrea tutto
            {
                Console.WriteLine($"Cattura non riavviata: {e.Message}");
                _lost = true;
                _arrived.Set();
            }
        }
    }

    void Stop()
    {
        _session?.Dispose();
        _pool?.Dispose();
        _session = null;
        _pool = null;
    }

    public void Dispose()
    {
        lock (_lock) { _disposed = true; Stop(); }
        _arrived.Set();
        _pacer.Join(2000);
        _latest?.Dispose();
        timeEndPeriod(1);
    }

    [ComImport, Guid("3628E81B-3CAC-4C60-B7F4-23CE0E0C3356"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IGraphicsCaptureItemInterop
    {
        IntPtr CreateForWindow(IntPtr window, in Guid iid);
        IntPtr CreateForMonitor(IntPtr monitor, in Guid iid);
    }

    [ComImport, Guid("A9B3D012-3DF2-4EE3-B8D1-8695F457D3C1"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDirect3DDxgiInterfaceAccess
    {
        IntPtr GetInterface(in Guid iid);
    }

    [DllImport("d3d11.dll")] static extern int CreateDirect3D11DeviceFromDXGIDevice(IntPtr dxgiDevice, out IntPtr graphicsDevice);
    [DllImport("winmm.dll")] static extern int timeBeginPeriod(int ms);
    [DllImport("winmm.dll")] static extern int timeEndPeriod(int ms);
}
