using TabletMonitor;

namespace TabletMonitor.Tests;

public class AdbManagerTests
{
    const string Usb = "T20EEA000032706";
    const string Wifi = "192.168.1.20:37123";

    /// <summary>adb finto: ricorda i comandi e tiene i tunnel aperti per dispositivo.</summary>
    class FakeAdb
    {
        public List<(string Serial, string State)> Devices = [];
        public HashSet<string> WithoutApp = [];
        public HashSet<string> Reversed = [];
        public List<string> Calls = [];
        public string Mdns = "List of discovered mdns services\n";

        public Task<(bool Ok, string Output)> Run(string[] args)
        {
            var line = string.Join(' ', args);
            Calls.Add(line);
            string serial = args[0] == "-s" ? args[1] : "";
            string output = "";
            if (line == "devices -l")
                output = "List of devices attached\n" + string.Concat(Devices.Select(d => $"{d.Serial}  {d.State} model:T20\n"));
            else if (line == "mdns services") output = Mdns;
            else if (line.Contains("pm path")) output = WithoutApp.Contains(serial) ? "" : "package:/data/app/base.apk\n";
            else if (line.EndsWith("reverse --list")) output = Reversed.Contains(serial) ? "tcp:29500 tcp:29500\n" : "";
            else if (line.Contains("reverse --remove")) Reversed.Remove(serial);
            else if (line.Contains("reverse tcp:")) Reversed.Add(serial);
            return Task.FromResult((true, output));
        }

        public int Starts(string serial) => Calls.Count(c => c.StartsWith($"-s {serial} shell am start"));
    }

    readonly FakeAdb _adb = new();
    readonly List<LinkState> _states = [];
    int _switches;
    string? _saved;

    AdbManager Manager()
    {
        var manager = new AdbManager(_adb.Run, "ab", 29500, _saved, a => _saved = a);
        manager.StateChanged += _states.Add;
        manager.Switched += () => _switches++;
        return manager;
    }

    [Fact]
    public void Legge_usb_e_wifi_e_scarta_emulatori()
    {
        var devices = AdbManager.ParseDevices(
            "List of devices attached\n" +
            "emulator-5554  device\n" +
            $"{Wifi}  device model:T20\n" +
            "adb-X-abc._adb-tls-connect._tcp  offline\n" +
            $"{Usb}  unauthorized\n");
        Assert.Equal(
            [new(Wifi, false, "device"), new("adb-X-abc._adb-tls-connect._tcp", false, "offline"), new(Usb, true, "unauthorized")],
            devices);
    }

    [Fact]
    public void Sceglie_usb_prima_del_wifi_e_ignora_chi_non_e_pronto()
    {
        Assert.Equal(Usb, AdbManager.Select([new(Wifi, false, "device"), new(Usb, true, "device")])!.Serial);
        Assert.Equal(Wifi, AdbManager.Select([new(Usb, true, "unauthorized"), new(Wifi, false, "device")])!.Serial);
        Assert.Null(AdbManager.Select([new(Usb, true, "offline")]));
        Assert.Null(AdbManager.Select([]));
    }

    [Fact]
    public async Task Prepara_il_tablet_una_volta_sola()
    {
        _adb.Devices = [(Usb, "device")];
        var manager = Manager();
        await manager.TickAsync();
        await manager.TickAsync();

        Assert.Contains(Usb, _adb.Reversed);
        Assert.Equal(1, _adb.Starts(Usb));
        Assert.Contains($"-s {Usb} shell am start -n it.tabletmonitor/.MainActivity --es token ab", _adb.Calls);
        Assert.Equal([LinkState.Usb], _states);
        Assert.Equal(0, _switches);
    }

    [Fact]
    public async Task Passa_al_wifi_quando_si_stacca_il_cavo_e_torna_a_usb()
    {
        _adb.Devices = [(Usb, "device"), (Wifi, "device")];
        var manager = Manager();
        await manager.TickAsync();
        _adb.Devices = [(Wifi, "device")];
        _adb.Reversed.Clear(); // il tunnel USB muore col cavo
        await manager.TickAsync();
        Assert.Contains(Wifi, _adb.Reversed);
        _adb.Devices = [(Usb, "device"), (Wifi, "device")];
        await manager.TickAsync();

        Assert.Equal([Usb], _adb.Reversed);
        Assert.Equal([LinkState.Usb, LinkState.Wifi, LinkState.Usb], _states);
        Assert.Equal(2, _switches);
        Assert.Equal(Wifi, _saved);
    }

    [Fact]
    public async Task Rifa_il_tunnel_se_sparisce()
    {
        _adb.Devices = [(Usb, "device")];
        var manager = Manager();
        await manager.TickAsync();
        _adb.Reversed.Clear();
        await manager.TickAsync();
        Assert.Contains(Usb, _adb.Reversed);
        Assert.Equal(2, _adb.Starts(Usb));
    }

    [Fact]
    public async Task Non_tocca_un_telefono_senza_l_app()
    {
        _adb.Devices = [("TELEFONO", "device"), (Usb, "device")];
        _adb.WithoutApp.Add("TELEFONO");
        await Manager().TickAsync();
        Assert.Equal([Usb], _adb.Reversed);
        Assert.Equal(0, _adb.Starts("TELEFONO"));
    }

    [Fact]
    public async Task Ricorda_l_indirizzo_del_tablet_trovato_con_mdns()
    {
        var serial = $"adb-{Usb}-abc._adb-tls-connect._tcp";
        _adb.Devices = [(serial, "device")];
        _adb.Mdns += $"adb-{Usb}-abc\t_adb-tls-connect._tcp\t{Wifi}\n";
        await Manager().TickAsync();
        Assert.Equal(Wifi, _saved);
    }

    [Fact]
    public async Task Senza_dispositivi_cerca_in_rete_e_prova_l_ultimo_indirizzo()
    {
        _saved = "10.0.0.9:5555";
        _adb.Mdns += $"adb-{Usb}-abc\t_adb-tls-connect._tcp\t{Wifi}\nadb-{Usb}-abc\t_adb-tls-pairing._tcp\t192.168.1.20:40000\n";
        await Manager().TickAsync();
        Assert.Equal([$"connect {Wifi}", "connect 10.0.0.9:5555"], _adb.Calls.Where(c => c.StartsWith("connect")));
        Assert.Empty(_states); // si parte già in ricerca
    }
}
