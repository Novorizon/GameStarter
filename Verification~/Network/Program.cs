using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using Game.Framework;
using Game.HotUpdate;
using Game.HotUpdate.Client.Protocol;
using Game.Framework.Network;
using Game.Framework.Network.Protocol;
using Google.Protobuf;
using Google.Protobuf.WellKnownTypes;

internal sealed class MainThreadQueue : SynchronizationContext
{
    private readonly ConcurrentQueue<Action> callbacks = new();
    public override void Post(SendOrPostCallback callback, object state) => callbacks.Enqueue(() => callback(state));

    internal void Drain()
    {
        while (callbacks.TryDequeue(out var callback))
        {
            callback();
        }
    }
}

internal static class Program
{
    private const int Notice = 2100000000;
    private static readonly MainThreadQueue main = new();
    private static readonly TimeSpan limit = TimeSpan.FromSeconds(4);
    private static readonly byte[] value = new Int32Value { Value = 42 }.ToByteArray();

    private static void Check(bool ok, string scenario)
    {
        if (!ok)
        {
            throw new InvalidOperationException(scenario);
        }
    }

    private static T Wait<T>(Task<T> task) => task.WaitAsync(limit).GetAwaiter().GetResult();
    private static void Wait(Task task) => task.WaitAsync(limit).GetAwaiter().GetResult();

    private static NetworkConfig Config(TcpListener listener) => new()
    {
        Host = "127.0.0.1",
        Port = ((IPEndPoint)listener.LocalEndpoint).Port,
        Encryption = PacketEncryptionMode.None,
        RequestTimeoutMilliseconds = 700,
        HeartbeatIntervalMilliseconds = 0
    };

    private static TcpClient Connect(TcpListener listener, byte[] hello = null)
    {
        var connecting = NetworkManager.ConnectAsync();
        var peer = Wait(listener.AcceptTcpClientAsync());
        peer.ReceiveTimeout = (int)limit.TotalMilliseconds;
        if (hello != null)
        {
            peer.GetStream().Write(hello);
        }
        Check(Wait(connecting), "connect");
        return peer;
    }

    private static PacketHeader Read(NetworkStream stream)
    {
        byte[] bytes = new byte[PacketCodec.HeaderSize];
        stream.ReadExactly(bytes);
        Check(PacketCodec.TryReadHeader(bytes, 262144, out var header), "header");
        stream.ReadExactly(new byte[header.PayloadLength]);
        return header;
    }

    private static void Reply(NetworkStream stream, PacketHeader request, byte[] bytes, int code = 0)
    {
        byte[] header = new byte[PacketCodec.HeaderSize];
        PacketCodec.WriteHeader(header, new PacketHeader(request.MessageId, request.RequestId, code, bytes.Length));
        stream.Write(header);
        stream.Write(bytes);
    }

    private static Task<Response<Int32Value>> Request(CancellationToken ct = default) => NetworkManager.RequestAsync<Int32Value>(50, new Int32Value(), ct);

