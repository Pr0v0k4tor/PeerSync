using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Serilog;

namespace PeerSync.Services;

// Одна строка JSON = один пакет
// Type = "hello" - клиент сообщает серверу, кто он (UserId)
// Type = "msg"   - новое сообщение чата для пользователя ToUserId
public sealed class ChatPacket
{
    public string Type { get; set; } = "";
    public int UserId { get; set; }
    public int ToUserId { get; set; }
    public int RequestId { get; set; }
    public int MessageId { get; set; }
    public int SenderUserId { get; set; }
    public string Body { get; set; } = "";
    public DateTime SentAtUtc { get; set; }

    // Пакет в одну строку JSON
    public string ToLine() => JsonSerializer.Serialize(this);

    // Строка JSON в пакет
    public static ChatPacket? FromLine(string line)
    {
        try { return JsonSerializer.Deserialize<ChatPacket>(line); }
        catch (JsonException) { return null; }
    }
}

// TCP сервер
public sealed class ChatRelayServer : IDisposable
{
    // Одно подключение клиента
    private sealed class Conn
    {
        public Conn(TcpClient tcp)
        {
            Tcp = tcp;
            Writer = new StreamWriter(tcp.GetStream(), new UTF8Encoding(false)) { NewLine = "\n", AutoFlush = true };
        }
        public TcpClient Tcp { get; }
        public StreamWriter Writer { get; }
        public int UserId { get; set; }                     
        public SemaphoreSlim WriteLock { get; } = new(1, 1);

        // Отправка строки клиенту
        public async Task SendAsync(string line)
        {
            await WriteLock.WaitAsync();
            try { await Writer.WriteLineAsync(line); }
            catch (Exception ex) when (ex is IOException or ObjectDisposedException) { }
            finally { WriteLock.Release(); }
        }
    }

    private readonly List<Conn> _conns = [];
    private readonly CancellationTokenSource _cts = new();
    private TcpListener? _listener;

    // Сколько клиентов сейчас подключено
    public int ClientCount { get { lock (_conns) return _conns.Count; } }

    // Порт, на котором слушает сервер
    public int Port => ((IPEndPoint?)_listener?.LocalEndpoint)?.Port ?? 0;

    // Запуск сервера
    public bool TryStart(int port, IPAddress? address = null)
    {
        try
        {
            _listener = new TcpListener(address ?? IPAddress.Any, port);
            _listener.Start();
        }
        catch (SocketException ex)
        {
            Log.Information("Чат не запущен, порт занят или недоступен", ex.Message);
            _listener = null;
            return false;
        }

        Log.Information("Чат запущен на порту {Port}", Port);
        _ = AcceptLoopAsync();
        return true;
    }

    // Принятие новых подключений
    private async Task AcceptLoopAsync()
    {
        while (!_cts.IsCancellationRequested)
        {
            TcpClient tcp;
            try { tcp = await _listener!.AcceptTcpClientAsync(_cts.Token); }
            catch (Exception) { break; }

            _ = HandleClientAsync(tcp);
        }
    }

    // Чтение пакетов одного клиента до отключения
    private async Task HandleClientAsync(TcpClient tcp)
    {
        var conn = new Conn(tcp);
        lock (_conns) _conns.Add(conn);
        try
        {
            using var reader = new StreamReader(tcp.GetStream(), Encoding.UTF8);
            while (await reader.ReadLineAsync(_cts.Token) is { } line)
            {
                var packet = ChatPacket.FromLine(line);
                if (packet is null) continue;

                if (packet.Type == "hello")
                {
                    conn.UserId = packet.UserId;
                }
                else if (packet.Type == "msg" && packet.ToUserId != 0)
                {
                    // Пересылаем всем подключениям адресата
                    List<Conn> targets;
                    lock (_conns) targets = _conns.Where(c => c.UserId == packet.ToUserId).ToList();
                    foreach (var t in targets) await t.SendAsync(line);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or OperationCanceledException or ObjectDisposedException) { }
        finally
        {
            lock (_conns) _conns.Remove(conn);
            tcp.Close();
        }
    }

    public void Dispose()
    {
        _cts.Cancel();
        try { _listener?.Stop(); } catch { }
        lock (_conns) foreach (var c in _conns) c.Tcp.Close();
    }
}

// TCP клиент
public sealed class ChatClient : IDisposable
{
    private readonly CancellationTokenSource _cts = new();
    private readonly SemaphoreSlim _sendLock = new(1, 1);
    private StreamWriter? _writer;
    private int _userId;

    // Пришло сообщение от другого пользователя 
    public event Action<ChatPacket>? PacketReceived;

    // Соединение появилось или пропало 
    public event Action<bool>? ConnectionChanged;

    // Есть ли соединение с сервером 
    public bool IsConnected { get; private set; }

    // Запускает фоновое подключение
    public void Start(string host, int port) => _ = RunAsync(host, port);

    private async Task RunAsync(string host, int port)
    {
        while (!_cts.IsCancellationRequested)
        {
            try
            {
                using var tcp = new TcpClient();
                await tcp.ConnectAsync(host, port, _cts.Token);

                var stream = tcp.GetStream();
                _writer = new StreamWriter(stream, new UTF8Encoding(false)) { NewLine = "\n", AutoFlush = true };
                SetConnected(true);

                if (_userId != 0) await SendAsync(new ChatPacket { Type = "hello", UserId = _userId });

                using var reader = new StreamReader(stream, Encoding.UTF8);
                while (await reader.ReadLineAsync(_cts.Token) is { } line)
                {
                    var packet = ChatPacket.FromLine(line);
                    if (packet is not null) PacketReceived?.Invoke(packet);
                }
            }
            catch (OperationCanceledException) { break; }
            catch (Exception ex)
            {
                Log.Warning("Чат: нет соединения с сервером {Host}:{Port} ({Msg})", host, port, ex.Message);
            }

            _writer = null;
            SetConnected(false);

            try { await Task.Delay(TimeSpan.FromSeconds(3), _cts.Token); }
            catch (OperationCanceledException) { break; }
        }
    }

    private void SetConnected(bool value)
    {
        if (IsConnected == value) return;
        IsConnected = value;
        ConnectionChanged?.Invoke(value);
    }

    // Какой пользователь вошел
    public Task SetUserAsync(int userId)
    {
        _userId = userId;
        return SendAsync(new ChatPacket { Type = "hello", UserId = userId });
    }

    // Отправляет пакет
    public async Task<bool> SendAsync(ChatPacket packet)
    {
        var writer = _writer;
        if (writer is null) return false;

        await _sendLock.WaitAsync();
        try
        {
            await writer.WriteLineAsync(packet.ToLine());
            return true;
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException)
        {
            return false;
        }
        finally
        {
            _sendLock.Release();
        }
    }

    public void Dispose() => _cts.Cancel();
}
