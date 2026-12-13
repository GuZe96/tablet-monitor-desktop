using TabletMonitor;

namespace TabletMonitor.Tests;

public sealed class SettingsTests : IDisposable
{
    readonly string _path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".json");

    public void Dispose() => File.Delete(_path);

    [Fact]
    public void Senza_file_valgono_i_predefiniti()
    {
        Assert.Equal(new Settings(), Settings.Load(_path));
        Assert.Equal((60, 20), (new Settings().Fps, new Settings().BitrateMbit));
    }

    [Fact]
    public void File_corrotto_da_i_predefiniti_e_non_viene_sovrascritto()
    {
        File.WriteAllText(_path, "{ \"Fps\": ");
        Assert.Equal(new Settings(), Settings.Load(_path));
        Settings.SavePosition(_path, 10, 20);
        Assert.Equal("{ \"Fps\": ", File.ReadAllText(_path));
    }

    [Fact]
    public void Ricorda_la_posizione_senza_perdere_il_resto()
    {
        File.WriteAllText(_path, "{ \"Fps\": 30 }");
        Settings.SavePosition(_path, -1280, 40);
        Assert.Equal(new Settings { Fps = 30, X = -1280, Y = 40 }, Settings.Load(_path));
    }

    [Fact]
    public void Valori_assurdi_vengono_riportati_nei_limiti()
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
    public void La_finestra_salva_le_scelte_e_non_perde_la_posizione()
    {
        new Settings { X = -5, Y = 7, Fps = 30 }.Save(_path);
        using var form = new SettingsForm(_path);
        Assert.True(form.TabletSize.Checked);
        form.TabletSize.Checked = false;
        form.MonitorWidth.Value = 1920;
        form.MonitorHeight.Value = 1200;
        form.Bitrate.Value = 8;
        form.Apply();
        Assert.Equal(new Settings { X = -5, Y = 7, Fps = 30, BitrateMbit = 8, Width = 1920, Height = 1200 }, Settings.Load(_path));
    }
}

public class CopyAdbTests
{
    [Fact]
    public void Copia_adb_in_un_posto_fisso()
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
