using System.Drawing;
using System.Security.Cryptography;
using System.Windows.Forms;

namespace TabletMonitor;

/// <summary>Settings window; the monitor position stays the remembered one.</summary>
public sealed class SettingsForm : Form
{
    const int TextWidth = 420;

    static readonly Size[] Sizes = [new(1280, 800), new(1920, 1200), new(2560, 1600)];
    static readonly (string Name, int Fps, int Mbit)[] Qualities =
        [("Best picture", 60, 40), ("Balanced (recommended)", 60, 20), ("Light, for weak Wi-Fi", 30, 8)];

    readonly string _path;
    bool _syncing;

    /// <summary>0 = extra monitor, 1 = copy of the main one.</summary>
    public readonly ComboBox Shows = Choice(["An extra monitor (recommended)", "A copy of the main monitor"]);
    /// <summary>0 = same as the tablet, then <c>Sizes</c>, last = custom.</summary>
    public readonly ComboBox Resolution = Choice(["Same as the tablet (recommended)", .. Sizes.Select(s => $"{s.Width} x {s.Height}"), "Custom (see Advanced)"]);
    /// <summary><c>Qualities</c>, last = custom.</summary>
    public readonly ComboBox Quality = Choice([.. Qualities.Select(q => q.Name), "Custom (see Advanced)"]);
    public readonly NumericUpDown MonitorWidth = Number(640, 7680);
    public readonly NumericUpDown MonitorHeight = Number(480, 4320);
    public readonly NumericUpDown Fps = Number(1, 60);
    public readonly NumericUpDown Bitrate = Number(1, 200);
    public readonly CheckBox Startup = new() { Text = "Start with Windows", AutoSize = true, Margin = new(3, 14, 3, 3) };

    /// <param name="adb">null without adb: the connection sections are not shown.</param>
    public SettingsForm(string path, Func<string[], Task<(bool Ok, string Output)>>? adb = null)
    {
        _path = path;
        var s = Settings.Load(path);
        MonitorWidth.Value = s.Width ?? 1280;
        MonitorHeight.Value = s.Height ?? 800;
        Fps.Value = s.Fps;
        Bitrate.Value = s.BitrateMbit;
        Resolution.SelectedIndex = s.Width is null ? 0 : SizeIndex();
        Quality.SelectedIndex = QualityIndex();
        // the copy always has the shape of the main monitor
        Shows.SelectedIndexChanged += (_, _) => Resolution.Enabled = MonitorWidth.Enabled = MonitorHeight.Enabled = Shows.SelectedIndex == 0;
        Shows.SelectedIndex = s.CopyMain ? 1 : 0;
        var starts = Autostart.Get();
        Startup.Checked = string.Equals(starts, Autostart.Command, StringComparison.OrdinalIgnoreCase);
        if (starts != null && !Startup.Checked) Startup.Text += " (now another copy of the program does: tick to use this one)";

        Resolution.SelectedIndexChanged += (_, _) => Sync(() =>
        {
            if (Resolution.SelectedIndex is var i && i >= 1 && i <= Sizes.Length)
                (MonitorWidth.Value, MonitorHeight.Value) = (Sizes[i - 1].Width, Sizes[i - 1].Height);
        });
        Quality.SelectedIndexChanged += (_, _) => Sync(() =>
        {
            if (Quality.SelectedIndex < Qualities.Length)
                (Fps.Value, Bitrate.Value) = (Qualities[Quality.SelectedIndex].Fps, Qualities[Quality.SelectedIndex].Mbit);
        });
        MonitorWidth.ValueChanged += (_, _) => Sync(() => Resolution.SelectedIndex = SizeIndex());
        MonitorHeight.ValueChanged += (_, _) => Sync(() => Resolution.SelectedIndex = SizeIndex());
        Fps.ValueChanged += (_, _) => Sync(() => Quality.SelectedIndex = QualityIndex());
        Bitrate.ValueChanged += (_, _) => Sync(() => Quality.SelectedIndex = QualityIndex());

        var page = Column();
        page.Padding = new(20, 14, 20, 14);
        if (adb != null) AddConnection(page, adb);

        page.Controls.Add(Heading("Screen"));
        page.Controls.Add(Fields(("The tablet is", Shows), ("Resolution", Resolution), ("Quality", Quality)));
        AddHidden(page, "Advanced", Fields(("Width", MonitorWidth), ("Height", MonitorHeight),
            ("Frames per second", Fps), ("Maximum bitrate (Mbit/s)", Bitrate)));
        page.Controls.Add(Startup);

        var save = new Button { Text = "Save and apply", DialogResult = DialogResult.OK, AutoSize = true, Padding = new(10, 3, 10, 3) };
        var close = new Button { Text = "Close", DialogResult = DialogResult.Cancel, AutoSize = true, Padding = new(10, 3, 10, 3) };
        var buttons = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Anchor = AnchorStyles.Right, Margin = new(0, 18, 0, 0) };
        buttons.Controls.AddRange([close, save]);
        page.Controls.Add(buttons);
        bool startup = Startup.Checked;
        save.Click += (_, _) =>
        {
            Apply();
            if (Startup.Checked != startup) Autostart.Set(Startup.Checked);
        };

