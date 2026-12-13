using System.Diagnostics;
using System.Text.RegularExpressions;

namespace TabletMonitor;

public record AdbDevice(string Serial, bool Usb, string State);

public enum LinkState { Searching, Usb, Wifi }

/// <summary>
/// Tiene il tablet collegato: sceglie il dispositivo (USB prima del Wi-Fi), apre il tunnel
/// <c>adb reverse</c> e avvia l'app.
/// </summary>
public sealed class AdbManager(
    Func<string[], Task<(bool Ok, string Output)>> adb, string token, int pcPort,
    string? savedAddress, Action<string> saveAddress)
{
    const string Package = "it.tabletmonitor";
    const string TabletPort = "tcp:29500"; // fissa nell'app

    string? _current;
    LinkState _state = LinkState.Searching;

    public event Action<LinkState>? StateChanged;
    /// <summary>Si è passati a un altro collegamento: la sessione aperta sul vecchio va chiusa.</summary>
    public event Action? Switched;

    public static IReadOnlyList<AdbDevice> ParseDevices(string output) =>
    [.. output.Split('\n')
        .Select(line => line.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        .Where(p => p.Length >= 2 && p[0] != "List" && !p[0].StartsWith('*') && !p[0].StartsWith("emulator-"))
        .Select(p => new AdbDevice(p[0], !p[0].Contains(':') && !p[0].Contains("_adb-tls"), p[1]))];

    /// <summary>I dispositivi pronti, dal migliore: USB, poi quello già in uso, poi gli altri.</summary>
    static IEnumerable<AdbDevice> Ranked(IReadOnlyList<AdbDevice> devices, string? current) =>
        devices.Where(d => d.State == "device").OrderByDescending(d => d.Usb).ThenByDescending(d => d.Serial == current);

    public static AdbDevice? Select(IReadOnlyList<AdbDevice> devices) => Ranked(devices, null).FirstOrDefault();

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
        AdbDevice? pick = null;
        foreach (var d in Ranked(devices, _current))
        {
            // solo un dispositivo con la nostra app: non si tocca un telefono collegato per caso
            if (d.Serial == _current || (await adb(["-s", d.Serial, "shell", "pm", "path", Package])).Output.Contains("package:"))
            {
                pick = d;
                break;
            }
        }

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

        if (changed || !(await adb(["-s", pick.Serial, "reverse", "--list"])).Output.Contains(TabletPort))
        {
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

    /// <summary>Nessun dispositivo: cerca il debug wireless in rete, poi l'ultimo indirizzo usato.</summary>
    async Task Reconnect()
    {
        var found = Regex.Matches((await adb(["mdns", "services"])).Output, @"_adb-tls-connect\._tcp\.?\s+(\S+:\d+)")
            .Select(m => m.Groups[1].Value);
        foreach (var address in found.Append(savedAddress).OfType<string>().Distinct().ToArray())
            await adb(["connect", address]);
    }

    /// <summary>ip:porta di un dispositivo Wi-Fi; quelli trovati con mdns hanno per seriale il nome del servizio.</summary>
    async Task<string?> Address(string serial)
    {
        if (serial.Contains(':')) return serial;
        var name = serial.Split('.')[0];
        var match = Regex.Match((await adb(["mdns", "services"])).Output,
            $@"{Regex.Escape(name)}\s+_adb-tls-connect\._tcp\.?\s+(\S+:\d+)");
        return match.Success ? match.Groups[1].Value : null;
    }

    void SetState(LinkState state)
    {
        if (state == _state) return;
        _state = state;
        StateChanged?.Invoke(state);
    }

    /// <summary>L'adb.exe accanto al programma, o quello dell'SDK Android.</summary>
    public static string? FindAdb() => new[]
    {
        Path.Combine(AppContext.BaseDirectory, "adb.exe"),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Android\Sdk\platform-tools\adb.exe"),
    }.FirstOrDefault(File.Exists);

    /// <summary>
    /// L'exe in un file solo estrae adb in una cartella che cambia a ogni versione, e Windows ridomanda
    /// il permesso di rete: si usa una copia in un posto fisso. Se è in uso resta quella di prima.
    /// </summary>
    public static string CopyAdb(string exe, string folder)
    {
        Directory.CreateDirectory(folder);
        foreach (var name in new[] { "adb.exe", "AdbWinApi.dll", "AdbWinUsbApi.dll" })
        {
            var from = Path.Combine(Path.GetDirectoryName(exe)!, name);
            try { if (File.Exists(from)) File.Copy(from, Path.Combine(folder, name), true); }
            catch (IOException) { }
        }
        var copy = Path.Combine(folder, "adb.exe");
        return File.Exists(copy) ? copy : exe;
    }

    /// <summary>Esegue adb; oltre il limite di tempo lo chiude e riferisce il fallimento.</summary>
    public static async Task<(bool Ok, string Output)> Run(string exe, string[] args)
    {
        // senza CreateNoWindow, avviati in sottofondo (senza console) ogni adb apre una finestra
        var info = new ProcessStartInfo(exe, args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        using var process = Process.Start(info)!;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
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

    /// <summary>Avvia il demone senza redirigere l'uscita: erediterebbe i canali e le letture non finirebbero.</summary>
    public static void StartDaemon(string exe)
    {
        using var process = Process.Start(new ProcessStartInfo(exe, ["start-server"]) { UseShellExecute = false, CreateNoWindow = true })!;
        process.WaitForExit(10000);
    }
}
