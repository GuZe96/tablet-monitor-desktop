using System.Buffers.Binary;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;

namespace TabletMonitor;

public record StreamConfig(int Width, int Height, int Fps);

/// <summary>Produces Annex B H.264 frames; keyframes contain SPS and PPS.</summary>
public interface IFrameSource
{
    StreamConfig Start(Hello hello);
    event Action<byte[], long, bool>? Encoded;
    void RequestKeyframe();
    /// <summary>The tablet cannot keep up and some frames were dropped.</summary>
    void Congested();
    /// <summary>The monitor changed: the session closes and the tablet reconnects.</summary>
    event Action? Lost;
    void Stop();
}

/// <summary>One tablet at a time, only on 127.0.0.1 (it gets there through adb reverse).</summary>
public sealed class StreamServer
{
    const int MaxQueued = 3; // beyond this the tablet is late: better to skip than to pile up

    readonly byte[] _token;
    readonly IFrameSource _source;
    readonly TcpListener _listener;
    readonly SemaphoreSlim _sessions = new(1);
    CancellationTokenSource? _current;
    Task _currentTask = Task.CompletedTask;

    public event Action<Hello>? ClientConnected;
    public event Action<Touch>? Touched;
    /// <summary>The session is over: whoever injects touch must release the buttons.</summary>
    public event Action? ClientDisconnected;
    /// <summary>Streaming did not start: the reason, to show the user.</summary>
    public event Action<string>? StartFailed;
    public double RoundTripMs { get; private set; }
    public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

    public StreamServer(int port, byte[] token, IFrameSource source)
    {
        _token = token;
        _source = source;
        _listener = new TcpListener(IPAddress.Loopback, port);
        _listener.Start();
    }

    /// <summary>Closes the open session; the tablet reconnects by itself.</summary>
    public void DropClient() => _current?.Cancel();

    public async Task RunAsync(CancellationToken ct)
    {
        try
        {
            while (true) _ = Handle(await _listener.AcceptTcpClientAsync(ct), ct);
        }
        catch (OperationCanceledException) { }
        finally
        {
            _listener.Stop();
            await _sessions.WaitAsync();
            _current?.Cancel();
            await _currentTask;
            _sessions.Release();
        }
    }

    async Task Handle(TcpClient client, CancellationToken ct)
    {
        try
        {
            client.NoDelay = true;
            client.SendBufferSize = 256 * 1024;
            var stream = client.GetStream();

            Hello hello;
            using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct))
            {
                timeout.CancelAfter(TimeSpan.FromSeconds(5));
                var m = await Protocol.ReadAsync(stream, timeout.Token);
                if (m?.Type != MsgType.Hello) { client.Dispose(); return; }
                hello = Hello.Parse(m.Payload);
            }
            if (hello.Version != 1 || (hello.Codecs & 1) == 0 || !CryptographicOperations.FixedTimeEquals(hello.Token, _token))
            {
                Console.WriteLine("Connection refused: invalid version, codec or token");
                client.Dispose();
                return;
            }

