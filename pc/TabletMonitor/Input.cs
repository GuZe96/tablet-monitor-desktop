using System.Buffers.Binary;
using System.Drawing;
using System.Runtime.InteropServices;

namespace TabletMonitor;

public enum TouchState : byte { Down, Move, Up, Cancel }

/// <summary>Un dito: x e y vanno da 0 a 1 sull'immagine.</summary>
public record struct Touch(byte Id, TouchState State, float X, float Y)
{
    public static Touch Parse(ReadOnlySpan<byte> p) =>
        new(p[0], (TouchState)p[1], BinaryPrimitives.ReadSingleBigEndian(p[2..]), BinaryPrimitives.ReadSingleBigEndian(p[6..]));
}

/// <summary>Un dito come lo vuole Windows: identificativo, punto del desktop e cosa sta facendo.</summary>
public record struct Contact(int Id, Point Point, uint Flags);

/// <summary>
/// Messaggi del tablet → iniezioni di touch. Ogni iniezione deve contenere tutte le dita appoggiate;
/// i gesti (clic destro, scorrimento, zoom) li riconosce poi Windows.
/// </summary>
public sealed class TouchContacts
{
    const int Max = 10;
    const uint GoDown = 0x10006, Stay = 0x20006, Lift = 0x40000, Canceled = 0x8000;

    readonly Dictionary<int, Point> _fingers = [];

    public bool FingersDown => _fingers.Count > 0;

    public IReadOnlyList<Contact[]> Handle(Touch t, Rectangle monitor)
    {
        var point = new Point(
            monitor.X + (int)Math.Round(Math.Clamp(t.X, 0, 1) * (monitor.Width - 1)),
            monitor.Y + (int)Math.Round(Math.Clamp(t.Y, 0, 1) * (monitor.Height - 1)));

        switch (t.State)
        {
            case TouchState.Down when _fingers.Count < Max && !_fingers.ContainsKey(t.Id):
                _fingers[t.Id] = point;
                return [Frame(t.Id, GoDown)];

            case TouchState.Move when _fingers.ContainsKey(t.Id):
                _fingers[t.Id] = point;
                return [Frame()];

            case TouchState.Up when _fingers.ContainsKey(t.Id):
                List<Contact[]> frames = [];
                // Windows rifiuta un "su" in un punto diverso dall'ultimo comunicato
                if (_fingers[t.Id] != point)
                {
                    _fingers[t.Id] = point;
                    frames.Add(Frame());
                }
                frames.Add(Frame(t.Id, Lift));
                _fingers.Remove(t.Id);
                return frames;

            case TouchState.Cancel:
                return Release();

            default:
                return [];
        }
    }

    /// <summary>Da chiamare spesso: un dito fermo e non ripetuto viene annullato da Windows.</summary>
    public IReadOnlyList<Contact[]> Tick() => FingersDown ? [Frame()] : [];

    /// <summary>Gesto annullato o tablet sparito: nessun dito deve restare appoggiato.</summary>
    public IReadOnlyList<Contact[]> Release()
    {
        if (!FingersDown) return [];
        Contact[] all = [.. _fingers.Select(f => new Contact(f.Key, f.Value, Lift | Canceled))];
        _fingers.Clear();
        return [all];
    }

    Contact[] Frame(int changed = -1, uint flags = Stay) =>
        [.. _fingers.Select(f => new Contact(f.Key, f.Value, f.Key == changed ? flags : Stay))];
}

/// <summary>Dov'era il cursore prima del tocco, per rimetterlo lì quando le dita si alzano.</summary>
public sealed class CursorHome
{
    const int DelayMs = 100; // il tempo perché il clic arrivi alla finestra toccata
    Point? _home;
    long? _liftedMs;

    public void Save(Point cursor) => _home ??= cursor;

    /// <summary>La posizione da ripristinare adesso, una volta sola; null se non è il momento.</summary>
    public Point? Due(bool fingersDown, long ms)
    {
        if (_home is not { } home || fingersDown)
        {
            _liftedMs = null;
            return null;
        }
        _liftedMs ??= ms;
        if (ms - _liftedMs < DelayMs) return null;
        _home = null;
        _liftedMs = null;
        return home;
    }
}

/// <summary>Inietta in Windows, come touch vero, le dita ricevute dal tablet.</summary>
public sealed class Input : IDisposable
{
    readonly Func<Rectangle?> _monitor;
    readonly Action _cursorBack;
    readonly TouchContacts _contacts = new();
    readonly CursorHome _home = new();
    readonly IntPtr _device;
    readonly Timer _timer;
    readonly object _lock = new();
    Rectangle _bounds;

