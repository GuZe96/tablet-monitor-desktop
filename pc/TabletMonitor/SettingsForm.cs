using System.Windows.Forms;

namespace TabletMonitor;

/// <summary>Finestra delle impostazioni; la posizione del monitor resta quella ricordata.</summary>
public sealed class SettingsForm : Form
{
    readonly string _path;
    public readonly CheckBox TabletSize = new() { Text = "Usa la risoluzione del tablet", AutoSize = true };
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
        Row("Larghezza", MonitorWidth);
        Row("Altezza", MonitorHeight);
        Row("Fotogrammi al secondo", Fps);
        Row("Bitrate massimo (Mbit/s)", Bitrate);
        var note = new Label { Text = "Le modifiche valgono dal prossimo avvio.", AutoSize = true };
        table.Controls.Add(note);
        table.SetColumnSpan(note, 2);

        var save = new Button { Text = "Salva", DialogResult = DialogResult.OK, AutoSize = true };
        var cancel = new Button { Text = "Annulla", DialogResult = DialogResult.Cancel, AutoSize = true };
        var buttons = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Anchor = AnchorStyles.Right };
        buttons.Controls.AddRange([cancel, save]);
        table.Controls.Add(buttons);
        table.SetColumnSpan(buttons, 2);
        save.Click += (_, _) => Apply();

        Controls.Add(table);
        CancelButton = cancel;
        Text = "Tablet Monitor - Impostazioni";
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

        var devices = new Label { AutoSize = true, Text = "Cerco i dispositivi…" };
        var result = new Label { AutoSize = true, MaximumSize = new(360, 0) };
        async Task Refresh()
        {
            var found = AdbManager.ParseDevices((await adb(["devices", "-l"])).Output);
            devices.Text = found.Count == 0 ? "Nessun tablet trovato" : string.Join('\n', found.Select(Describe));
        }
        // un solo comando alla volta: i pulsanti si spengono finché adb non risponde
        async Task Run(Button button, params string[] args)
        {
            if (args.Any(string.IsNullOrWhiteSpace)) { result.Text = "Compila prima i campi."; return; }
            button.Enabled = false;
            result.Text = "Attendi…";
            try
            {
                var output = (await adb(args)).Output.Trim();
                result.Text = output == "" ? "Nessuna risposta: controlla indirizzo e rete." : output;
                await Refresh();
            }
            catch (Exception e) { result.Text = e.Message; }
            button.Enabled = true;
        }

        Wide(new Label { Text = "Collegamento", AutoSize = true, Font = new(Control.DefaultFont, System.Drawing.FontStyle.Bold) });
        Wide(devices);
        var refresh = Action("Aggiorna elenco");
        refresh.Click += async (_, _) => await Run(refresh, "devices");

        Wide(new Label { AutoSize = true, MaximumSize = new(360, 0), Text = "Sul tablet: Opzioni sviluppatore > Debug wireless. La prima volta: \"Abbina dispositivo con codice\"." });
        var pairAddress = Field("Indirizzo di abbinamento");
        var code = Field("Codice (6 cifre)");
        var pair = Action("Abbina");
        pair.Click += async (_, _) => await Run(pair, "pair", pairAddress.Text.Trim(), code.Text.Trim());
        var address = Field("Indirizzo (IP:porta)");
        var connect = Action("Collega");
        connect.Click += async (_, _) => await Run(connect, "connect", address.Text.Trim());
        Wide(result);

        table.HandleCreated += async (_, _) =>
        {
            try { await Refresh(); }
            catch (Exception e) { devices.Text = e.Message; }
        };
    }

    static string Describe(AdbDevice d) => $"{(d.Usb ? "Cavo USB" : "Wi-Fi")}: {d.Serial} — " + d.State switch
    {
        "device" => "pronto",
        "unauthorized" => "da autorizzare sul tablet",
        "offline" => "non risponde",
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
