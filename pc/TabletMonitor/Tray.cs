using System.Drawing;
using System.Windows.Forms;

namespace TabletMonitor;

/// <summary>Icona nella barra di sistema, su un suo thread: stato, impostazioni, uscita.</summary>
public sealed class Tray : IDisposable
{
    readonly Thread _thread;
    readonly ManualResetEventSlim _ready = new();
    SynchronizationContext _ui = null!;
    NotifyIcon _icon = null!;
    ToolStripItem _status = null!;

    /// <summary>Per collegare il tablet dalla finestra delle impostazioni.</summary>
    public Func<string[], Task<(bool Ok, string Output)>>? Adb { get; set; }

    public Tray(string settingsPath, Action quit)
    {
        _thread = new Thread(() =>
        {
            var menu = new ContextMenuStrip();
            _status = menu.Items.Add("Avvio…");
            _status.Enabled = false;
            menu.Items.Add(new ToolStripSeparator());
            SettingsForm? form = null;
            menu.Items.Add("Impostazioni", null, (_, _) =>
            {
                if (form is { IsDisposed: false }) { form.Activate(); return; }
                using (form = new SettingsForm(settingsPath, Adb)) form.ShowDialog();
            });
            menu.Items.Add("Esci", null, (_, _) => quit());
            _icon = new NotifyIcon { Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath!), Text = "Tablet Monitor", ContextMenuStrip = menu, Visible = true };
            _ = menu.Handle; // crea il contesto di sincronizzazione di Windows Forms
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
        // l'icona accetta al massimo 127 caratteri
        _icon.Text = _status.Text[..Math.Min(_status.Text.Length, 127)];
    }, null);

    public void Dispose()
    {
        _ui.Post(_ => Application.ExitThread(), null);
        _thread.Join(2000);
    }
}
