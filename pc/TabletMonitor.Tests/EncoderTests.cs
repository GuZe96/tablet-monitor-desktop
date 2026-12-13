using TabletMonitor;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.MediaFoundation;

namespace TabletMonitor.Tests;

public class EncoderTests
{
    [Theory]
    [InlineData(1919, 1081, 4096, 2304, 1918, 1080)]
    [InlineData(3840, 2160, 2560, 1600, 2560, 1440)]
    [InlineData(1920, 1080, 1280, 800, 1280, 720)]
    [InlineData(1080, 1920, 1280, 800, 450, 800)]
    public void FitSize_mantiene_le_proporzioni_e_da_dimensioni_pari(int w, int h, int maxW, int maxH, int okW, int okH) =>
        Assert.Equal((okW, okH), H264.FitSize(w, h, maxW, maxH));

    [Fact]
    public void Software_encoder_produces_a_keyframe_with_sps_and_pps()
    {
        MediaFactory.MFStartup(false).CheckError();
        using var device = Monitors.CreateDevice(Monitors.List()[0]);
        using var bgra = device.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm, 1280, 800, 1, 1, BindFlags.RenderTarget));
        using var encoder = new Encoder(device, 1280, 800, 60, 5_000_000, software: true);
        var frames = new List<(byte[] Data, long Us, bool Key)>();
        encoder.Encoded += (data, us, key) => frames.Add((data, us, key));
        for (int i = 1; i <= 5; i++) encoder.Encode(bgra, i * 16_000);
        encoder.SetBitrate(2_000_000);
        encoder.RequestKeyframe();

        Assert.True(frames.Count >= 5, $"{frames.Count} frames came out");
        Assert.True(frames[0].Key);
        Assert.NotEmpty(H264.ParameterSets(frames[0].Data));
        Assert.True(frames[^1].Key);
    }

    [Fact]
    public void Extracts_sps_and_pps_from_an_access_unit()
    {
        // AUD, SPS (3-byte start code), PPS, IDR
        var au = Convert.FromHexString("0000000109F0" + "000001674200" + "0000000168CE" + "000000016588");
        Assert.Equal("00000001674200" + "0000000168CE", Convert.ToHexString(H264.ParameterSets(au)));
    }

    [Fact]
    public void Without_sps_returns_empty() =>
        Assert.Empty(H264.ParameterSets(Convert.FromHexString("000000016588")));
}
