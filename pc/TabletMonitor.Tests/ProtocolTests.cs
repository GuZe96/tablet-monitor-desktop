using TabletMonitor;

namespace TabletMonitor.Tests;

// Stessi vettori di android/.../ProtocolTest.kt (docs/vettori-protocollo.md).
public class ProtocolTests
{
    const string Ping1 = "00000008050000000000000001";
    const string HelloHex = "000100000A000000064000000140003C01000102030405060708090A0B0C0D0E0F";

    static Task<Message?> Read(byte[] bytes) => Protocol.ReadAsync(new MemoryStream(bytes), default).AsTask();

    [Fact]
    public async Task Scrive_un_ping()
    {
        var ms = new MemoryStream();
        await Protocol.WriteAsync(ms, MsgType.Ping, new byte[] { 0, 0, 0, 0, 0, 0, 0, 1 }, default);
        Assert.Equal(Ping1, Convert.ToHexString(ms.ToArray()));
    }

    [Fact]
    public async Task Legge_un_ping()
    {
        var m = await Read(Convert.FromHexString(Ping1));
        Assert.Equal(MsgType.Ping, m!.Type);
        Assert.Equal("0000000000000001", Convert.ToHexString(m.Payload));
    }

    [Fact]
    public void Decodifica_hello()
    {
        var h = Hello.Parse(Convert.FromHexString(HelloHex));
        Assert.Equal((1, 2560, 1600, 320, 60, 1), (h.Version, h.Width, h.Height, h.Dpi, h.Fps, h.Codecs));
        Assert.Equal("000102030405060708090A0B0C0D0E0F", Convert.ToHexString(h.Token));
    }

    [Fact]
    public void Hello_di_lunghezza_errata_rifiutato() =>
        Assert.Throws<InvalidDataException>(() => Hello.Parse(new byte[10]));

    [Fact]
    public async Task Lunghezza_oltre_8_MiB_rifiutata() =>
        await Assert.ThrowsAsync<InvalidDataException>(() => Read(Convert.FromHexString("0080000105")));

    [Theory]
    [InlineData("")]
    [InlineData("000000")]
    [InlineData("00000008050000")]
    public async Task Flusso_troncato_da_null(string hex) => Assert.Null(await Read(Convert.FromHexString(hex)));
}
