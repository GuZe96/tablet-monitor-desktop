using System.Security.Cryptography;
using TabletMonitor;
using Vortice.MediaFoundation;

// without --monitor it streams the virtual monitor, at the tablet resolution
// usage: TabletMonitor [--monitor N] [--port P] [--bitrate Mbit] [--software] [--background] | --list | --off | --install-driver | --no-adb | --token | --record file.h264 [--seconds S]
// at shutdown Windows refuses to start adb and shows an error: the child processes inherit this and stay silent
SetErrorMode(1); // SEM_FAILCRITICALERRORS

// started from a terminal it writes there; with a double-click or at Windows start it writes to the log file
// with a double-click there is no output (handle 0), but .NET still considers it redirected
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

// the elevated copy started by DriverInstaller.Offer
if (args.Contains("--install-driver"))
{
    Environment.ExitCode = DriverInstaller.Run();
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
// two programs together would fight over port and monitor
using var single = new Mutex(true, @"Local\TabletMonitor", out bool first);
if (!record && !first)
{
    const string running = "Tablet Monitor is already running: look for the icon next to the clock.";
    if (args.Length == 0 && !console) System.Windows.Forms.MessageBox.Show(running, "Tablet Monitor");
    else Console.WriteLine(running);
    return;
}

if (toLog)
{
    var logFile = Path.Combine(DataFolder(), "log.txt");
    // the log of the previous run stays: after a crash it is the only trace
    if (File.Exists(logFile)) File.Move(logFile, Path.Combine(DataFolder(), "log.old.txt"), true);
    var log = TextWriter.Synchronized(new TimedLog(logFile) { AutoFlush = true });
    Console.SetOut(log);
    // without a window an error that closes the program would be lost
    AppDomain.CurrentDomain.UnhandledException += (_, e) => log.WriteLine(e.ExceptionObject);
}

// up to version 1.4.2 the single file unpacked itself here, about 140 MB for every version, and never cleaned up
if (!record)
    try { Directory.Delete(Path.Combine(Path.GetTempPath(), ".net", "TabletMonitor"), true); }
    catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }

var settingsPath = Path.Combine(DataFolder(), "settings.json");
if (virtualMonitor && !Settings.Load(settingsPath).CopyMain && !VirtualDisplay.Installed()) DriverInstaller.Offer();

MediaFactory.MFStartup(false).CheckError();
var source = new CaptureSource(
    virtualMonitor
        ? h =>
        {
            var s = Settings.Load(settingsPath);
            if (s.CopyMain)
            {
                // the choice may have changed while the tablet was an extra monitor
                VirtualDisplay.Disable();
                // the main monitor is the one at the origin
                return Monitors.List().Find(m => (m.X, m.Y) == (0, 0)) ?? throw new InvalidOperationException("The main monitor is not available");
            }
            return VirtualDisplay.Enable(s.Width ?? h.Width, s.Height ?? h.Height, Math.Clamp(h.Fps, 1, s.Fps),
                s is { X: { } x, Y: { } y } ? new System.Drawing.Point(x, y) : null);
        }
        : _ => Monitors.List()[monitor],
    () =>
    {
        var s = Settings.Load(settingsPath);
        return (IntArg("--bitrate", s.BitrateMbit) * 1_000_000, s.Fps);
    },
    args.Contains("--software"));
using var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };
// at shutdown stop starting adb at once: any new process dies with 0xC0000142
Microsoft.Win32.SystemEvents.SessionEnding += (_, _) => { AdbManager.Stopping = true; cts.Cancel(); };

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
// the virtual monitor appears only when the tablet connects
if (virtualMonitor) VirtualDisplay.Disable();
server.ClientConnected += h => Console.WriteLine($"Tablet connected: {h.Width}x{h.Height} {h.Fps} Hz");
// after "Save and apply": the monitor is detached and the tablet reconnects with the new settings
using var tray = new Tray(settingsPath, cts.Cancel, () =>
{
    if (virtualMonitor) VirtualDisplay.Disable();
    server.DropClient();
});
tray.Status("looking for the tablet");
var linkName = "";
server.ClientConnected += _ => tray.Status($"connected {linkName}");
server.ClientDisconnected += () => tray.Status("waiting for the tablet");
server.StartFailed += tray.Status;
Console.WriteLine($"Waiting for the tablet on port {server.Port} (Ctrl+C to quit)");
// without a tablet for a minute the monitor is detached: no window stays where nobody sees it
using var away = new Timer(_ => { if (virtualMonitor && source.MonitorName is null) VirtualDisplay.Disable(); });
server.ClientConnected += _ => away.Change(Timeout.Infinite, Timeout.Infinite);
server.ClientDisconnected += () => away.Change(60_000, Timeout.Infinite);
// touch goes to the streamed monitor, wherever it is now
using var input = new Input(() => Monitors.List().Find(m => m.Name == source.MonitorName) is { } m
    ? new System.Drawing.Rectangle(m.X, m.Y, m.Width, m.Height) : null, source.Refresh);
server.Touched += input.Handle;
server.ClientDisconnected += input.Release;
var run = server.RunAsync(cts.Token);
var link = Task.CompletedTask;
if (!args.Contains("--no-adb"))
{
    var adbFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"TabletMonitor\adb");
    if ((AdbManager.ExtractAdb(adbFolder, typeof(AdbManager).Assembly) ?? AdbManager.FindAdb()) is { } exe)
    {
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
        server.KeyRefused += adb.SendKeyAgain;
        server.ClientConnected += _ => adb.Connected();
        Microsoft.Win32.SystemEvents.PowerModeChanged += (_, e) => { if (e.Mode == Microsoft.Win32.PowerModes.Resume) adb.WakeTablet(); };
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
// shortcut: closing the window instead of Ctrl+C or "Exit" leaves the monitor on (turn it off with --off)
RememberPosition();
if (virtualMonitor) VirtualDisplay.Disable();

void RememberPosition()
{
    // as in the monitor check, an exception here would close the program
    try { if (virtualMonitor && VirtualDisplay.Position() is { } p) Settings.SavePosition(settingsPath, p.X, p.Y); }
    catch (Exception e) { Console.WriteLine($"Position not saved: {e.Message}"); }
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

[System.Runtime.InteropServices.DllImport("kernel32.dll")]
static extern uint SetErrorMode(uint mode);

static byte[] LoadToken()
{
    var path = Path.Combine(DataFolder(), "token");
    if (File.Exists(path) && File.ReadAllBytes(path) is { Length: 16 } saved) return saved;
    var token = RandomNumberGenerator.GetBytes(16);
    File.WriteAllBytes(path, token);
    return token;
}

sealed class TimedLog(string path) : StreamWriter(path)
{
    public override void WriteLine(string? text) => base.WriteLine($"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {text}");
}
