using TabletMonitor;

namespace TabletMonitor.Tests;

public class AdbManagerTests
{
    const string Usb = "T20EEA000032706";
    const string Wifi = "192.168.1.20:37123";

    /// <summary>Fake adb: remembers the commands and keeps the open tunnels per device.</summary>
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
    public void Reads_usb_and_wifi_and_skips_emulators()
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
    public void Picks_usb_before_wifi_and_ignores_devices_not_ready()
    {
        Assert.Equal(Usb, AdbManager.Select([new(Wifi, false, "device"), new(Usb, true, "device")])!.Serial);
        Assert.Equal(Wifi, AdbManager.Select([new(Usb, true, "unauthorized"), new(Wifi, false, "device")])!.Serial);
        Assert.Null(AdbManager.Select([new(Usb, true, "offline")]));
        Assert.Null(AdbManager.Select([]));
    }

    [Fact]
    public async Task Sets_up_the_tablet_only_once()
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
    public async Task Switches_to_wifi_when_unplugged_and_back_to_usb()
    {
        _adb.Devices = [(Usb, "device"), (Wifi, "device")];
        var manager = Manager();
        await manager.TickAsync();
        _adb.Devices = [(Wifi, "device")];
        _adb.Reversed.Clear(); // the USB tunnel dies with the cable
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
    public async Task Reopens_the_tunnel_if_it_disappears()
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
    public async Task Leaves_a_phone_without_the_app_alone()
    {
        _adb.Devices = [("PHONE", "device"), (Usb, "device")];
        _adb.WithoutApp.Add("PHONE");
        await Manager().TickAsync();
        Assert.Equal([Usb], _adb.Reversed);
        Assert.Equal(0, _adb.Starts("PHONE"));
    }

    [Fact]
    public async Task A_refused_key_is_given_again_only_once_until_a_tablet_connects()
    {
        _adb.Devices = [(Usb, "device")];
        var manager = Manager();
        await manager.TickAsync();
        manager.SendKeyAgain();
        await manager.TickAsync();
        Assert.Equal(2, _adb.Starts(Usb));
        manager.SendKeyAgain(); // still refused: something else is wrong
        await manager.TickAsync();
        Assert.Equal(2, _adb.Starts(Usb));
        manager.Connected();
        manager.SendKeyAgain();
        await manager.TickAsync();
        Assert.Equal(3, _adb.Starts(Usb));
        manager.WakeTablet(); // the PC was asleep
        await manager.TickAsync();
        Assert.Equal(4, _adb.Starts(Usb));
    }

    [Fact]
    public async Task Finds_the_tablet_with_the_app_before_the_phone_on_the_cable()
    {
        _adb.WithoutApp.Add("PHONE");
        AdbDevice phone = new("PHONE", true, "device"), tablet = new(Wifi, false, "device");
        Assert.Equal((tablet, true), await AdbManager.FindTablet(_adb.Run, [phone, tablet]));
        Assert.Equal((phone, false), await AdbManager.FindTablet(_adb.Run, [phone]));
        Assert.Null(await AdbManager.FindTablet(_adb.Run, [new(Usb, true, "unauthorized")]));
    }

    [Fact]
    public async Task Finds_the_tablet_that_read_the_qr_code()
    {
        _adb.Mdns += $"tm-abc\t_adb-tls-pairing._tcp\t192.168.1.20:40000\ntm-abc\t_adb-tls-connect._tcp\t{Wifi}\n";
        Assert.Equal("192.168.1.20:40000", await AdbManager.Announced(_adb.Run, "tm-abc", "pairing"));
        Assert.Null(await AdbManager.Announced(_adb.Run, "tm-xyz", "pairing"));
    }

    [Fact]
    public async Task Remembers_the_address_of_a_tablet_found_with_mdns()
    {
        var serial = $"adb-{Usb}-abc._adb-tls-connect._tcp";
        _adb.Devices = [(serial, "device")];
        _adb.Mdns += $"adb-{Usb}-abc\t_adb-tls-connect._tcp\t{Wifi}\n";
        await Manager().TickAsync();
        Assert.Equal(Wifi, _saved);
    }

    [Fact]
    public async Task Without_devices_searches_the_network_and_tries_the_last_address()
    {
        _saved = "10.0.0.9:5555";
        _adb.Mdns += $"adb-{Usb}-abc\t_adb-tls-connect._tcp\t{Wifi}\nadb-{Usb}-abc\t_adb-tls-pairing._tcp\t192.168.1.20:40000\n";
        await Manager().TickAsync();
        Assert.Equal([$"connect {Wifi}", "connect 10.0.0.9:5555"], _adb.Calls.Where(c => c.StartsWith("connect")));
        Assert.Empty(_states); // it already starts out searching
    }
}
