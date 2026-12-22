using System.Security.Cryptography;
using System.Text;
using TabletMonitor;

namespace TabletMonitor.Tests;

public sealed class SettingsTests : IDisposable
{
    readonly string _path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".json");

    public void Dispose() => File.Delete(_path);

    [Fact]
    public void Without_a_file_the_defaults_apply()
    {
        Assert.Equal(new Settings(), Settings.Load(_path));
        Assert.Equal((60, 20), (new Settings().Fps, new Settings().BitrateMbit));
    }

    [Fact]
    public void A_corrupt_file_gives_defaults_and_is_not_overwritten()
    {
        File.WriteAllText(_path, "{ \"Fps\": ");
        Assert.Equal(new Settings(), Settings.Load(_path));
        Settings.SavePosition(_path, 10, 20);
        Assert.Equal("{ \"Fps\": ", File.ReadAllText(_path));
    }

    [Fact]
    public void Remembers_the_position_without_losing_the_rest()
    {
        File.WriteAllText(_path, "{ \"Fps\": 30 }");
        Settings.SavePosition(_path, -1280, 40);
        Assert.Equal(new Settings { Fps = 30, X = -1280, Y = 40 }, Settings.Load(_path));
    }

    [Fact]
    public void Absurd_values_are_brought_within_limits()
    {
        File.WriteAllText(_path, "{ \"Fps\": 500, \"BitrateMbit\": 0, \"Width\": -5, \"Height\": 800 }");
        var s = Settings.Load(_path);
        Assert.Equal((60, 1, null, null), (s.Fps, s.BitrateMbit, s.Width, s.Height));
    }
}

public sealed class SettingsFormTests : IDisposable
{
    readonly string _path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".json");

    public void Dispose() => File.Delete(_path);

    [Fact]
    public void The_window_saves_the_choices_and_keeps_the_position()
    {
        new Settings { X = -5, Y = 7, Fps = 30 }.Save(_path);
        using var form = new SettingsForm(_path);
        Assert.Equal(0, form.Resolution.SelectedIndex);
        form.MonitorWidth.Value = 1920;
        form.MonitorHeight.Value = 1200;
        form.Bitrate.Value = 8;
        form.Apply();
        Assert.Equal(new Settings { X = -5, Y = 7, Fps = 30, BitrateMbit = 8, Width = 1920, Height = 1200 }, Settings.Load(_path));
    }

    [Fact]
    public void Simple_choices_set_the_numbers_and_back()
    {
        using var form = new SettingsForm(_path);
        form.Quality.SelectedIndex = 2;
        Assert.Equal((30, 8), (form.Fps.Value, form.Bitrate.Value));
        form.Bitrate.Value = 9;
        Assert.Equal(3, form.Quality.SelectedIndex);
        form.Resolution.SelectedIndex = 2;
        Assert.Equal((1920, 1200), (form.MonitorWidth.Value, form.MonitorHeight.Value));
        form.Resolution.SelectedIndex = 0;
        form.Apply();
        Assert.Equal(new Settings { Fps = 30, BitrateMbit = 9 }, Settings.Load(_path));
    }

    [Theory]
    [InlineData("Successfully paired to 1.2.3.4:5 [guid=x]", "Paired")]
    [InlineData("failed to connect to 1.2.3.4:5", "Could not reach")]
    [InlineData("connected to 1.2.3.4:5", "Connected.")]
    [InlineData("Failed: Wrong password or connection was dropped.", "Pairing failed")]
    [InlineData("", "No reply")]
    public void Answers_of_adb_are_put_in_plain_words(string output, string start) =>
        Assert.StartsWith(start, SettingsForm.Friendly(output));

    [Fact]
    public void The_status_says_what_to_do()
    {
        AdbDevice wifi = new("1.2.3.4:5", false, "device");
        Assert.False(SettingsForm.Status([], null).Ok);
        Assert.Contains("Allow", SettingsForm.Status([new("abc", true, "unauthorized")], null).Title);
        Assert.Contains("Wi-Fi", SettingsForm.Status([wifi], (wifi, true)).Title);
        Assert.Contains("missing", SettingsForm.Status([wifi], (wifi, false)).Title);
    }

    [Fact]
    public void A_copy_of_the_main_monitor_is_remembered()
    {
        using (var form = new SettingsForm(_path)) { form.Shows.SelectedIndex = 1; form.Apply(); }
        Assert.True(Settings.Load(_path).CopyMain);
        using var again = new SettingsForm(_path);
        Assert.Equal((1, false), (again.Shows.SelectedIndex, again.Resolution.Enabled));
    }
}