    /// <param name="cursorBack">Chiamata dopo aver rimesso a posto il cursore.</param>
    public Input(Func<Rectangle?> monitor, Action cursorBack)
    {
        _monitor = monitor;
        _cursorBack = cursorBack;
        _device = CreateSyntheticPointerDevice(PtTouch, 10, 1); // 1: con il riscontro visivo standard
        if (_device == IntPtr.Zero) Console.WriteLine($"Touch non disponibile: errore {Marshal.GetLastWin32Error()}");
        _timer = new Timer(_ =>
        {
            Point? back;
            lock (_lock)
            {
                Send(_contacts.Tick());
                back = _home.Due(_contacts.FingersDown, Environment.TickCount64);
                if (back is { } p) SetCursorPos(p.X, p.Y);
            }
            if (back != null) _cursorBack();
        }, null, 50, 50);
    }

    public void Handle(Touch touch)
    {
        lock (_lock)
        {
            // la posizione del monitor può cambiare da Impostazioni: si rilegge a ogni nuovo tocco
            if (touch.State == TouchState.Down && _monitor() is { } bounds) _bounds = bounds;
            if (_bounds.IsEmpty) return;
            // Windows sposta il cursore anche con il touch
            if (touch.State == TouchState.Down && !_contacts.FingersDown && GetCursorPos(out var cursor)) _home.Save(cursor);
            Send(_contacts.Handle(touch, _bounds));
        }
    }

    public void Release()
    {
        lock (_lock) Send(_contacts.Release());
    }

    public void Dispose()
    {
        _timer.Dispose();
        Release();
        if (_device != IntPtr.Zero) DestroySyntheticPointerDevice(_device);
    }

    /// <summary>Windows rifiuta l'iniezione se la dimensione non è la sua.</summary>
    public static int StructSize => Marshal.SizeOf<PointerTypeInfo>();

    void Send(IReadOnlyList<Contact[]> frames)
    {
        if (frames.Count == 0 || _device == IntPtr.Zero) return;
        // le coordinate partono dall'angolo del desktop virtuale (metriche 76 e 77), non dal monitor principale
        var origin = new Point(GetSystemMetrics(76), GetSystemMetrics(77));
        foreach (var frame in frames)
        {
            var infos = frame.Select(c => new PointerTypeInfo
            {
                Type = PtTouch,
                Touch = new()
                {
                    Pointer = new()
                    {
                        Type = PtTouch,
                        Id = (uint)c.Id,
                        Flags = c.Flags,
                        Pixel = new Point(c.Point.X - origin.X, c.Point.Y - origin.Y),
                    },
                },
            }).ToArray();
            // si segnala solo il rifiuto di un dito nuovo: le ripetizioni riempirebbero il log
            if (!InjectSyntheticPointerInput(_device, infos, (uint)infos.Length) && frame.Any(c => c.Flags == 0x10006))
                Console.WriteLine($"Tocco rifiutato da Windows: errore {Marshal.GetLastWin32Error()}");
        }
    }

    const uint PtTouch = 2;

    // POINTER_TYPE_INFO, POINTER_TOUCH_INFO e POINTER_INFO di winuser.h
    [StructLayout(LayoutKind.Sequential)]
    struct PointerTypeInfo
    {
        public uint Type;
        public PointerTouchInfo Touch;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct PointerTouchInfo
    {
        public PointerInfo Pointer;
        public uint TouchFlags, TouchMask;
        public Rectangle Contact, ContactRaw;
        public uint Orientation, Pressure;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct PointerInfo
    {
        public uint Type, Id, Frame, Flags;
        public IntPtr Device, Target;
        public Point Pixel, Himetric, PixelRaw, HimetricRaw;
        public uint Time, History;
        public int InputData;
        public uint KeyStates;
        public ulong PerformanceCount;
        public int ButtonChange;
    }

    [DllImport("user32.dll", SetLastError = true)] static extern IntPtr CreateSyntheticPointerDevice(uint type, uint maxCount, uint feedback);
    [DllImport("user32.dll", SetLastError = true)] static extern bool InjectSyntheticPointerInput(IntPtr device, PointerTypeInfo[] info, uint count);
    [DllImport("user32.dll")] static extern void DestroySyntheticPointerDevice(IntPtr device);
    [DllImport("user32.dll")] static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll")] static extern bool GetCursorPos(out Point point); // Point ha il layout di POINT
    [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
}
