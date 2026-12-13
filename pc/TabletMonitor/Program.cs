using System.Security.Cryptography;
using TabletMonitor;
using Vortice.MediaFoundation;

// senza --monitor trasmette il monitor virtuale, alla risoluzione del tablet
// uso: TabletMonitor [--monitor N] [--port P] [--bitrate Mbit] [--software] [--background] | --list | --off | --no-adb | --token | --record file.h264 [--seconds S]
// lanciato da un terminale scrive lì; con un doppio clic o all'avvio di Windows scrive nel file di log
// con un doppio clic l'uscita non c'è (handle 0), ma .NET la considera comunque rediretta
bool console = AttachConsole(-1) || GetStdHandle(-11) != 0 && Console.IsOutputRedirected;
bool toLog = args.Contains("--background") || (args.Length == 0 && !console);

string? Arg(string name)
{
    int i = Array.IndexOf(args, name);
    return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
}
int IntArg(string name, int fallback) => int.TryParse(Arg(name), out var v) ? v : fallback;

if (args.Contains("--token"))
{
    Console.WriteLine(Convert.ToHexString(LoadToken()));
    return;
}

if (args.Contains("--off"))
{
    VirtualDisplay.Disable();
    return;
}

var monitors = Monitors.List();
if (args.Contains("--list"))
{
    for (int i = 0; i < monitors.Count; i++)
    {
        var m = monitors[i];
        Console.WriteLine($"{i}: {m.Name} {m.Width}x{m.Height} @ ({m.X},{m.Y}) on {m.Adapter}");
    }
    return;
}

bool virtualMonitor = Arg("--monitor") is null && Arg("--record") is null;
int monitor = IntArg("--monitor", 0);
if (monitor < 0 || monitor >= monitors.Count)
{
    Console.WriteLine($"Monitor {monitor} does not exist: use --list");
    return;
}

bool record = Arg("--record") is not null;
// due programmi insieme si contenderebbero porta e monitor
using var single = new Mutex(true, @"Local\TabletMonitor", out bool first);
if (!record && !first)
{
    Console.WriteLine("Tablet Monitor is already running (look for the icon next to the clock)");
    return;
}

if (toLog)
{
    var log = TextWriter.Synchronized(new StreamWriter(Path.Combine(DataFolder(), "log.txt")) { AutoFlush = true });
    Console.SetOut(log);
    // senza finestra un errore che chiude il programma andrebbe perso
    AppDomain.CurrentDomain.UnhandledException += (_, e) => log.WriteLine(e.ExceptionObject);
}

var settingsPath = Path.Combine(DataFolder(), "settings.json");
var settings = Settings.Load(settingsPath);

MediaFactory.MFStartup(false).CheckError();
var source = new CaptureSource(
    virtualMonitor
        ? h => VirtualDisplay.Enable(settings.Width ?? h.Width, settings.Height ?? h.Height,
            Math.Clamp(h.Fps, 1, settings.Fps),
            Settings.Load(settingsPath) is { X: { } x, Y: { } y } ? new System.Drawing.Point(x, y) : null)
        : _ => Monitors.List()[monitor],
    IntArg("--bitrate", settings.BitrateMbit) * 1_000_000, settings.Fps, args.Contains("--software"));
using var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };

if (Arg("--record") is { } path)
{
    using var file = File.Create(path);
    var gate = new object();
    bool open = true;
    source.Encoded += (data, _, _) => { lock (gate) if (open) file.Write(data); };
    var config = source.Start(new Hello(1, 4096, 2304, 0, 60, 1, []));
    source.RequestKeyframe();
    await Task.Delay(TimeSpan.FromSeconds(IntArg("--seconds", 5)), cts.Token).ContinueWith(_ => { });
    Console.WriteLine(source.Stats(IntArg("--seconds", 5)) ?? "no frames");
    source.Stop();
    lock (gate) open = false;
    Console.WriteLine($"{path}: {config.Width}x{config.Height}, {file.Length} byte");
    return;
}

