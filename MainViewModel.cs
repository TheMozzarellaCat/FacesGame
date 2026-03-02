using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Windows;
using FacesGame.Models;

namespace FacesGame;

public sealed class MainViewModel : INotifyPropertyChanged, IDisposable
{
    private static readonly JsonSerializerOptions _payloadJsonOptions = new(JsonSerializerDefaults.Web);

    private readonly AppConfig _config;
    private readonly GameManager _gameManager;
    private readonly NetworkManager _networkManager;
    private readonly CancellationTokenSource _lifetimeCts = new();
    private readonly bool _ownsNetworkManager;
    private readonly bool _startNetworkOnInitialize;
    private readonly string? _initialAssignedFaceId;

    private string _myFaceId = string.Empty;
    private bool _gameStarted;
    private string? _selectedGuess;
    private string _statusText = "Starting...";
    private string _myFaceText = "Your assigned face: waiting for game start";
    private bool _canRematch;
    private string _bannerImagePath = "pack://siteoforigin:,,,/assets/baners/selectCharacter.png";

    public event PropertyChangedEventHandler? PropertyChanged;

    public ObservableCollection<FaceItemViewModel> Faces { get; }
    public ObservableCollection<string> GuessOptions { get; }
    public IReadOnlyList<FaceItemViewModel> FacesRow1 { get; }
    public IReadOnlyList<FaceItemViewModel> FacesRow2 { get; }

    public string RoleText => $"Role: {_config.Role}";

    public string RoleBadgeImagePath => _config.Role == AppRole.Host
        ? "pack://siteoforigin:,,,/assets/btns/host.png"
        : "pack://siteoforigin:,,,/assets/btns/klient.png";

    public string BannerImagePath
    {
        get => _bannerImagePath;
        private set => SetField(ref _bannerImagePath, value);
    }

    public string StatusText
    {
        get => _statusText;
        private set => SetField(ref _statusText, value);
    }

    public string MyFaceText
    {
        get => _myFaceText;
        private set => SetField(ref _myFaceText, value);
    }

