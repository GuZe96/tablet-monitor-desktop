using System.Text;
using Xunit;

namespace TabletMonitor.Tests;

public class DriverInstallerTests
{
    [Fact]
    public void The_program_carries_the_driver_script_and_it_fits_on_a_command_line()
    {
        var arguments = DriverInstaller.Arguments();
        var script = Encoding.Unicode.GetString(Convert.FromBase64String(arguments.Split(' ')[^1]));

        Assert.Contains("MttVDD", script);
        Assert.True(arguments.Length < 32000, $"{arguments.Length} characters");
    }
}
