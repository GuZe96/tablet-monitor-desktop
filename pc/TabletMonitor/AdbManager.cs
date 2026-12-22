using System.Diagnostics;
using System.Text.RegularExpressions;

namespace TabletMonitor;

public record AdbDevice(string Serial, bool Usb, string State);

public enum LinkState { Searching, Usb, Wifi }

/// <summary>
/// Keeps the tablet connected: picks the device (USB before Wi-Fi), opens the
/// <c>adb reverse</c> tunnel and starts the app.
/// </summary>
public sealed class AdbManager(
    Func<string[], Task<(bool Ok, string Output)>> adb, string token, int pcPort,
    string? savedAddress, Action<string> saveAddress)
{
    public const string Package = "it.tabletmonitor";
    const string TabletPort = "tcp:29500"; // fixed in the app

    string? _current;
    volatile bool _sendAgain, _sentAgain;
    LinkState _state = LinkState.Searching;

    public event Action<LinkState>? StateChanged;
    /// <summary>Switched to another link: the session opened on the old one must be closed.</summary>
    public event Action? Switched;

    public static IReadOnlyList<AdbDevice> ParseDevices(string output) =>
    [.. output.Split('\n')
        .Select(line => line.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        .Where(p => p.Length >= 2 && p[0] != "List" && !p[0].StartsWith('*') && !p[0].StartsWith("emulator-"))
        .Select(p => new AdbDevice(p[0], !p[0].Contains(':') && !p[0].Contains("_adb-tls"), p[1]))];

    /// <summary>The ready devices, best first: USB, then the one already in use, then the others.</summary>
    static IEnumerable<AdbDevice> Ranked(IReadOnlyList<AdbDevice> devices, string? current) =>
        devices.Where(d => d.State == "device").OrderByDescending(d => d.Usb).ThenByDescending(d => d.Serial == current);

    public static AdbDevice? Select(IReadOnlyList<AdbDevice> devices) => Ranked(devices, null).FirstOrDefault();

    /// <summary>The device to use and whether it has our app: a phone plugged in by chance does not hide the tablet.</summary>
    public static async Task<(AdbDevice Device, bool HasApp)?> FindTablet(
        Func<string[], Task<(bool Ok, string Output)>> adb, IReadOnlyList<AdbDevice> devices, string? current = null)
    {
        foreach (var d in Ranked(devices, current))
            if (d.Serial == current || (await adb(["-s", d.Serial, "shell", "pm", "path", Package])).Output.Contains("package:"))
                return (d, true);
        return Select(devices) is { } first ? (first, false) : null;
    }

    /// <summary>
    /// The tablet has the wrong key (app reinstalled, data cleared): it is given again. Only once until a tablet
    /// connects, or a second device with an old key would wake the tablet up for ever.
    /// </summary>
    public void SendKeyAgain()
    {
        if (!_sentAgain) _sendAgain = _sentAgain = true;
    }

    public void Connected() => _sentAgain = false;

    /// <summary>Opens the app again: while the PC slept the tablet went to sleep too, and the link may look unchanged.</summary>
    public void WakeTablet() => _sendAgain = true;

    public async Task RunAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try { await TickAsync(); }
            catch (Exception e) { Console.WriteLine($"adb: {e.Message}"); }
            try { await Task.Delay(2000, ct); }
            catch (OperationCanceledException) { }
        }
    }

    public async Task TickAsync()
    {
        var devices = ParseDevices((await adb(["devices", "-l"])).Output);
        // only a device with our app: a phone plugged in by chance is left alone
        var pick = await FindTablet(adb, devices, _current) is (var tablet, true) ? tablet : null;

        if (pick == null)
        {
            _current = null;
            SetState(LinkState.Searching);
            if (!devices.Any(d => d.State == "device")) await Reconnect();
            return;
        }

        bool changed = pick.Serial != _current;
        bool switched = changed && _current != null;
        if (switched) await adb(["-s", _current!, "reverse", "--remove", TabletPort]);

        if (changed || _sendAgain || !(await adb(["-s", pick.Serial, "reverse", "--list"])).Output.Contains(TabletPort))
        {
            _sendAgain = false;
            if (!(await adb(["-s", pick.Serial, "reverse", TabletPort, $"tcp:{pcPort}"])).Ok)
            {
                _current = null;
                return;
            }
            await adb(["-s", pick.Serial, "shell", "input", "keyevent", "KEYCODE_WAKEUP"]);
            await adb(["-s", pick.Serial, "shell", "am", "start", "-n", $"{Package}/.MainActivity", "--es", "token", token]);
        }

        _current = pick.Serial;
        if (changed && !pick.Usb && await Address(pick.Serial) is { } found && found != savedAddress)
            saveAddress(savedAddress = found);
        SetState(pick.Usb ? LinkState.Usb : LinkState.Wifi);
        if (switched) Switched?.Invoke();
    }

    /// <summary>No device: looks for wireless debugging on the network, then the last address used.</summary>
    async Task Reconnect()
    {
        var found = Regex.Matches((await adb(["mdns", "services"])).Output, @"_adb-tls-connect\._tcp\.?\s+(\S+:\d+)")
            .Select(m => m.Groups[1].Value);
        foreach (var address in found.Append(savedAddress).OfType<string>().Distinct().ToArray())
            await adb(["connect", address]);
    }

    /// <summary>ip:port of a Wi-Fi device; those found through mdns have the service name as serial.</summary>
    async Task<string?> Address(string serial) =>
        serial.Contains(':') ? serial : await Announced(adb, serial.Split('.')[0], "connect");

    /// <summary>ip:port of what a tablet announces on the network with this name; kind is "connect" or "pairing".</summary>
    public static async Task<string?> Announced(Func<string[], Task<(bool Ok, string Output)>> adb, string name, string kind)
    {
        var match = Regex.Match((await adb(["mdns", "services"])).Output,
            $@"{Regex.Escape(name)}\s+_adb-tls-{kind}\._tcp\.?\s+(\S+:\d+)");
        return match.Success ? match.Groups[1].Value : null;
    }

    void SetState(LinkState state)
    {
        if (state == _state) return;
        _state = state;
        StateChanged?.Invoke(state);
    }

    /// <summary>The adb.exe next to the program, or the one of the Android SDK.</summary>
    public static string? FindAdb() => new[]
    {
        Path.Combine(AppContext.BaseDirectory, "adb.exe"),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Android\Sdk\platform-tools\adb.exe"),
    }.FirstOrDefault(File.Exists);

    /// <summary>
    /// The single-file exe carries adb inside: it goes to a fixed place, because Windows asks for network permission
    /// again when the path changes. If it is in use the previous one stays. Null if there is no adb inside.
    /// </summary>
    public static string? ExtractAdb(string folder, System.Reflection.Assembly from)
    {
        foreach (var name in new[] { "adb.exe", "AdbWinApi.dll", "AdbWinUsbApi.dll", "NOTICE.txt" })
        {
            using var inside = from.GetManifestResourceStream(name);
            if (inside == null) return null;
            Directory.CreateDirectory(folder);
            try
            {
                using var file = File.Create(Path.Combine(folder, name));
                inside.CopyTo(file);
            }
            catch (IOException) { }
        }
        return Path.Combine(folder, "adb.exe");
    }

    /// <summary>Set when Windows is shutting down: starting a process then fails with error 0xC0000142.</summary>
    public static volatile bool Stopping;

    /// <summary>Runs adb; past the time limit it kills it and reports the failure.</summary>
    public static async Task<(bool Ok, string Output)> Run(string exe, string[] args)
    {
        if (Stopping) return (false, "");
        // without CreateNoWindow, when started in the background (no console) every adb opens a window
        var info = new ProcessStartInfo(exe, args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        using var process = Process.Start(info)!;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(args.Contains("install") ? 120 : 10));
        try
        {
            var output = process.StandardOutput.ReadToEndAsync(timeout.Token);
            var error = process.StandardError.ReadToEndAsync(timeout.Token);
            await process.WaitForExitAsync(timeout.Token);
            return (process.ExitCode == 0, await output + await error);
        }
        catch (OperationCanceledException)
        {
            process.Kill();
            return (false, "");
        }
    }

    /// <summary>Starts the daemon without redirecting its output: it would inherit the pipes and reads would never end.</summary>
    public static void StartDaemon(string exe)
    {
        if (Stopping) return;
        using var process = Process.Start(new ProcessStartInfo(exe, ["start-server"]) { UseShellExecute = false, CreateNoWindow = true })!;
        process.WaitForExit(10000);
    }
}