public class AutostartTests
{
    [Fact]
    public void Starts_with_windows_only_when_asked()
    {
        const string Key = @"Software\TabletMonitorTest";
        try
        {
            Assert.Null(Autostart.Get(Key));
            Autostart.Set(true, Key);
            Assert.Equal(Autostart.Command, Autostart.Get(Key));
            Autostart.Set(false, Key);
            Autostart.Set(false, Key); // nothing left to remove
            Assert.Null(Autostart.Get(Key));
        }
        finally { Microsoft.Win32.Registry.CurrentUser.DeleteSubKey(Key, false); }
    }
}

public class QrCodeTests
{
    [Fact]
    public void Draws_the_code_that_android_reads()
    {
        // this very code was read back with ZXing 3.5.0, the library of Android's own settings
        var dark = QrCode.Encode("WIFI:T:ADB;S:tm-abcd2345;P:abcdefgh2345;;");
        var modules = string.Concat(dark.Cast<bool>().Select(d => d ? '1' : '0'));
        Assert.Equal("f2dd98eba02ebc3c29cf5530eb2d462e85411d15eb7b0d772432556b34fa11e5", Convert.ToHexStringLower(SHA256.HashData(Encoding.ASCII.GetBytes(modules))));
    }

    [Fact]
    public void Too_long_a_text_is_refused_instead_of_drawing_a_broken_code() =>
        Assert.Throws<ArgumentException>(() => QrCode.Encode(new string('a', QrCode.MaxBytes + 1)));
}

public class TabletAppTests
{
    static readonly byte[] Apk = [1, 2, 3];
    const string Sum = "039058c6f2c0cb492c533b0a4d14ef77cc0f78abccced5287d84a1a2011cfb81";

    [Theory]
    [InlineData(Sum, false)]
    [InlineData("0000000000000000000000000000000000000000000000000000000000000000", true)]
    [InlineData("sha256sum: Permission denied", false)] // it cannot be told: no update is offered
    public async Task Tells_whether_the_tablet_has_another_app(string sum, bool differs) =>
        Assert.Equal(differs, await TabletApp.Differs(args => Task.FromResult((true, args.Contains("pm")
            ? "package:/data/app/~~a==/it.tabletmonitor-b==/base.apk\r\n" : $"{sum}  /data/app/base.apk\n")), "T", Apk));

    [Fact]
    public async Task Installs_then_opens_the_app_and_leaves_no_file()
    {
        List<string[]> calls = [];
        byte[]? sent = null;
        var said = await TabletApp.Install(args =>
        {
            calls.Add(args);
            if (args.Contains("install")) sent = File.ReadAllBytes(args[^1]);
            return Task.FromResult((true, "Success"));
        }, "T", Apk);
        Assert.StartsWith("Done", said);
        Assert.Equal(Apk, sent);
        Assert.False(File.Exists(calls[0][^1]));
        Assert.Contains("it.tabletmonitor/.MainActivity", calls[1]);
    }

    [Theory]
    [InlineData("Failure [INSTALL_FAILED_VERSION_DOWNGRADE: x]", "newer")]
    [InlineData("Failure [INSTALL_FAILED_UPDATE_INCOMPATIBLE: x]", "uninstall")]
    [InlineData("", "in time")]
    public void A_failed_installation_is_put_in_plain_words(string output, string word) =>
        Assert.Contains(word, TabletApp.Explain(false, output));
}

public class CopyAdbTests
{
    [Fact]
    public void Without_adb_inside_nothing_is_written()
    {
        var folder = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        Assert.Null(AdbManager.ExtractAdb(folder, typeof(CopyAdbTests).Assembly));
        Assert.False(Directory.Exists(folder));
    }
}
