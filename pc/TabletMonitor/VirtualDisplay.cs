using System.Drawing;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text;
using System.Xml.Linq;

namespace TabletMonitor;

public static class VirtualDisplay
{
    const string AdapterName = "Virtual Display Driver";
    const string SettingsPath = @"C:\VirtualDisplayDriver\vdd_settings.xml";

    /// <summary>
    /// Attacca il monitor virtuale al desktop alla risoluzione chiesta, a destra degli altri.
    /// Se è già attaccato lo lascia com'è, così restano le modifiche fatte da Impostazioni.
    /// </summary>
    public static MonitorInfo Enable(int width, int height, int fps, Point? preferred = null)
    {
        width &= ~1;
        height &= ~1;
        var device = Find() ?? throw new InvalidOperationException(
            "Monitor virtuale non installato: esegui scripts\\installa-driver.ps1 da amministratore");
        bool apply = !device.Attached;
        if (apply)
        {
            // la copia originale sta in Program Files, dove scrive solo un amministratore
            bool restored = RestoreSettings(SettingsPath, Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"TabletMonitor\driver\vdd\vdd_settings.xml"));
            var xml = File.ReadAllText(SettingsPath);
            var updated = AddResolution(xml, width, height, fps);
            if (updated != xml) File.WriteAllText(SettingsPath, updated);
            if (restored || updated != xml) Reload();
        }

        // dopo un ricaricamento il driver impiega un po' a ripresentarsi, con un nome anche diverso
        for (int attempt = 0; attempt < 40; attempt++, Thread.Sleep(250))
        {
            if (Find() is not { } d) continue;
            var monitors = Monitors.List();
            if (apply)
            {
                var position = preferred ?? DefaultPosition([.. monitors.Where(m => m.Name != d.Name)
                    .Select(m => new Rectangle(m.X, m.Y, m.Width, m.Height))]);
                if (SetMode(d.Name, position, width, height, fps)) apply = false;
            }
            else if (monitors.Find(m => m.Name == d.Name) is { } monitor) return monitor;
        }
        throw new InvalidOperationException($"Il monitor virtuale non accetta {width}x{height}@{fps}");
    }

    /// <summary>Se manca la configurazione del driver la ricopia dall'originale; true se l'ha ricreata.</summary>
    public static bool RestoreSettings(string path, string original)
    {
        if (File.Exists(path)) return false;
        if (!File.Exists(original))
            throw new InvalidOperationException("Manca la configurazione del monitor virtuale: esegui scripts\\installa-driver.ps1");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.Copy(original, path);
        Console.WriteLine($"Ricreato {path}");
        return true;
    }

    /// <summary>Dove si trova ora il monitor virtuale; null se non è attaccato.</summary>
    public static Point? Position() =>
        Find() is { Attached: true } d && Monitors.List().Find(m => m.Name == d.Name) is { } m ? new Point(m.X, m.Y) : null;

    /// <summary>Stacca il monitor virtuale dal desktop, così le finestre tornano sugli altri.</summary>
    public static void Disable()
    {
        if (Find() is { Attached: true } d) SetMode(d.Name, default, 0, 0, 0);
    }

    static (string Name, bool Attached)? Find()
    {
        var d = new DisplayDevice { Size = Marshal.SizeOf<DisplayDevice>() };
        for (uint i = 0; EnumDisplayDevices(null, i, ref d, 0); i++)
            if (d.DeviceString == AdapterName) return (d.DeviceName, (d.StateFlags & 1) != 0);
        return null;
    }

    static bool SetMode(string name, Point position, int width, int height, int fps)
    {
        var mode = new DevMode
        {
            Size = (ushort)Marshal.SizeOf<DevMode>(),
            Fields = 0x20 | 0x80000 | 0x100000 | (fps > 0 ? 0x400000u : 0), // posizione, larghezza, altezza, frequenza
            X = position.X,
            Y = position.Y,
            Width = (uint)width,
            Height = (uint)height,
            Frequency = (uint)fps,
        };
        // salva nel registro senza applicare, poi applica: serve per attaccare e staccare
        return ChangeDisplaySettingsEx(name, ref mode, 0, 0x1 | 0x10000000, 0) == 0
            && ChangeDisplaySettingsEx(null, 0, 0, 0, 0) == 0;
    }

    static void Reload()
    {
        using var pipe = new NamedPipeClientStream(".", "MTTVirtualDisplayPipe", PipeDirection.InOut);
        pipe.Connect(3000);
        pipe.Write(Encoding.Unicode.GetBytes("RELOAD_DRIVER"));
        pipe.Flush();
        Thread.Sleep(1000);
    }

    /// <summary>Contenuto di vdd_settings.xml con la risoluzione richiesta; invariato se c'è già.</summary>
    public static string AddResolution(string xml, int width, int height, int fps)
    {
        var doc = XDocument.Parse(xml, LoadOptions.PreserveWhitespace);
        var list = doc.Root!.Element("resolutions")!;
        var global = doc.Root.Element("global")?.Elements("g_refresh_rate").Any(r => (int)r == fps) == true;

        if (list.Elements("resolution").Any(r => (int?)r.Element("width") == width
                && (int?)r.Element("height") == height
                && (global || (int?)r.Element("refresh_rate") == fps)))
            return xml;

        list.Add(new XElement("resolution",
            new XElement("width", width),
            new XElement("height", height),
            new XElement("refresh_rate", fps)));
        return doc.Declaration is null ? doc.ToString() : $"{doc.Declaration}\n{doc}";
    }

    /// <summary>Alla destra del monitor più a destra, allineato al suo bordo alto.</summary>
    public static Point DefaultPosition(IReadOnlyList<Rectangle> monitors)
    {
        var last = monitors.MaxBy(m => m.Right);
        return new Point(last.Right, last.Y);
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct DisplayDevice
    {
        public int Size;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceString;
        public uint StateFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceId;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceKey;
    }

    /// <summary>DEVMODEW; i campi non usati servono solo per la dimensione (220 byte).</summary>
    [StructLayout(LayoutKind.Explicit, Size = 220)]
    struct DevMode
    {
        [FieldOffset(68)] public ushort Size;
        [FieldOffset(72)] public uint Fields;
        [FieldOffset(76)] public int X;
        [FieldOffset(80)] public int Y;
        [FieldOffset(172)] public uint Width;
        [FieldOffset(176)] public uint Height;
        [FieldOffset(184)] public uint Frequency;
    }

    [DllImport("user32.dll", EntryPoint = "EnumDisplayDevicesW", CharSet = CharSet.Unicode)]
    static extern bool EnumDisplayDevices(string? device, uint index, ref DisplayDevice info, uint flags);

    [DllImport("user32.dll", EntryPoint = "ChangeDisplaySettingsExW", CharSet = CharSet.Unicode)]
    static extern int ChangeDisplaySettingsEx(string name, ref DevMode mode, nint window, uint flags, nint param);

    [DllImport("user32.dll", EntryPoint = "ChangeDisplaySettingsExW", CharSet = CharSet.Unicode)]
    static extern int ChangeDisplaySettingsEx(string? name, nint mode, nint window, uint flags, nint param);
}