var server = new StreamServer(IntArg("--port", 29500), LoadToken(), source);
// il monitor virtuale compare solo quando il tablet si collega
if (virtualMonitor) VirtualDisplay.Disable();
server.ClientConnected += h => Console.WriteLine($"Tablet connected: {h.Width}x{h.Height} {h.Fps} Hz");
using var tray = new Tray(settingsPath, cts.Cancel);
tray.Status("looking for the tablet");
var linkName = "";
server.ClientConnected += _ => tray.Status($"connected {linkName}");
server.ClientDisconnected += () => tray.Status("waiting for the tablet");
server.StartFailed += tray.Status;
Console.WriteLine($"Waiting for the tablet on port {server.Port} (Ctrl+C to quit)");
// il touch va sul monitor trasmesso, dovunque sia ora
using var input = new Input(() => Monitors.List().Find(m => m.Name == source.MonitorName) is { } m
    ? new System.Drawing.Rectangle(m.X, m.Y, m.Width, m.Height) : null, source.Refresh);
server.Touched += input.Handle;
server.ClientDisconnected += input.Release;
var run = server.RunAsync(cts.Token);
var link = Task.CompletedTask;
if (!args.Contains("--no-adb"))
{
    if (AdbManager.FindAdb() is { } exe)
    {
        // in un file solo i contenuti stanno in una cartella diversa da quella del programma
        if (Path.GetDirectoryName(Environment.ProcessPath) != Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory))
            exe = AdbManager.CopyAdb(exe, Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"TabletMonitor\adb"));
        AdbManager.StartDaemon(exe);
        var addressFile = Path.Combine(DataFolder(), "wifi.txt");
        tray.Adb = a => AdbManager.Run(exe, a);
        var adb = new AdbManager(tray.Adb, Convert.ToHexString(LoadToken()), server.Port,
            File.Exists(addressFile) ? File.ReadAllText(addressFile).Trim() : null,
            address => File.WriteAllText(addressFile, address));
        adb.StateChanged += state =>
        {
            linkName = state switch { LinkState.Usb => "via USB", LinkState.Wifi => "via Wi-Fi", _ => "" };
            var text = linkName == "" ? "looking for the tablet" : $"tablet connected {linkName}";
            Console.WriteLine(char.ToUpper(text[0]) + text[1..]);
            tray.Status(text);
        };
        adb.Switched += server.DropClient;
        link = adb.RunAsync(cts.Token);
    }
    else Console.WriteLine("adb.exe not found: open the tunnel manually");
}
while (!run.IsCompleted)
{
    await Task.WhenAny(run, Task.Delay(5000));
    if (source.Stats(5) is { } stats) Console.WriteLine($"{stats}, round trip {server.RoundTripMs:F1} ms");
    RememberPosition();
}
await run;
await link;
// shortcut: chiudendo la finestra invece di Ctrl+C o "Esci" il monitor resta acceso (si spegne con --off)
RememberPosition();
if (virtualMonitor) VirtualDisplay.Disable();

void RememberPosition()
{
    if (virtualMonitor && VirtualDisplay.Position() is { } p) Settings.SavePosition(settingsPath, p.X, p.Y);
}

static string DataFolder()
{
    var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TabletMonitor");
    Directory.CreateDirectory(folder);
    return folder;
}

[System.Runtime.InteropServices.DllImport("kernel32.dll")]
static extern bool AttachConsole(int process);

[System.Runtime.InteropServices.DllImport("kernel32.dll")]
static extern nint GetStdHandle(int handle);

static byte[] LoadToken()
{
    var path = Path.Combine(DataFolder(), "token");
    if (File.Exists(path) && File.ReadAllBytes(path) is { Length: 16 } saved) return saved;
    var token = RandomNumberGenerator.GetBytes(16);
    File.WriteAllBytes(path, token);
    return token;
}