        Controls.Add(page);
        AcceptButton = save;
        CancelButton = close;
        Text = "Tablet Monitor - Settings";
        Font = new("Segoe UI", 10);
        BackColor = Color.White;
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        // with everything open it can be taller than a small or zoomed screen
        AutoScroll = true;
        MaximumSize = new(2000, Screen.FromPoint(Cursor.Position).WorkingArea.Height);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
    }

    void AddConnection(TableLayoutPanel page, Func<string[], Task<(bool Ok, string Output)>> adb)
    {
        var status = new Label { AutoSize = true, Font = new("Segoe UI", 14, FontStyle.Bold), Text = "● Looking for your tablet…", ForeColor = Color.DarkOrange };
        var hint = Note("");
        page.Controls.Add(status);
        page.Controls.Add(hint);

        Button Action(string text) => new() { Text = text, AutoSize = true, Padding = new(10, 3, 10, 3) };
        // one command at a time: the button is disabled until adb answers
        static async Task Run(Button button, Label result, Func<Task<string>> command)
        {
            button.Enabled = false;
            result.Text = "Please wait…";
            try { result.Text = await command(); }
            catch (Exception e) { result.Text = e.Message; }
            button.Enabled = true;
        }

        var apk = TabletApp.Carried();
        string? tablet = null, compared = null; // the device to install on, and the one whose app has been compared
        var install = Action("");
        var installed = Note("");
        install.Visible = false;
        install.Click += async (_, _) =>
        {
            await Run(install, installed, () => TabletApp.Install(adb, tablet!, apk!));
            compared = null;
        };
        page.Controls.Add(install);
        page.Controls.Add(installed);

        page.Controls.Add(Heading("Connect your tablet"));
        var cable = new RadioButton { Text = "With a cable", AutoSize = true, Checked = true };
        var wireless = new RadioButton { Text = "Without a cable (Wi-Fi)", AutoSize = true };
        var choice = new FlowLayoutPanel { AutoSize = true, Margin = new(0) };
        choice.Controls.AddRange([cable, wireless]);
        page.Controls.Add(choice);

        var cableSteps = Note("1. On the tablet turn on USB debugging (Developer options).\n" +
            "2. Plug the tablet into the PC.\n" +
            "3. On the tablet tap Allow, ticking \"Always allow from this computer\".\n" +
            "That's all: it connects by itself.");
        page.Controls.Add(cableSteps);

        var wifi = Column();
        wifi.Visible = false;
        page.Controls.Add(wifi);
        wireless.CheckedChanged += (_, _) => (cableSteps.Visible, wifi.Visible) = (!wireless.Checked, wireless.Checked);

        var result = Note("");
        async Task Send(Button button, params string[] args)
        {
            if (args.Any(string.IsNullOrWhiteSpace)) result.Text = "Fill in the boxes first.";
            else await Run(button, result, async () => Friendly((await adb(args)).Output));
        }

        // the tablet reads name and password here, then announces itself on the network with that name
        const string Letters = "abcdefghijkmnpqrstuvwxyz23456789";
        var pairName = "tm-" + RandomNumberGenerator.GetString(Letters, 8);
        var password = RandomNumberGenerator.GetString(Letters, 12);
        string? answered = null;
        async Task PairByQr()
        {
            if (await AdbManager.Announced(adb, pairName, "pairing") is not { } found || found == answered) return;
            answered = found;
            result.Text = "Please wait…";
            result.Text = Friendly((await adb(["pair", found, password])).Output);
        }
        wifi.Controls.Add(Note("PC and tablet must be on the same Wi-Fi.\n" +
            "1. On the tablet open Developer options > Wireless debugging.\n" +
            "2. Tap \"Pair device with QR code\" and point the tablet at this:"));
        var qr = new PictureBox { Image = QrCode.Draw($"WIFI:T:ADB;S:{pairName};P:{password};;", 8), Size = new(220, 220), SizeMode = PictureBoxSizeMode.Zoom, AccessibleName = "QR code to pair the tablet" };
        qr.Disposed += (_, _) => qr.Image.Dispose();
        wifi.Controls.Add(qr);
        wifi.Controls.Add(result);

        var pairAddress = new TextBox { Width = 200, PlaceholderText = "192.168.1.20:37123" };
        var code = new TextBox { Width = 200, PlaceholderText = "123456" };
        var pair = Action("Pair");
        pair.Click += async (_, _) => await Send(pair, "pair", pairAddress.Text.Trim(), code.Text.Trim());
        var typed = Column();
        typed.Controls.Add(Note("Tap \"Pair device with pairing code\", leave that box open, copy here what it shows and press Pair."));
        typed.Controls.Add(Fields(("Address", pairAddress), ("Code", code)));
        typed.Controls.Add(pair);
        AddHidden(wifi, "The camera does not read it? Type a code", typed);

        var address = new TextBox { Width = 200, PlaceholderText = "192.168.1.20:41555" };
        var connect = Action("Connect");
        connect.Click += async (_, _) => await Send(connect, "connect", address.Text.Trim());
        var manual = Column();
        manual.Controls.Add(Note("Type the address shown on the main Wireless debugging screen (not the pairing box)."));
        manual.Controls.Add(Fields(("Address", address)));
        manual.Controls.Add(connect);
        AddHidden(wifi, "Paired but it does not connect?", manual);

        var timer = new System.Windows.Forms.Timer { Interval = 2000 };
        bool busy = false;
        async Task Look()
        {
            if (busy) return;
            busy = true;
            try
            {
                var devices = AdbManager.ParseDevices((await adb(["devices", "-l"])).Output);
                var found = await AdbManager.FindTablet(adb, devices);
                var (ok, title, advice) = Status(devices, found);
                bool other = false;
                if (install.Enabled && apk != null && found is (var device, var hasApp))
                {
                    tablet = device.Serial;
                    other = hasApp && (compared == tablet ? install.Visible : await TabletApp.Differs(adb, tablet, apk));
                    compared = hasApp ? tablet : null;
                }
                if (IsDisposed) return;
                status.Text = $"● {title}";
                status.ForeColor = ok ? Color.SeaGreen : Color.DarkOrange;
                hint.Text = advice;
                if (install.Enabled)
                {
                    install.Visible = apk != null && found != null && (other || !found.Value.HasApp);
                    install.Text = other ? "Update the app on the tablet" : "Install the app on the tablet";
                }
                if (wifi.Visible) await PairByQr();
            }
            catch (Exception e) { hint.Text = e.Message; }
            finally { busy = false; }
        }
        timer.Tick += async (_, _) => await Look();
        page.HandleCreated += async (_, _) => { timer.Start(); await Look(); };
        Disposed += (_, _) => timer.Dispose();
    }

    /// <summary>What adb sees, in words: whether it is fine and what to do.</summary>
    public static (bool Ok, string Title, string Hint) Status(IReadOnlyList<AdbDevice> devices, (AdbDevice Device, bool HasApp)? found)
    {
        if (found is (var ready, var hasApp))
            return hasApp
                ? (true, ready.Usb ? "Tablet connected by cable" : "Tablet connected via Wi-Fi",
                    "If the tablet still says \"Waiting for your PC\", open Tablet Monitor on it.")
                : (false, "The app is missing on the tablet", "The tablet is connected, but it needs the Tablet Monitor app.");
        if (devices.Any(d => d.State == "unauthorized"))
            return (false, "Allow this PC on the tablet", "Unlock the tablet and tap Allow on the USB debugging message.");
        if (devices.Count > 0)
            return (false, "The tablet is not responding", "On the tablet turn debugging off and on again, or unplug and plug the cable.");
        return (false, "Looking for your tablet…", "Follow the steps below.");
    }

    /// <summary>The answer of <c>adb pair</c> or <c>adb connect</c> without the jargon.</summary>
    public static string Friendly(string output)
    {
        bool Has(string text) => output.Contains(text, StringComparison.OrdinalIgnoreCase);
        if (Has("Successfully paired")) return "Paired. The tablet should connect in a few seconds.";
        if (Has("failed to connect") || Has("cannot connect"))
            return "Could not reach the tablet. Check the address, that it is on the same Wi-Fi and that Wireless debugging is on.";
        if (Has("connected to")) return "Connected.";
        if (Has("Failed") || Has("error"))
            return "Pairing failed. Copy the address and code again: they change every time you open the box.";
        return output.Trim() is { Length: > 0 } other ? other : "No reply: check the address and the network.";
    }

    public void Apply()
    {
        bool tabletSize = Resolution.SelectedIndex == 0;
        (Settings.Load(_path) with
        {
            Width = tabletSize ? null : (int)MonitorWidth.Value,
            Height = tabletSize ? null : (int)MonitorHeight.Value,
            Fps = (int)Fps.Value,
            BitrateMbit = (int)Bitrate.Value,
            CopyMain = Shows.SelectedIndex == 1,
        }).Save(_path);
    }

    int SizeIndex() => Array.IndexOf(Sizes, new Size((int)MonitorWidth.Value, (int)MonitorHeight.Value)) is >= 0 and var i
        ? i + 1 : Sizes.Length + 1;

    int QualityIndex() => Array.FindIndex(Qualities, q => q.Fps == Fps.Value && q.Mbit == Bitrate.Value) is >= 0 and var i
        ? i : Qualities.Length;

    /// <summary>A change made by one control to another must not bounce back.</summary>
    void Sync(Action change)
    {
        if (_syncing) return;
        _syncing = true;
        change();
        _syncing = false;
    }

    static TableLayoutPanel Column() => new() { ColumnCount = 1, AutoSize = true, Margin = new(0) };

    static Label Heading(string text) => new() { Text = text, AutoSize = true, Font = new("Segoe UI", 11, FontStyle.Bold), Margin = new(3, 16, 3, 6) };

    static Label Note(string text) => new() { Text = text, AutoSize = true, MaximumSize = new(TextWidth, 0), Margin = new(3, 3, 3, 8) };

    static TableLayoutPanel Fields(params (string Label, Control Field)[] rows)
    {
        var table = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Margin = new(0) };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 180));
        foreach (var (label, field) in rows)
        {
            table.Controls.Add(new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left });
            table.Controls.Add(field);
        }
        return table;
    }

    /// <summary>A link that shows and hides what most people never need.</summary>
    static void AddHidden(TableLayoutPanel parent, string title, Control content)
    {
        var link = new LinkLabel { Text = $"▸ {title}", AutoSize = true, LinkBehavior = LinkBehavior.HoverUnderline, Margin = new(3, 8, 3, 4) };
        bool open = false;
        content.Visible = false;
        link.LinkClicked += (_, _) =>
        {
            open = !open;
            content.Visible = open;
            link.Text = $"{(open ? '▾' : '▸')} {title}";
        };
        parent.Controls.Add(link);
        parent.Controls.Add(content);
    }

    static ComboBox Choice(string[] items)
    {
        var box = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 240 };
        box.Items.AddRange(items);
        return box;
    }

    static NumericUpDown Number(int min, int max) => new() { Minimum = min, Maximum = max, Value = min, Width = 100 };
}
