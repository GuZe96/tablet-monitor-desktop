using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using TabletMonitor;

namespace TabletMonitor.Tests;

public sealed class StreamServerTests : IDisposable
{
    static readonly byte[] Token = Enumerable.Range(0, 16).Select(i => (byte)i).ToArray();
    static readonly byte[] Key = Convert.FromHexString("00000001674200" + "0000000168CE" + "000000016588");

    /// <summary>Fake source: produces a keyframe only when asked, like a still screen.</summary>
    class FakeSource : IFrameSource
    {
        public int KeyframeRequests, Congestions, StartDelayMs;
        public void Congested() => Interlocked.Increment(ref Congestions);
        public event Action<byte[], long, bool>? Encoded;
        public event Action? Lost;
        public void Lose() => Lost?.Invoke();
        public string? Broken;
        public StreamConfig Start(Hello hello)
        {
            Thread.Sleep(StartDelayMs);
            return Broken is null ? new(1280, 720, 60) : throw new InvalidOperationException(Broken);
        }
        public void Stop() { }
        public void RequestKeyframe()
        {
            Interlocked.Increment(ref KeyframeRequests);
            Task.Run(() => Encoded?.Invoke(Key, 1, true));
        }
        public void Emit(byte[] data, long ts) => Encoded?.Invoke(data, ts, false);
    }

    readonly FakeSource _source = new();
    readonly CancellationTokenSource _cts = new(TimeSpan.FromSeconds(30));
    readonly StreamServer _server;
    readonly Task _run;

    public StreamServerTests()
    {
        _server = new StreamServer(0, Token, _source);
        _run = _server.RunAsync(_cts.Token);
    }

    public void Dispose() { _cts.Cancel(); _run.Wait(2000); }

    async Task<NetworkStream> Connect(byte[]? token = null)
    {
        var client = new TcpClient();
        await client.ConnectAsync(IPAddress.Loopback, _server.Port, _cts.Token);
        var hello = Convert.FromHexString("000100000500000003200000" + "00D5003C01");
        await Protocol.WriteAsync(client.GetStream(), MsgType.Hello, hello.Concat(token ?? Token).ToArray(), _cts.Token);
        return client.GetStream();
    }

    async Task<Message?> Next(Stream s)
    {
        while (true)
        {
            Message? m;
            // a server that closes before reading the last pong resets the connection: closed all the same
            try { m = await Protocol.ReadAsync(s, _cts.Token); } catch (IOException) { return null; }
            if (m?.Type != MsgType.Ping) return m;
            // the tablet answers at once; the server may have closed in the meantime
            try { await Protocol.WriteAsync(s, MsgType.Pong, m.Payload, _cts.Token); } catch (IOException) { }
        }
    }

    [Fact]
    public async Task A_new_client_gets_config_and_a_keyframe_even_on_a_still_screen()
    {
        var s = await Connect();
        var config = await Next(s);
        Assert.Equal(MsgType.Config, config!.Type);
        Assert.Equal("00000500000002D0003C" + "00000001674200" + "0000000168CE", Convert.ToHexString(config.Payload));
        var frame = await Next(s);
        Assert.Equal(MsgType.Frame, frame!.Type);
        Assert.Equal(1, frame.Payload[8]);
    }

    [Fact]
    public async Task A_slow_client_drops_frames_and_resumes_from_a_keyframe()
    {
        var s = await Connect();
        await Next(s); await Next(s);
        var big = new byte[1024 * 1024];
        for (int i = 0; i < 50; i++) _source.Emit(big, 100 + i);
        var seen = new List<(long Ts, bool Key)>();
        while (!seen.Any(f => f.Key))
        {
            var m = await Next(s);
            seen.Add((BinaryPrimitives.ReadInt64BigEndian(m!.Payload), m.Payload[8] == 1));
        }
        Assert.True(seen.Count < 20, $"received {seen.Count} frames: the queue is not bounded");
        Assert.True(_source.KeyframeRequests >= 2);
        Assert.True(_source.Congestions >= 1);
    }

