using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using FacesGame.Models;

namespace FacesGame;

public sealed class NetworkManager : IDisposable
{
    private readonly AppConfig _config;
    private readonly JsonSerializerOptions _serializerOptions = new(JsonSerializerDefaults.Web);
    private TcpListener? _listener;
    private TcpClient? _client;
    private StreamReader? _reader;
    private StreamWriter? _writer;
    private CancellationTokenSource? _receiveCts;

    public event Action<GameMessage>? MessageReceived;
    public event Action<string>? ConnectionStatusChanged;

    public NetworkManager(AppConfig config)
    {
        _config = config;
    }

    public async Task StartAsync(CancellationToken cancellationToken = default)
    {
        if (_config.Role == AppRole.Host)
        {
            _listener = new TcpListener(IPAddress.Any, _config.Port);
            _listener.Start();
            ConnectionStatusChanged?.Invoke($"Waiting for client on port {_config.Port}...");
            _client = await _listener.AcceptTcpClientAsync(cancellationToken);
            ConnectionStatusChanged?.Invoke("Client connected.");
        }
        else
        {
            _client = new TcpClient();
            ConnectionStatusChanged?.Invoke($"Connecting to {_config.HostIp}:{_config.Port}...");
            await _client.ConnectAsync(_config.HostIp, _config.Port, cancellationToken);
            ConnectionStatusChanged?.Invoke("Connected to host.");
        }

        NetworkStream stream = _client.GetStream();
        _reader = new StreamReader(stream);
        _writer = new StreamWriter(stream) { AutoFlush = true };
        _receiveCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        _ = Task.Run(() => ReceiveLoopAsync(_receiveCts.Token), _receiveCts.Token);
    }

    public async Task SendAsync<T>(string type, T payload)
    {
        if (_writer is null)
        {
            throw new InvalidOperationException("Cannot send before network is started.");
        }

        string json = JsonSerializer.Serialize(
            new
            {
                type,
                payload
            },
            _serializerOptions);

        await _writer.WriteLineAsync(json);
    }

    private async Task ReceiveLoopAsync(CancellationToken cancellationToken)
    {
        if (_reader is null)
        {
            return;
        }

        while (!cancellationToken.IsCancellationRequested)
        {
            string? line = await _reader.ReadLineAsync(cancellationToken);
            if (line is null)
            {
                ConnectionStatusChanged?.Invoke("Disconnected.");
                return;
            }

            try
            {
                GameMessage? message = JsonSerializer.Deserialize<GameMessage>(line, _serializerOptions);
                if (message is not null)
                {
                    MessageReceived?.Invoke(message);
                }
            }
            catch (JsonException)
            {
                ConnectionStatusChanged?.Invoke("Received invalid message format.");
            }
        }
    }

    public void Dispose()
    {
        _receiveCts?.Cancel();
        _reader?.Dispose();
        _writer?.Dispose();
        _client?.Dispose();
        _listener?.Stop();
    }
}
