using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Windows;
using FacesGame.Models;

namespace FacesGame;

public partial class CharacterSelectionWindow : Window, INotifyPropertyChanged
{
    private static readonly JsonSerializerOptions _payloadJsonOptions = new(JsonSerializerDefaults.Web);

    private Face? _selectedFace;
    private Face? _selectedFaceRow1;
    private Face? _selectedFaceRow2;
    private string _statusText = "Select a character and confirm.";
    private bool _localReady;
    private string? _hostFaceId;
    private string? _clientFaceId;

    public event PropertyChangedEventHandler? PropertyChanged;

    public ObservableCollection<Face> Faces { get; }
    public ObservableCollection<Face> FacesRow1 { get; }
    public ObservableCollection<Face> FacesRow2 { get; }

    public string RoleText => $"Role: {AppSession.Config?.Role}";

    public Face? SelectedFace
    {
        get => _selectedFace;
        set => SetField(ref _selectedFace, value);
    }

    public Face? SelectedFaceRow1
    {
        get => _selectedFaceRow1;
        set
        {
            if (!SetField(ref _selectedFaceRow1, value))
            {
                return;
            }

            if (value is not null)
            {
                SelectedFace = value;
                SelectedFaceRow2 = null;
            }
        }
    }

    public Face? SelectedFaceRow2
    {
        get => _selectedFaceRow2;
        set
        {
            if (!SetField(ref _selectedFaceRow2, value))
            {
                return;
            }

            if (value is not null)
            {
                SelectedFace = value;
                SelectedFaceRow1 = null;
            }
        }
    }

    public string StatusText
    {
        get => _statusText;
        private set => SetField(ref _statusText, value);
    }

    public CharacterSelectionWindow()
    {
        GameManager gameManager = new();
        Face[] selectionFaces = gameManager.Faces.Take(15).ToArray();

        Faces = new ObservableCollection<Face>(selectionFaces);
        FacesRow1 = new ObservableCollection<Face>(selectionFaces.Take(8));
        FacesRow2 = new ObservableCollection<Face>(selectionFaces.Skip(8).Take(7));

        DataContext = this;
        InitializeComponent();

        if (AppSession.NetworkManager is not null)
        {
            AppSession.NetworkManager.MessageReceived += OnMessageReceived;
        }

        Closed += (_, _) =>
        {
            if (AppSession.NetworkManager is not null)
            {
                AppSession.NetworkManager.MessageReceived -= OnMessageReceived;
            }
        };
    }

    private async void ConfirmButton_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedFace is null)
        {
            StatusText = "Select a character first.";
            return;
        }

        if (AppSession.NetworkManager is null || AppSession.Config is null)
        {
            StatusText = "Connection is not ready.";
            return;
        }

        if (_localReady)
        {
            return;
        }

        _localReady = true;
        ConfirmButton.IsEnabled = false;

        if (AppSession.Config.Role == AppRole.Host)
        {
            _hostFaceId = SelectedFace.Id;
            StatusText = "Waiting for client to click Graj...";
        }
        else
        {
            _clientFaceId = SelectedFace.Id;
            StatusText = "Waiting for host to click Graj...";
        }

        await AppSession.NetworkManager.SendAsync(
            MessageTypes.CharacterReady,
            new CharacterReadyPayload
            {
                FaceId = SelectedFace.Id
            });

        if (AppSession.Config.Role == AppRole.Host)
        {
            await TryStartGameAsHostAsync();
        }
    }

    private void OnMessageReceived(GameMessage message)
    {
        _ = Dispatcher.InvokeAsync(async () => await HandleMessageAsync(message));
    }

    private async Task HandleMessageAsync(GameMessage message)
    {
        if (AppSession.Config is null)
        {
            return;
        }

        switch (message.Type)
        {
            case MessageTypes.CharacterReady:
            {
                CharacterReadyPayload? payload = message.Payload.Deserialize<CharacterReadyPayload>(_payloadJsonOptions);
                if (payload is null)
                {
                    return;
                }

                if (AppSession.Config.Role == AppRole.Host)
                {
                    _clientFaceId = payload.FaceId;
                    await TryStartGameAsHostAsync();
                }
                break;
            }
            case MessageTypes.GameStart:
            {
                GameStartPayload? payload = message.Payload.Deserialize<GameStartPayload>(_payloadJsonOptions);
                if (payload is null)
                {
                    return;
                }

                string localFaceId = AppSession.Config.Role == AppRole.Host
                    ? payload.HostFaceId
                    : payload.ClientFaceId;

                OpenMainGame(localFaceId);
                break;
            }
        }
    }

    private async Task TryStartGameAsHostAsync()
    {
        if (AppSession.Config is null || AppSession.NetworkManager is null)
        {
            return;
        }

        if (!_localReady || string.IsNullOrWhiteSpace(_hostFaceId) || string.IsNullOrWhiteSpace(_clientFaceId))
        {
            return;
        }

        StatusText = "Both players ready. Starting game...";

        await AppSession.NetworkManager.SendAsync(
            MessageTypes.GameStart,
            new GameStartPayload
            {
                HostFaceId = _hostFaceId,
                ClientFaceId = _clientFaceId
            });

        OpenMainGame(_hostFaceId);
    }

    private void OpenMainGame(string localFaceId)
    {
        if (AppSession.Config is null || AppSession.NetworkManager is null)
        {
            return;
        }

        MainViewModel viewModel = new(AppSession.Config, AppSession.NetworkManager, localFaceId);
        MainWindow nextWindow = new(viewModel);
        nextWindow.Show();
        Close();
    }

    private bool SetField<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return false;
        }

        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        return true;
    }
}
