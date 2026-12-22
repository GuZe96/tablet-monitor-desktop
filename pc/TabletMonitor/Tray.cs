using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace TabletMonitor;

/// <summary>System tray icon, on its own thread: status, settings, exit.</summary>
public sealed class Tray : IDisposable
{
    readonly Thread _thread;
    readonly ManualResetEventSlim _ready = new();
    SynchronizationContext _ui = null!;
    NotifyIcon _icon = null!;
    ToolStripItem _status = null!;

    /// <summary>To connect the tablet from the settings window.</summary>
    public Func<string[], Task<(bool Ok, string Output)>>? Adb { get; set; }

    public Tray(string settingsPath, Action quit, Action applied)
    {
        _thread = new Thread(() =>
        {
            Application.EnableVisualStyles(); // without it the windows look like Windows 2000
            var menu = new ContextMenuStrip();
            _status = menu.Items.Add("Starting…");
            _status.Enabled = false;
            menu.Items.Add(new ToolStripSeparator());
            SettingsForm? form = null;
            void OpenSettings()
            {
                if (form is { IsDisposed: false }) { form.Activate(); return; }
                using (form = new SettingsForm(settingsPath, Adb))
                    if (form.ShowDialog() == DialogResult.OK) applied();
            }
            menu.Items.Add("Settings", null, (_, _) => OpenSettings());
            menu.Items.Add("Show the log", null, (_, _) =>
                Process.Start("explorer.exe", $"/select,\"{Path.Combine(Path.GetDirectoryName(settingsPath)!, "log.txt")}\""));
            menu.Items.Add("Exit", null, (_, _) => quit());
            _icon = new NotifyIcon { Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath!), Text = "Tablet Monitor", ContextMenuStrip = menu, Visible = true };
            _icon.DoubleClick += (_, _) => OpenSettings();
            _ = menu.Handle; // creates the Windows Forms synchronization context
            _ui = SynchronizationContext.Current!;
            _ready.Set();
            Application.Run();
            _icon.Dispose();
        });
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.IsBackground = true;
        _thread.Start();
        _ready.Wait();
    }

    public void Status(string text) => _ui.Post(_ =>
    {
        _status.Text = $"Tablet Monitor: {text}";
        // the icon accepts 127 characters at most
        _icon.Text = _status.Text[..Math.Min(_status.Text.Length, 127)];
    }, null);

    public void Dispose()
    {
        _ui.Post(_ => Application.ExitThread(), null);
        _thread.Join(2000);
    }
}
