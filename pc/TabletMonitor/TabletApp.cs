using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace TabletMonitor;

/// <summary>The tablet app carried inside the program: installs it and says whether the one on the tablet is another.</summary>
public static class TabletApp
{
    /// <summary>null if the program was built without TabletMonitor.apk.</summary>
    public static byte[]? Carried()
    {
        using var inside = typeof(TabletApp).Assembly.GetManifestResourceStream("TabletMonitor.apk");
        if (inside == null) return null;
        var apk = new byte[inside.Length];
        inside.ReadExactly(apk);
        return apk;
    }

    /// <summary>true if the app on the tablet is not this one; false also when it cannot be told.</summary>
    public static async Task<bool> Differs(Func<string[], Task<(bool Ok, string Output)>> adb, string serial, byte[] apk)
    {
        var path = Regex.Match((await adb(["-s", serial, "shell", "pm", "path", AdbManager.Package])).Output, @"package:(/\S+)");
        if (!path.Success) return false;
        var sum = Regex.Match((await adb(["-s", serial, "shell", "sha256sum", path.Groups[1].Value])).Output, @"^[0-9a-f]{64}\b");
        return sum.Success && sum.Value != Convert.ToHexStringLower(SHA256.HashData(apk));
    }

    /// <summary>Installs over the app that is there, keeping its data, and opens it; returns what to tell the user.</summary>
    public static async Task<string> Install(Func<string[], Task<(bool Ok, string Output)>> adb, string serial, byte[] apk)
    {
        var file = Path.Combine(Path.GetTempPath(), $"TabletMonitor-{Guid.NewGuid():N}.apk");
        try
        {
            await File.WriteAllBytesAsync(file, apk);
            var (ok, output) = await adb(["-s", serial, "install", "-r", file]);
            // the installation closes the app
            if (ok) await adb(["-s", serial, "shell", "am", "start", "-n", $"{AdbManager.Package}/.MainActivity"]);
            return Explain(ok, output);
        }
        finally { File.Delete(file); }
    }

    public static string Explain(bool ok, string output)
    {
        bool Has(string text) => output.Contains(text, StringComparison.OrdinalIgnoreCase);
        if (ok) return "Done: the app is on the tablet and opens by itself.";
        if (Has("VERSION_DOWNGRADE")) return "The tablet already has a newer version of the app.";
        if (Has("UPDATE_INCOMPATIBLE")) return "The app on the tablet was signed by someone else: uninstall it from the tablet, then press again.";
        if (Has("USER_RESTRICTED")) return "The tablet refused: unlock it, allow installing via USB in Developer options and press again.";
        if (Has("INSUFFICIENT_STORAGE")) return "There is not enough free space on the tablet.";
        if (Has("OLDER_SDK")) return "The tablet needs Android 11 or later.";
        return output.Trim() is { Length: > 0 } other ? $"Not installed. {other.Split('\n')[^1]}" : "Not installed: the tablet did not answer in time.";
    }
}
