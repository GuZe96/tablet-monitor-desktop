using System.Windows.Forms;

namespace TabletMonitor;

/// <summary>Finestra delle impostazioni; la posizione del monitor resta quella ricordata.</summary>
public sealed class SettingsForm : Form
{
    readonly string _path;
    public readonly CheckBox TabletSize = new() { Text = "Use the tablet resolution", AutoSize = true };
    public readonly NumericUpDown MonitorWidth = Number(640, 7680);
    public readonly NumericUpDown MonitorHeight = Number(480, 4320);
    public readonly NumericUpDown Fps = Number(1, 60);
    public readonly NumericUpDown Bitrate = Number(1, 200);

    /// <param name="adb">null senza adb: la parte di collegamento non compare.</param>
    public SettingsForm(string path, Func<string[], Task<(bool Ok, string Output)>>? adb = null)
    {
        _path = path;
        var s = Settings.Load(path);
        TabletSize.Checked = s.Width is null;
        MonitorWidth.Value = s.Width ?? 1280;
        MonitorHeight.Value = s.Height ?? 800;
        Fps.Value = s.Fps;
        Bitrate.Value = s.BitrateMbit;
        TabletSize.CheckedChanged += (_, _) => MonitorWidth.Enabled = MonitorHeight.Enabled = !TabletSize.Checked;
        MonitorWidth.Enabled = MonitorHeight.Enabled = !TabletSize.Checked;

        var table = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Padding = new(12) };
        void Row(string label, Control field)
        {
            table.Controls.Add(new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left });
            table.Controls.Add(field);
        }
        if (adb != null) AddConnection(table, adb);
        table.Controls.Add(TabletSize);
        table.SetColumnSpan(TabletSize, 2);
        Row("Width", MonitorWidth);
        Row("Height", MonitorHeight);
        Row("Frames per second", Fps);
        Row("Maximum bitrate (Mbit/s)", Bitrate);
        var note = new Label { Text = "Changes apply from the next start.", AutoSize = true };
        table.Controls.Add(note);
        table.SetColumnSpan(note, 2);

        var save = new Button { Text = "Save", DialogResult = DialogResult.OK, AutoSize = true };
        var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, AutoSize = true };
        var buttons = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Anchor = AnchorStyles.Right };
        buttons.Controls.AddRange([cancel, save]);
        table.Controls.Add(buttons);
        table.SetColumnSpan(buttons, 2);
        save.Click += (_, _) => Apply();

        Controls.Add(table);
        CancelButton = cancel;
        Text = "Tablet Monitor - Settings";
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
    }

    static void AddConnection(TableLayoutPanel table, Func<string[], Task<(bool Ok, string Output)>> adb)
    {
        void Wide(Control c) { table.Controls.Add(c); table.SetColumnSpan(c, 2); }
        TextBox Field(string label)
        {
            var box = new TextBox { Width = 180 };
            table.Controls.Add(new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left });
            table.Controls.Add(box);
            return box;
        }
        Button Action(string text)
        {
            var button = new Button { Text = text, AutoSize = true, Anchor = AnchorStyles.Right };
            Wide(button);
            return button;
        }

        var devices = new Label { AutoSize = true, Text = "Looking for devices…" };
        var result = new Label { AutoSize = true, MaximumSize = new(360, 0) };
        async Task Refresh()
        {
            var found = AdbManager.ParseDevices((await adb(["devices", "-l"])).Output);
            devices.Text = found.Count == 0 ? "No tablet found" : string.Join('\n', found.Select(Describe));
        }
        // un solo comando alla volta: i pulsanti si spengono finché adb not responding
        async Task Run(Button button, params string[] args)
        {
            if (args.Any(string.IsNullOrWhiteSpace)) { result.Text = "Fill in the fields first."; return; }
            button.Enabled = false;
            result.Text = "Please wait…";
            try
            {
                var output = (await adb(args)).Output.Trim();
                result.Text = output == "" ? "No reply: check the address and the network." : output;
                await Refresh();
            }
            catch (Exception e) { result.Text = e.Message; }
            button.Enabled = true;
        }

        Wide(new Label { Text = "Connection", AutoSize = true, Font = new(Control.DefaultFont, System.Drawing.FontStyle.Bold) });
        Wide(devices);
        var refresh = Action("Refresh list");
        refresh.Click += async (_, _) => await Run(refresh, "devices");

        Wide(new Label { AutoSize = true, MaximumSize = new(360, 0), Text = "On the tablet: Developer options > Wireless debugging. The first time: \"Pair device with pairing code\"." });
        var pairAddress = Field("Pairing address");
        var code = Field("Code (6 digits)");
        var pair = Action("Pair");
        pair.Click += async (_, _) => await Run(pair, "pair", pairAddress.Text.Trim(), code.Text.Trim());
        var address = Field("Address (IP:port)");
        var connect = Action("Connect");
        connect.Click += async (_, _) => await Run(connect, "connect", address.Text.Trim());
        Wide(result);

        table.HandleCreated += async (_, _) =>
        {
            try { await Refresh(); }
            catch (Exception e) { devices.Text = e.Message; }
        };
    }

    static string Describe(AdbDevice d) => $"{(d.Usb ? "USB cable" : "Wi-Fi")}: {d.Serial} — " + d.State switch
    {
        "device" => "ready",
        "unauthorized" => "authorize it on the tablet",
        "offline" => "not responding",
        var other => other,
    };

    public void Apply() => (Settings.Load(_path) with
    {
        Width = TabletSize.Checked ? null : (int)MonitorWidth.Value,
        Height = TabletSize.Checked ? null : (int)MonitorHeight.Value,
        Fps = (int)Fps.Value,
        BitrateMbit = (int)Bitrate.Value,
    }).Save(_path);

    static NumericUpDown Number(int min, int max) => new() { Minimum = min, Maximum = max, Value = min };
}
