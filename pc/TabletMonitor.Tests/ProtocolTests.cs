using TabletMonitor;

namespace TabletMonitor.Tests;

// Same vectors as android/.../ProtocolTest.kt (docs/protocol-vectors.md).
public class ProtocolTests
{
    const string Ping1 = "00000008050000000000000001";
    const string HelloHex = "000100000A000000064000000140003C01000102030405060708090A0B0C0D0E0F";

    static Task<Message?> Read(byte[] bytes) => Protocol.ReadAsync(new MemoryStream(bytes), default).AsTask();

    [Fact]
    public async Task Writes_a_ping()
    {
        var ms = new MemoryStream();
        await Protocol.WriteAsync(ms, MsgType.Ping, new byte[] { 0, 0, 0, 0, 0, 0, 0, 1 }, default);
        Assert.Equal(Ping1, Convert.ToHexString(ms.ToArray()));
    }

    [Fact]
    public async Task Reads_a_ping()
    {
        var m = await Read(Convert.FromHexString(Ping1));
        Assert.Equal(MsgType.Ping, m!.Type);
        Assert.Equal("0000000000000001", Convert.ToHexString(m.Payload));
    }

    [Fact]
    public void Decodes_hello()
    {
        var h = Hello.Parse(Convert.FromHexString(HelloHex));
        Assert.Equal((1, 2560, 1600, 320, 60, 1), (h.Version, h.Width, h.Height, h.Dpi, h.Fps, h.Codecs));
        Assert.Equal("000102030405060708090A0B0C0D0E0F", Convert.ToHexString(h.Token));
    }

    [Fact]
    public void Hello_with_wrong_length_is_rejected() =>
        Assert.Throws<InvalidDataException>(() => Hello.Parse(new byte[10]));

    [Fact]
    public async Task Length_over_8_MiB_is_rejected() =>
        await Assert.ThrowsAsync<InvalidDataException>(() => Read(Convert.FromHexString("0080000105")));

    [Theory]
    [InlineData("")]
    [InlineData("000000")]
    [InlineData("00000008050000")]
    public async Task Truncated_stream_gives_null(string hex) => Assert.Null(await Read(Convert.FromHexString(hex)));
}