    public string? SelectedGuess
    {
        get => _selectedGuess;
        set
        {
            if (SetField(ref _selectedGuess, value))
            {
                SubmitGuessCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public AsyncRelayCommand SubmitGuessCommand { get; }
    public AsyncRelayCommand RematchCommand { get; }

    public MainViewModel(AppConfig config)
        : this(config, new NetworkManager(config), ownsNetworkManager: true, startNetworkOnInitialize: true, initialAssignedFaceId: null)
    {
    }

    public MainViewModel(AppConfig config, NetworkManager networkManager, string? initialAssignedFaceId)
        : this(config, networkManager, ownsNetworkManager: false, startNetworkOnInitialize: false, initialAssignedFaceId)
    {
    }

    private MainViewModel(
        AppConfig config,
        NetworkManager networkManager,
        bool ownsNetworkManager,
        bool startNetworkOnInitialize,
        string? initialAssignedFaceId)
    {
        _config = config;
        _gameManager = new GameManager();
        _networkManager = networkManager;
        _ownsNetworkManager = ownsNetworkManager;
        _startNetworkOnInitialize = startNetworkOnInitialize;
        _initialAssignedFaceId = initialAssignedFaceId;

        Faces = new ObservableCollection<FaceItemViewModel>(
            _gameManager.Faces.Select(face => new FaceItemViewModel(face.DisplayName)));

        FaceItemViewModel[] boardFaces = Faces.Take(15).ToArray();
        FacesRow1 = boardFaces.Take(8).ToArray();
        FacesRow2 = boardFaces.Skip(8).Take(7).ToArray();

        GuessOptions = new ObservableCollection<string>(
            _gameManager.Faces.Select(face => face.DisplayName));

        SubmitGuessCommand = new AsyncRelayCommand(SubmitGuessAsync, CanSubmitGuess);
        RematchCommand = new AsyncRelayCommand(RematchAsync, () => _canRematch);

        _networkManager.ConnectionStatusChanged += status =>
        {
            _ = RunOnUiAsync(() => SetStatus(status));
        };

        _networkManager.MessageReceived += async message =>
        {
            await HandleMessageAsync(message);
        };
    }

    public async Task InitializeAsync()
    {
        try
        {
            if (_startNetworkOnInitialize)
            {
                await _networkManager.StartAsync(_lifetimeCts.Token);
            }

            await RunOnUiAsync(() =>
            {
                _canRematch = true;
                RematchCommand.RaiseCanExecuteChanged();
                if (string.IsNullOrWhiteSpace(_initialAssignedFaceId))
                {
                    SetStatus("Connected. Waiting for game start...");
                }
            });

            if (!string.IsNullOrWhiteSpace(_initialAssignedFaceId))
            {
                await RunOnUiAsync(() =>
                {
                    ApplyAssignment(_initialAssignedFaceId!);
                    SetStatus("Game started. Ask questions verbally and submit final guess when ready.");
                });
            }
            else if (_config.Role == AppRole.Host)
            {
                await StartGameAsHostAsync();
            }
        }
        catch (Exception ex)
        {
            await RunOnUiAsync(() => SetStatus($"Connection failed: {ex.Message}"));
        }
    }

    private async Task StartGameAsHostAsync()
    {
        (Face hostFace, Face clientFace) = _gameManager.GenerateAssignments();

        await _networkManager.SendAsync(
            MessageTypes.GameStart,
            new GameStartPayload
            {
                HostFaceId = hostFace.Id,
                ClientFaceId = clientFace.Id
            });

        await RunOnUiAsync(() =>
        {
            ApplyAssignment(hostFace.Id);
            SetStatus("Game started. Ask questions verbally and submit final guess when ready.");
        });
    }

    private async Task HandleMessageAsync(GameMessage message)
    {
        switch (message.Type)
        {
            case MessageTypes.GameStart:
            {
                GameStartPayload? payload = message.Payload.Deserialize<GameStartPayload>(_payloadJsonOptions);
                if (payload is null)
                {
                    return;
                }

                string assignedId = _config.Role == AppRole.Host
                    ? payload.HostFaceId
                    : payload.ClientFaceId;

                await RunOnUiAsync(() =>
                {
                    ResetBoard();
                    ApplyAssignment(assignedId);
                    SetStatus("Game started. Ask questions verbally and submit final guess when ready.");
                });
                break;
            }
            case MessageTypes.FinalGuess:
            {
                FinalGuessPayload? payload = message.Payload.Deserialize<FinalGuessPayload>(_payloadJsonOptions);
                if (payload is null)
                {
                    return;
                }

                bool correct = payload.GuessedFaceId.Equals(_myFaceId, StringComparison.OrdinalIgnoreCase);

                await _networkManager.SendAsync(
                    MessageTypes.GuessResult,
                    new GuessResultPayload
                    {
                        Correct = correct,
                        GuessedFaceId = payload.GuessedFaceId
                    });

                string guessedName = _gameManager.FindById(payload.GuessedFaceId)?.DisplayName ?? payload.GuessedFaceId;
                await RunOnUiAsync(() =>
                {
                    SetStatus(correct
                        ? $"Opponent guessed {guessedName} correctly. You lose."
                        : $"Opponent guessed {guessedName} incorrectly. You are still in the game.");
                });
                break;
            }
            case MessageTypes.GuessResult:
            {
                GuessResultPayload? payload = message.Payload.Deserialize<GuessResultPayload>(_payloadJsonOptions);
                if (payload is null)
                {
                    return;
                }

                string guessedName = _gameManager.FindById(payload.GuessedFaceId)?.DisplayName ?? payload.GuessedFaceId;
                await RunOnUiAsync(() =>
                {
                    SetStatus(payload.Correct
                        ? $"Your guess ({guessedName}) was correct. You win."
                        : $"Your guess ({guessedName}) was wrong. Keep playing.");
                });
                break;
            }
            case MessageTypes.Rematch:
            {
                if (_config.Role == AppRole.Host)
                {
                    await StartGameAsHostAsync();
                }
                else
                {
                    await RunOnUiAsync(() =>
                        SetStatus("Rematch requested. Waiting for host to start a new game."));
                }
                break;
            }
        }
    }

    private void ApplyAssignment(string faceId)
    {
        _myFaceId = faceId;
        Face? face = _gameManager.FindById(faceId);
        _gameStarted = face is not null;

        SubmitGuessCommand.RaiseCanExecuteChanged();

        MyFaceText = face is null
            ? "Your assigned face: unknown"
            : $"Your assigned face: {face.DisplayName}";

        BannerImagePath = "pack://siteoforigin:,,,/assets/baners/playerCharacter.png";
    }

    private bool CanSubmitGuess()
    {
        return _gameStarted && !string.IsNullOrWhiteSpace(SelectedGuess);
    }

    private async Task SubmitGuessAsync()
    {
        if (!_gameStarted || string.IsNullOrWhiteSpace(SelectedGuess))
        {
            return;
        }

        Face? guessedFace = _gameManager.Faces.FirstOrDefault(face => face.DisplayName == SelectedGuess);
        if (guessedFace is null)
        {
            return;
        }

        await _networkManager.SendAsync(
            MessageTypes.FinalGuess,
            new FinalGuessPayload
            {
                GuessedFaceId = guessedFace.Id
            });

        await RunOnUiAsync(() =>
            SetStatus($"Sent final guess: {guessedFace.DisplayName}. Waiting for result..."));
    }

    private async Task RematchAsync()
    {
        await RunOnUiAsync(ResetBoard);

        if (_config.Role == AppRole.Host)
        {
            await StartGameAsHostAsync();
            return;
        }

        await _networkManager.SendAsync(MessageTypes.Rematch, new RematchPayload());
        await RunOnUiAsync(() => SetStatus("Rematch requested from host."));
    }

    private void ResetBoard()
    {
        _myFaceId = string.Empty;
        _gameStarted = false;
        SelectedGuess = null;

        foreach (FaceItemViewModel face in Faces)
        {
            face.IsChecked = false;
        }

        MyFaceText = "Your assigned face: waiting for game start";
        BannerImagePath = "pack://siteoforigin:,,,/assets/baners/selectCharacter.png";
        SubmitGuessCommand.RaiseCanExecuteChanged();
    }

    private void SetStatus(string status)
    {
        StatusText = status;
        BannerImagePath = ResolveBannerPath(status);
    }

    private static string ResolveBannerPath(string status)
    {
        if (status.Contains("You win", StringComparison.OrdinalIgnoreCase))
        {
            return "pack://siteoforigin:,,,/assets/baners/win.png";
        }

        if (status.Contains("You lose", StringComparison.OrdinalIgnoreCase))
        {
            return "pack://siteoforigin:,,,/assets/baners/lose.png";
        }

        if (status.Contains("Opponent guessed", StringComparison.OrdinalIgnoreCase))
        {
            return "pack://siteoforigin:,,,/assets/baners/enemyCharacter.png";
        }

        if (status.Contains("Game started", StringComparison.OrdinalIgnoreCase)
            || status.Contains("waiting for result", StringComparison.OrdinalIgnoreCase))
        {
            return "pack://siteoforigin:,,,/assets/baners/playerCharacter.png";
        }

        return "pack://siteoforigin:,,,/assets/baners/selectCharacter.png";
    }

    private static Task RunOnUiAsync(Action action)
    {
        var dispatcher = Application.Current.Dispatcher;
        if (dispatcher.CheckAccess())
        {
            action();
            return Task.CompletedTask;
        }

        return dispatcher.InvokeAsync(action).Task;
    }

    public void Dispose()
    {
        _lifetimeCts.Cancel();
        if (_ownsNetworkManager)
        {
            _networkManager.Dispose();
        }
        _lifetimeCts.Dispose();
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
