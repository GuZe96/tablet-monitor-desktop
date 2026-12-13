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
        Assert.False(SettingsForm.Status([]).Ok);
        Assert.Contains("Allow", SettingsForm.Status([new("abc", true, "unauthorized")]).Title);
        Assert.Contains("Wi-Fi", SettingsForm.Status([new("1.2.3.4:5", false, "device")]).Title);
    }
}

public class CopyAdbTests
{
    [Fact]
    public void Copies_adb_to_a_fixed_place()
    {
        var root = Directory.CreateTempSubdirectory().FullName;
        try
        {
            var exe = Path.Combine(root, "adb.exe");
            File.WriteAllText(exe, "adb");
            var copy = AdbManager.CopyAdb(exe, Path.Combine(root, "fisso"));
            Assert.Equal(Path.Combine(root, "fisso", "adb.exe"), copy);
            Assert.Equal("adb", File.ReadAllText(copy));
        }
        finally { Directory.Delete(root, true); }
    }
}