            await _sessions.WaitAsync(ct);
            try
            {
                _current?.Cancel();
                await _currentTask;
                _current = CancellationTokenSource.CreateLinkedTokenSource(ct);
                ClientConnected?.Invoke(hello);
                _currentTask = Session(client, hello, _current);
            }
            finally { _sessions.Release(); }
        }
        catch (Exception e) when (e is IOException or InvalidDataException or OperationCanceledException or SocketException)
        {
            client.Dispose();
        }
    }

    async Task Session(TcpClient client, Hello hello, CancellationTokenSource cts)
    {
        var queue = new Queue<(byte Type, byte[] Payload, bool Key)>();
        var signal = new SemaphoreSlim(0);
        int frames = 0;
        bool waitingKey = true;

        void Send(byte type, byte[] payload, bool key = false)
        {
            lock (queue) queue.Enqueue((type, payload, key));
            signal.Release();
        }

        void OnEncoded(byte[] data, long timestampUs, bool key)
        {
            bool askKey = false;
            lock (queue)
            {
                if (waitingKey && !key) return;
                if (!key && frames >= MaxQueued)
                {
                    // drops the queued frames, keeps ping/pong
                    var keep = queue.Where(q => q.Type != MsgType.Frame).ToArray();
                    queue.Clear();
                    foreach (var q in keep) queue.Enqueue(q);
                    frames = 0;
                    waitingKey = askKey = true;
                }
                else
                {
                    waitingKey = false;
                    var payload = new byte[9 + data.Length];
                    BinaryPrimitives.WriteInt64BigEndian(payload, timestampUs);
                    payload[8] = (byte)(key ? 1 : 0);
                    data.CopyTo(payload, 9);
                    queue.Enqueue((MsgType.Frame, payload, key));
                    frames++;
                }
            }
            if (askKey)
            {
                _source.Congested();
                _source.RequestKeyframe();
            }
            else signal.Release();
        }

        void OnLost()
        {
            Console.WriteLine("Monitor changed, restarting the session");
            cts.Cancel();
        }

        var stream = client.GetStream();
        var ct = cts.Token;
        bool started = false;
        string? failure = null;
        try
        {
            var config = _source.Start(hello);
            started = true;
            _source.Encoded += OnEncoded;
            _source.Lost += OnLost;
            _source.RequestKeyframe();

            async Task Sender()
            {
                bool configSent = false;
                while (true)
                {
                    await signal.WaitAsync(ct);
                    (byte Type, byte[] Payload, bool Key) item;
                    lock (queue)
                    {
                        if (!queue.TryDequeue(out item)) continue;
                    }
                    if (item.Type == MsgType.Frame && !configSent)
                    {
                        var sets = H264.ParameterSets(item.Payload.AsSpan(9));
                        var head = new byte[10 + sets.Length];
                        BinaryPrimitives.WriteInt32BigEndian(head, config.Width);
                        BinaryPrimitives.WriteInt32BigEndian(head.AsSpan(4), config.Height);
                        BinaryPrimitives.WriteUInt16BigEndian(head.AsSpan(8), (ushort)config.Fps);
                        sets.CopyTo(head, 10);
                        await Protocol.WriteAsync(stream, MsgType.Config, head, ct);
                        configSent = true;
                    }
                    await Protocol.WriteAsync(stream, item.Type, item.Payload, ct);
                    // the frame counts as queued until it has been written
                    if (item.Type == MsgType.Frame) lock (queue) frames = Math.Max(0, frames - 1);
                }
            }

            async Task Receiver()
            {
                while (await Protocol.ReadAsync(stream, ct) is { } m && m.Type != MsgType.Bye)
                {
                    switch (m.Type)
                    {
                        case MsgType.KeyframeRequest:
                            lock (queue) waitingKey = true;
                            _source.RequestKeyframe();
                            break;
                        case MsgType.Ping:
                            Send(MsgType.Pong, m.Payload);
                            break;
                        case MsgType.Touch when m.Payload.Length == 10:
                            Touched?.Invoke(Touch.Parse(m.Payload));
                            break;
                        case MsgType.Pong when m.Payload.Length == 8:
                            long sent = BinaryPrimitives.ReadInt64BigEndian(m.Payload);
                            RoundTripMs = Stopwatch.GetElapsedTime(sent).TotalMilliseconds;
                            break;
                    }
                }
            }

            async Task Pinger()
            {
                while (true)
                {
                    var now = new byte[8];
                    BinaryPrimitives.WriteInt64BigEndian(now, Stopwatch.GetTimestamp());
                    Send(MsgType.Ping, now);
                    await Task.Delay(1000, ct);
                }
            }

            var first = await Task.WhenAny(Sender(), Receiver(), Pinger());
            await first;
        }
        catch (OperationCanceledException) { }
        catch (Exception e)
        {
            Console.WriteLine($"Session closed: {e.Message}");
            if (!started) failure = e.Message;
        }
        finally
        {
            cts.Cancel();
            _source.Encoded -= OnEncoded;
            _source.Lost -= OnLost;
            if (started) _source.Stop();
            client.Dispose();
            ClientDisconnected?.Invoke();
            if (failure != null) StartFailed?.Invoke(failure);
        }
    }
}
