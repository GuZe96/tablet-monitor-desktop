using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using System.Windows.Forms;

namespace TabletMonitor;

/// <summary>Installs the virtual monitor driver with scripts\install-driver.ps1, carried inside the program.</summary>
public static class DriverInstaller
{
    const string Title = "Tablet Monitor";

    /// <summary>Asks, installs as administrator and says how it went.</summary>
    public static void Offer()
    {
        if (MessageBox.Show("The virtual monitor is not installed. Install it now?\n\n" +
                "Windows will ask for administrator permission. It takes about a minute and needs an internet connection.",
                Title, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            return;
        try
        {
            using var elevated = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, "--install-driver")
                { UseShellExecute = true, Verb = "runas" })!;
            elevated.WaitForExit();
            if (elevated.ExitCode != 0)
                Show($"The virtual monitor was not installed. Details are in {Path.GetTempPath()}install-driver.log\n\n" +
                    "If they mention System Protection, turn it on (search for \"restore point\" in the Start menu) " +
                    "and open Tablet Monitor again.", MessageBoxIcon.Warning);
            else if (VirtualDisplay.Installed())
                Show("The virtual monitor is installed.", MessageBoxIcon.Information);
            else
                Show("Restart the PC to finish installing the virtual monitor.", MessageBoxIcon.Information);
        }
        catch (Win32Exception e) // permission refused
        {
            Console.WriteLine($"Driver not installed: {e.Message}");
        }
    }

    static void Show(string text, MessageBoxIcon icon) => MessageBox.Show(text, Title, MessageBoxButtons.OK, icon);

    /// <summary>Runs in the elevated copy of the program; returns the script's exit code.</summary>
    public static int Run()
    {
        // the script goes on the command line: a file in a folder the user can write could be swapped
        using var powershell = Process.Start(new ProcessStartInfo(
            Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"), Arguments())
            { UseShellExecute = false })!;
        powershell.WaitForExit();
        return powershell.ExitCode;
    }

    public static string Arguments()
    {
        using var reader = new StreamReader(typeof(DriverInstaller).Assembly.GetManifestResourceStream("install-driver.ps1")!);
        return "-NoProfile -EncodedCommand " + Convert.ToBase64String(Encoding.Unicode.GetBytes(reader.ReadToEnd()));
    }
}
