using System.Drawing;
using System.Xml.Linq;
using TabletMonitor;

namespace TabletMonitor.Tests;

public class VirtualDisplayTests
{
    const string Xml = """
        <?xml version='1.0' encoding='utf-8'?>
        <vdd_settings>
            <!-- comment -->
            <monitors><count>1</count></monitors>
            <global><g_refresh_rate>60</g_refresh_rate></global>
            <resolutions>
                <resolution><width>1920</width><height>1080</height><refresh_rate>30</refresh_rate></resolution>
            </resolutions>
        </vdd_settings>
        """;

    [Fact]
    public void Adds_the_resolution_without_losing_the_rest()
    {
        var result = VirtualDisplay.AddResolution(Xml, 1280, 800, 60);

        var root = XDocument.Parse(result).Root!;
        var sizes = root.Element("resolutions")!.Elements("resolution")
            .Select(r => ((int)r.Element("width")!, (int)r.Element("height")!, (int)r.Element("refresh_rate")!));
        Assert.Equal([(1920, 1080, 30), (1280, 800, 60)], sizes);
        Assert.Contains("<!-- comment -->", result);
        Assert.StartsWith("<?xml", result);
    }

    [Theory]
    [InlineData(30)] // frequency written inside the resolution
    [InlineData(60)] // global frequency
    public void Does_not_duplicate_an_existing_resolution(int fps) =>
        Assert.Equal(Xml, VirtualDisplay.AddResolution(Xml, 1920, 1080, fps));

    [Fact]
    public void Recreates_a_missing_configuration_without_overwriting_an_existing_one()
    {
        var root = Directory.CreateTempSubdirectory().FullName;
        try
        {
            var original = Path.Combine(root, "original.xml");
            var settings = Path.Combine(root, "folder", "vdd_settings.xml");
            Assert.Throws<InvalidOperationException>(() => VirtualDisplay.RestoreSettings(settings, original));

            File.WriteAllText(original, Xml);
            Assert.True(VirtualDisplay.RestoreSettings(settings, original));
            Assert.Equal(Xml, File.ReadAllText(settings));

            File.WriteAllText(settings, "modified");
            Assert.False(VirtualDisplay.RestoreSettings(settings, original));
            Assert.Equal("modified", File.ReadAllText(settings));
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public void The_default_position_is_right_of_the_rightmost_monitor() =>
        Assert.Equal(new Point(-1080, -476), VirtualDisplay.DefaultPosition(
            [new(-3000, 0, 800, 600), new(-2160, -476, 1080, 1920)]));
}
