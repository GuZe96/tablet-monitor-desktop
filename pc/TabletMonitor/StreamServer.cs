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
    const int LateMs = 150; // a ping without an answer for this long: the frames before it are stuck on the way
    const int SilentMs = 10_000; // the tablet answers every ping: after this it is gone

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
    /// <summary>The tablet has another key: its app was reinstalled or belongs to another PC.</summary>
    public event Action? KeyRefused;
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
            while (true)
            {
                try { _ = Handle(await _listener.AcceptTcpClientAsync(ct), ct); }
                // reset before being accepted: wait for the next one
                catch (SocketException e) { Console.WriteLine($"Connection lost before the start: {e.Message}"); }
            }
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
            bool version = hello.Version == 1 && (hello.Codecs & 1) != 0;
            if (!version || !CryptographicOperations.FixedTimeEquals(hello.Token, _token))
            {
                Console.WriteLine($"Connection refused: {(version ? "wrong key" : "the tablet app has another version")}");
                await Protocol.WriteAsync(stream, MsgType.Bye, new[] { version ? ByeReason.WrongKey : ByeReason.WrongVersion }, ct);
                client.Dispose();
                if (version) KeyRefused?.Invoke();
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
        bool keyOwed = false; // to be asked when the link has emptied: before that it would only add to the queue
        long pinged = 0, unanswered = 0; // when the last ping left, and the one still without an answer
        static double Since(long timestamp) => Stopwatch.GetElapsedTime(timestamp).TotalMilliseconds;

        void Send(byte type, byte[] payload)
        {
            lock (queue) queue.Enqueue((type, payload, false));
            signal.Release();
        }

        // call with the queue locked; one at a time, so the answer says that everything before it has arrived
        void Ping()
        {
            if (unanswered != 0) return;
            pinged = unanswered = Stopwatch.GetTimestamp();
            var now = new byte[8];
            BinaryPrimitives.WriteInt64BigEndian(now, pinged);
            Send(MsgType.Ping, now);
        }

        void OnEncoded(byte[] data, long timestampUs, bool key)
        {
            bool late = false;
            lock (queue)
            {
                if (waitingKey && !key) return;
                if (!key && (frames >= MaxQueued || unanswered != 0 && Since(unanswered) > LateMs))
                {
                    // drops the queued frames, keeps ping/pong
                    var keep = queue.Where(q => q.Type != MsgType.Frame).ToArray();
                    queue.Clear();
                    foreach (var q in keep) queue.Enqueue(q);
                    frames = 0;
                    waitingKey = keyOwed = late = true;
                    Ping();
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
                    signal.Release();
                    if (Since(pinged) > 50) Ping();
                }
            }
            if (late) _source.Congested();
        }

        void OnLost()
        {
            Console.WriteLine("Monitor changed, restarting the session");
            cts.Cancel();
        }

        var stream = client.GetStream();
        var ct = cts.Token;
        string? failure = null;
        try
        {
            StreamConfig config = null!;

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
                            RoundTripMs = Since(sent);
                            bool ask;
                            lock (queue) (ask, keyOwed, unanswered) = (keyOwed, false, 0);
                            if (ask) _source.RequestKeyframe();
                            break;
                    }
                }
            }

            async Task Pinger()
            {
                while (true)
                {
                    lock (queue)
                    {
                        if (unanswered != 0 && Since(unanswered) > SilentMs) throw new IOException("the tablet does not answer");
                        Ping();
                    }
                    await Task.Delay(1000, ct);
                }
            }

            // turning the monitor on can take longer than the 5 s the tablet waits: the ping goes out meanwhile
            var receiver = Receiver();
            var first = Task.WhenAny(Sender(), receiver, Pinger());
            try { config = await Task.Run(() => _source.Start(hello)); }
            catch (Exception e)
            {
                failure = e.Message;
                Send(MsgType.Bye, [ByeReason.StartFailed]);
                // the tablet closes when it has read it: closing first could throw it away
                await Task.WhenAny(receiver, Task.Delay(1000, ct));
                throw;
            }
            _source.Encoded += OnEncoded;
            _source.Lost += OnLost;
            _source.RequestKeyframe();
            await await first;
        }
        catch (OperationCanceledException) { }
        catch (Exception e)
        {
            Console.WriteLine($"Session closed: {e.Message}");
        }
        finally
        {
            cts.Cancel();
            _source.Encoded -= OnEncoded;
            _source.Lost -= OnLost;
            client.Dispose();
            // if this throws, _currentTask fails and no tablet is served any more
            try { _source.Stop(); }
            catch (Exception e) { Console.WriteLine($"Streaming not closed cleanly: {e.Message}"); }
            ClientDisconnected?.Invoke();
            if (failure != null) StartFailed?.Invoke(failure);
        }
    }
}