    private static void GameEndpoints()
    {
        // 读取真实启动配置，不连接发布服务器。
        const string field = "resourceCdnUrl:";
        var lines = File.ReadLines(Path.Combine(AppContext.BaseDirectory, "Bootstrap.unity"));
        string line = lines.Select(s => s.Trim()).Single(s => s.StartsWith(field, StringComparison.Ordinal));
        var cdn = new Uri(line[field.Length..].Trim());
        var config = HotGame.CreateNetworkConfig(Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)));
        Check(cdn.Scheme == Uri.UriSchemeHttps && cdn.Port == 443 && cdn.AbsolutePath.StartsWith("/game-updates/assets/"), "resource CDN");
        Check(config.Host == "15000.top" && config.Port == 22370 && config.HeartbeatMessageId == (int)MessageId.Heartbeat, "game TCP endpoint");
        Check(NetworkManager.Initialize(config), "game network configuration");
        Wait(NetworkManager.ReleaseAsync().AsTask());
    }

    private static void Requests(TcpListener listener)
    {
        var config = Config(listener);
        Check(NetworkManager.Initialize(config), "initialize");
        config.Port = 0;
        using var peer = Connect(listener);
        var stream = peer.GetStream();
        int count = 0;
        using var subscription = NetworkManager.Subscribe<Int32Value>(Notice, msg => count += msg.Value);
        var notice = new PacketHeader(Notice, 0, 0, value.Length);
        Reply(stream, notice, value);
        var first = Request();
        var second = Request();
        var a = Read(stream);
        var b = Read(stream);
        Reply(stream, b, value);
        Reply(stream, a, [], 17);
        var rejected = Wait(first);
        Check(rejected.Status == ResponseStatus.ServerError && rejected.ResultCode == 17 && Wait(second).Value.Value == 42, "out of order");
        Check(count == 0, "notification queued");
        main.Drain();
        Check(count == 42, "notification delivered");

        var invalid = Request();
        Reply(stream, Read(stream), [0x80]);
        Check(Wait(invalid).Status == ResponseStatus.InvalidResponse, "malformed protobuf");
        var wrong = Request();
        Reply(stream, new PacketHeader(51, Read(stream).RequestId, 0, 0), value);
        Check(Wait(wrong).Status == ResponseStatus.InvalidResponse, "message mismatch");

        using var stop = new CancellationTokenSource();
        var canceled = Request(stop.Token);
        var old = Read(stream);
        stop.Cancel();
        try
        {
            Wait(canceled);
            throw new InvalidOperationException("expected cancellation");
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            Check(NetworkManager.PendingRequestCount == 0, "cancel cleanup");
        }

        var expired = Request();
        var late = Read(stream);
        Check(Wait(expired).Status == ResponseStatus.Timeout, "deadline");
        var next = Request();
        var fresh = Read(stream);
        Reply(stream, old, []);
        Reply(stream, late, []);
        Reply(stream, fresh, value);
        Check(Wait(next).Value.Value == 42, "late replies ignored");

        Reply(stream, notice, value);
        var pending = Request();
        Read(stream);
        peer.Close();
        Check(Wait(pending).Status == ResponseStatus.Disconnected, "disconnect");
        Wait(NetworkManager.DisconnectAsync());
        Check(NetworkManager.Initialize(Config(listener)), "change server");
        using var other = Connect(listener);
        var newStream = other.GetStream();
        Reply(newStream, notice, value);
        var barrier = Request();
        Reply(newStream, Read(newStream), value);
        Check(Wait(barrier).Success, "new connection");
        main.Drain();
        Check(count == 84, "old notification dropped, subscription retained");
        Reply(newStream, notice, value);
        barrier = Request();
        Reply(newStream, Read(newStream), value);
        Check(Wait(barrier).Success, "before unsubscribe");
        subscription.Dispose();
        main.Drain();
        Check(count == 84, "unsubscribe before dispatch");
        Wait(NetworkManager.ReleaseAsync().AsTask());
    }

    private static void Reconnect(TcpListener listener)
    {
        Check(NetworkManager.Initialize(Config(listener)), "reconnect initialize");
        int closed = 0;
        NetworkManager.Disconnected += _ => closed++;
        using var first = Connect(listener);
        Wait(NetworkManager.DisconnectAsync());
        using var second = Connect(listener);
        main.Drain();
        Check(closed == 0, "stale disconnect event");

        Wait(NetworkManager.SendAsync(50, new Int32Value { Value = 42 }));
        Check(Read(second.GetStream()).PayloadLength == value.Length, "send without pending");
        Wait(NetworkManager.DisconnectAsync());
        main.Drain();
        Check(closed == 1, "active disconnect event");

        using var third = Connect(listener);
        var pending = Request();
        Read(third.GetStream());
        Wait(NetworkManager.ReleaseAsync().AsTask());
        Check(Wait(pending).Status == ResponseStatus.Disconnected, "release pending request");
    }

    private static void QueueLimit(TcpListener listener)
    {
        // 先填满队列再启动收发，避免依赖操作系统的 TCP 缓冲区大小。
        using var socket = new TcpClient();
        socket.Connect((IPEndPoint)listener.LocalEndpoint);
        using var peer = listener.AcceptTcpClient();
        var connection = new TcpConnection(socket, null, 262144, (_, _) => { }, _ => { });
        var sent = new List<Task>();
        var message = new BytesValue { Value = ByteString.CopyFrom(new byte[200000]) };
        for (int i = 0; i < 16; i++)
        {
            sent.Add(connection.SendAsync(50, i + 1, message, default));
        }
        Check(connection.PendingSendBytes == TcpConnection.MaxPendingSendBytes, "queue byte budget");
        try
        {
            Wait(connection.SendAsync(50, 17, message, default));
            throw new InvalidOperationException("expected queue limit");
        }
        catch (SendQueueFullException)
        {
            connection.Abort(null);
        }
        Wait(connection.RunAsync());
        try
        {
            Wait(Task.WhenAll(sent));
        }
        catch (IOException)
        {
            Check(sent.All(task => task.IsFaulted), "closed queue");
        }
        Check(connection.PendingSendCount == 0 && connection.PendingSendBytes == 0, "queue cleanup");
    }

    private static void Heartbeat(TcpListener listener)
    {
        var config = Config(listener);
        config.HeartbeatIntervalMilliseconds = 30;
        Check(NetworkManager.Initialize(config), "heartbeat initialize");
        using var peer = Connect(listener);
        var stream = peer.GetStream();
        var beat = Read(stream);
        Check(beat.MessageId == 1 && beat.PayloadLength == 0, "heartbeat");
        Reply(stream, beat, []);
        Read(stream);
        Check(SpinWait.SpinUntil(() => !NetworkManager.IsConnected, limit), "heartbeat timeout");
        Wait(NetworkManager.ReleaseAsync().AsTask());
    }

    private static void Encryption(TcpListener listener)
    {
        var config = Config(listener);
        byte[] key = RandomNumberGenerator.GetBytes(32);
        byte[] hello = new byte[40];
        "TCPA"u8.CopyTo(hello);
        hello[4] = 1;
        RandomNumberGenerator.Fill(hello.AsSpan(8));
        config.Encryption = PacketEncryptionMode.AesGcm;
        config.KeyBase64 = Convert.ToBase64String(key);
        Check(NetworkManager.Initialize(config), "encrypted initialize");
        var attempt = NetworkManager.ConnectAsync();
        using var stalled = Wait(listener.AcceptTcpClientAsync());
        Wait(NetworkManager.DisconnectAsync());
        Check(!Wait(attempt), "cancel handshake");
        using var peer = Connect(listener, hello);
        var stream = peer.GetStream();
        byte[] Derive(string direction) => HKDF.DeriveKey(HashAlgorithmName.SHA256, key, 32, hello[8..], Encoding.UTF8.GetBytes("GameTcp/v1/" + direction));
        using var incoming = new AesGcm(Derive("client-to-server"), 16);
        using var outgoing = new AesGcm(Derive("server-to-client"), 16);
        byte[] header = new byte[PacketCodec.HeaderSize];
        byte[] nonce = new byte[12];
        byte[] tag = new byte[16];
        byte[] payload = new byte[value.Length];
        for (int i = 0; i < 3; i++)
        {
            var task = NetworkManager.RequestAsync<Int32Value>(50, new Int32Value { Value = 42 });
            stream.ReadExactly(header);
            stream.ReadExactly(payload);
            stream.ReadExactly(tag);
            BinaryPrimitives.WriteInt64LittleEndian(nonce.AsSpan(4), i);
            incoming.Decrypt(nonce, payload, tag, payload, header);
            Check(payload.SequenceEqual(value), "encrypted request");
            outgoing.Encrypt(nonce, value, payload, tag, header);
            if (i == 2)
            {
                tag[0] ^= 1;
            }
            stream.Write(header);
            stream.Write(payload);
            stream.Write(tag);
            var response = Wait(task);
            Check(i == 2 ? response.Status == ResponseStatus.Disconnected : response.Value.Value == 42, "authenticated reply");
        }
        Wait(NetworkManager.ReleaseAsync().AsTask());
    }

    public static void Main()
    {
        SynchronizationContext.SetSynchronizationContext(main);
        UnityThread.Initialize();
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        GameEndpoints();
        Requests(listener);
        Reconnect(listener);
        QueueLimit(listener);
        Heartbeat(listener);
        Encryption(listener);
        main.Drain();
        Console.WriteLine("PASS: requests, cancellation, deadlines, reconnect, subscriptions, send queue, heartbeat, handshake, AES-GCM");
    }
}

namespace Game.Framework
{
    internal static class Logger
    {
        public static void Exception(Exception error)
        {
            if (error is not InvalidProtocolBufferException)
            {
                Console.Error.WriteLine(error.Message);
            }
        }
        public static void Error(string message) => Console.Error.WriteLine(message);
    }
}
