using System.Windows;

namespace FacesGame;

public partial class RoleSelectionWindow : Window
{
    private readonly string _hostIp;
    private readonly int _port;
    private CancellationTokenSource? _connectCts;
    private Task? _connectTask;
    private int _connectVersion;

    public RoleSelectionWindow(string hostIp, int port)
    {
        _hostIp = hostIp;
        _port = port;
        InitializeComponent();

        Closed += (_, _) =>
        {
            _connectCts?.Cancel();
        };
    }

    private async void HostButton_Click(object sender, RoutedEventArgs e)
    {
        await SwitchRoleAsync(AppRole.Host);
    }

    private async void ClientButton_Click(object sender, RoutedEventArgs e)
    {
        await SwitchRoleAsync(AppRole.Client);
    }

    private async Task SwitchRoleAsync(AppRole role)
    {
        StatusTextBlock.Text = role == AppRole.Host
            ? $"Waiting for client to connect on port {_port}..."
            : $"Waiting for host {_hostIp}:{_port}...";

        if (_connectTask is not null)
        {
            _connectCts?.Cancel();

            try
            {
                await _connectTask;
            }
            catch (OperationCanceledException)
            {
            }
        }

        _connectCts = new CancellationTokenSource();
        int version = Interlocked.Increment(ref _connectVersion);
        _connectTask = ConnectAsync(role, version, _connectCts.Token);
    }

    private async Task ConnectAsync(AppRole role, int version, CancellationToken cancellationToken)
    {
        AppSession.NetworkManager?.Dispose();
        AppSession.NetworkManager = null;
        AppSession.Config = null;

        AppConfig config = new()
        {
            Role = role,
            HostIp = _hostIp,
            Port = _port
        };

        NetworkManager networkManager = new(config);
        networkManager.ConnectionStatusChanged += status =>
        {
            _ = Dispatcher.InvokeAsync(() =>
            {
                if (version == _connectVersion)
                {
                    StatusTextBlock.Text = status;
                }
            });
        };

        try
        {
            await networkManager.StartAsync(cancellationToken);

            if (cancellationToken.IsCancellationRequested || version != _connectVersion)
            {
                networkManager.Dispose();
                return;
            }

            AppSession.Config = config;
            AppSession.NetworkManager = networkManager;

            CharacterSelectionWindow nextWindow = new();
            nextWindow.Show();
            Close();
        }
        catch (OperationCanceledException)
        {
            networkManager.Dispose();
        }
        catch (Exception ex)
        {
            networkManager.Dispose();
            if (version == _connectVersion)
            {
                StatusTextBlock.Text = $"Connection failed: {ex.Message}";
            }
        }
    }
}
