using System.Drawing;
using System.Xml.Linq;
using TabletMonitor;

namespace TabletMonitor.Tests;

public class VirtualDisplayTests
{
    const string Xml = """
        <?xml version='1.0' encoding='utf-8'?>
        <vdd_settings>
            <!-- commento -->
            <monitors><count>1</count></monitors>
            <global><g_refresh_rate>60</g_refresh_rate></global>
            <resolutions>
                <resolution><width>1920</width><height>1080</height><refresh_rate>30</refresh_rate></resolution>
            </resolutions>
        </vdd_settings>
        """;

    [Fact]
    public void Aggiunge_la_risoluzione_senza_perdere_il_resto()
    {
        var result = VirtualDisplay.AddResolution(Xml, 1280, 800, 60);

        var root = XDocument.Parse(result).Root!;
        var sizes = root.Element("resolutions")!.Elements("resolution")
            .Select(r => ((int)r.Element("width")!, (int)r.Element("height")!, (int)r.Element("refresh_rate")!));
        Assert.Equal([(1920, 1080, 30), (1280, 800, 60)], sizes);
        Assert.Contains("<!-- commento -->", result);
        Assert.StartsWith("<?xml", result);
    }

    [Theory]
    [InlineData(30)] // frequenza scritta nella risoluzione
    [InlineData(60)] // frequenza globale
    public void Non_duplica_una_risoluzione_gia_presente(int fps) =>
        Assert.Equal(Xml, VirtualDisplay.AddResolution(Xml, 1920, 1080, fps));

    [Fact]
    public void Ricrea_la_configurazione_mancante_senza_sovrascrivere_quella_presente()
    {
        var root = Directory.CreateTempSubdirectory().FullName;
        try
        {
            var original = Path.Combine(root, "originale.xml");
            var settings = Path.Combine(root, "cartella", "vdd_settings.xml");
            Assert.Throws<InvalidOperationException>(() => VirtualDisplay.RestoreSettings(settings, original));

            File.WriteAllText(original, Xml);
            Assert.True(VirtualDisplay.RestoreSettings(settings, original));
            Assert.Equal(Xml, File.ReadAllText(settings));

            File.WriteAllText(settings, "modificato");
            Assert.False(VirtualDisplay.RestoreSettings(settings, original));
            Assert.Equal("modificato", File.ReadAllText(settings));
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public void La_posizione_predefinita_e_a_destra_del_monitor_piu_a_destra() =>
        Assert.Equal(new Point(-1080, -476), VirtualDisplay.DefaultPosition(
            [new(-3000, 0, 800, 600), new(-2160, -476, 1080, 1920)]));
}