    [Fact]
    public async Task Intruders_are_rejected_without_disturbing_the_session()
    {
        var good = await Connect();
        await Next(good); await Next(good);

        int refused = 0;
        _server.KeyRefused += () => refused++;
        var wrongToken = await Connect(new byte[16]);
        var bye = await Next(wrongToken);
        Assert.Equal((MsgType.Bye, ByeReason.WrongKey), (bye!.Type, bye.Payload[0]));
        Assert.Null(await Next(wrongToken));
        Assert.Equal(1, refused);

        var junk = new TcpClient();
        await junk.ConnectAsync(IPAddress.Loopback, _server.Port, _cts.Token);
        await junk.GetStream().WriteAsync("GET / HTTP/1.1\r\n\r\n"u8.ToArray(), _cts.Token);
        // closed with unread data: Windows may give EOF or reset
        try { Assert.Equal(0, await junk.GetStream().ReadAsync(new byte[1], _cts.Token)); }
        catch (IOException) { }

        _source.Emit(Key, 77);
        var frame = await Next(good);
        Assert.Equal(77, BinaryPrimitives.ReadInt64BigEndian(frame!.Payload));
    }

    [Fact]
    public async Task A_new_valid_client_replaces_the_previous_one()
    {
        var first = await Connect();
        await Next(first); await Next(first);
        var second = await Connect();
        Assert.Equal(MsgType.Config, (await Next(second))!.Type);
        Assert.Null(await Next(first));
    }

    [Fact]
    public async Task Connections_reset_before_being_accepted_do_not_stop_the_server()
    {
        for (int i = 0; i < 1000; i++)
        {
            using var s = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp) { LingerState = new LingerOption(true, 0) };
            try { s.Connect(IPAddress.Loopback, _server.Port); } catch (SocketException) { }
        }
        Assert.False(_run.IsCompleted);
        Assert.Equal(MsgType.Config, (await Next(await Connect()))!.Type);
    }

    [Fact]
    public async Task A_slow_start_does_not_silence_the_server()
    {
        _source.StartDelayMs = 3000;
        var s = await Connect();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        Assert.Equal(MsgType.Ping, (await Protocol.ReadAsync(s, _cts.Token))!.Type);
        Assert.True(clock.ElapsedMilliseconds < 1000, $"first ping after {clock.ElapsedMilliseconds} ms");
        Assert.Equal(MsgType.Config, (await Next(s))!.Type);
    }

    [Fact]
    public async Task If_the_monitor_does_not_start_the_tablet_is_told_and_can_try_again()
    {
        _source.Broken = "no driver";
        string? shown = null;
        _server.StartFailed += text => shown = text;
        var s = await Connect();
        var bye = await Next(s);
        Assert.Equal((MsgType.Bye, ByeReason.StartFailed), (bye!.Type, bye.Payload[0]));
        _source.Broken = null;
        Assert.Equal(MsgType.Config, (await Next(await Connect()))!.Type);
        Assert.Equal("no driver", shown);
    }

    [Fact]
    public async Task While_the_link_is_stuck_frames_are_skipped_and_the_keyframe_waits_for_the_answer()
    {
        var s = await Connect();
        await Next(s); await Next(s);
        _source.Emit([1], 100); // takes a ping along
        Message ping;
        do ping = (await Protocol.ReadAsync(s, _cts.Token))!; while (ping.Type != MsgType.Ping);
        await Task.Delay(300); // no answer: the link looks stuck
        int asked = _source.KeyframeRequests;
        _source.Emit([1], 101);
        await Task.Delay(100);
        Assert.Equal(1, _source.Congestions);
        Assert.Equal(asked, _source.KeyframeRequests);
        await Protocol.WriteAsync(s, MsgType.Pong, ping.Payload, _cts.Token);
        Message? m;
        do m = await Next(s); while (m!.Payload[8] != 1);
        Assert.Equal(asked + 1, _source.KeyframeRequests);
    }

    [Fact]
    public async Task A_tablet_that_stops_answering_is_disconnected()
    {
        var gone = new TaskCompletionSource();
        _server.ClientDisconnected += gone.SetResult;
        await Connect(); // reads nothing, answers nothing
        await gone.Task.WaitAsync(TimeSpan.FromSeconds(14));
    }

    [Fact]
    public async Task If_the_monitor_changes_the_session_closes_so_the_tablet_reconnects()
    {
        var s = await Connect();
        await Next(s); await Next(s);
        _source.Lose();
        Assert.Null(await Next(s));
    }
}
