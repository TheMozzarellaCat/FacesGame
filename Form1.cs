using System.Text.Json;
using FacesGame.Models;

namespace FacesGame;

public partial class Form1 : Form
{
    private static readonly JsonSerializerOptions _payloadJsonOptions = new(JsonSerializerDefaults.Web);

    private readonly AppConfig _config;
    private readonly GameManager _gameManager;
    private readonly NetworkManager _networkManager;
    private readonly CancellationTokenSource _lifetimeCts = new();
    private readonly Label _statusLabel = new();
    private readonly Label _roleLabel = new();
    private readonly Label _myFaceLabel = new();
    private readonly CheckedListBox _facesChecklist = new();
    private readonly ComboBox _guessCombo = new();
    private readonly Button _submitGuessButton = new();
    private readonly Button _rematchButton = new();

    private string _myFaceId = string.Empty;
    private bool _gameStarted;

    public Form1(AppConfig config)
    {
        _config = config;
        _gameManager = new GameManager();
        _networkManager = new NetworkManager(config);

        InitializeComponent();
        BuildUi();
        WireEvents();
    }

    private void BuildUi()
    {
        Text = "Faces Game LAN";
        Width = 900;
        Height = 640;
        StartPosition = FormStartPosition.CenterScreen;

        _roleLabel.Text = $"Role: {_config.Role}";
        _roleLabel.Left = 20;
        _roleLabel.Top = 20;
        _roleLabel.Width = 300;

        _statusLabel.Text = "Starting...";
        _statusLabel.Left = 20;
        _statusLabel.Top = 50;
        _statusLabel.Width = 840;

        _myFaceLabel.Text = "Your assigned face: waiting for game start";
        _myFaceLabel.Left = 20;
        _myFaceLabel.Top = 80;
        _myFaceLabel.Width = 840;

        _facesChecklist.Left = 20;
        _facesChecklist.Top = 120;
        _facesChecklist.Width = 300;
        _facesChecklist.Height = 420;
        _facesChecklist.CheckOnClick = true;

        foreach (Face face in _gameManager.Faces)
        {
            _facesChecklist.Items.Add(face.DisplayName);
        }

        Label guessLabel = new()
        {
            Text = "Final guess (opponent face):",
            Left = 360,
            Top = 120,
            Width = 220
        };

        _guessCombo.Left = 360;
        _guessCombo.Top = 150;
        _guessCombo.Width = 250;
        _guessCombo.DropDownStyle = ComboBoxStyle.DropDownList;
        _guessCombo.Items.AddRange(_gameManager.Faces.Select(f => f.DisplayName).Cast<object>().ToArray());

        _submitGuessButton.Text = "Submit Final Guess";
        _submitGuessButton.Left = 360;
        _submitGuessButton.Top = 190;
        _submitGuessButton.Width = 180;
        _submitGuessButton.Enabled = false;

        _rematchButton.Text = "Start / Rematch";
        _rematchButton.Left = 360;
        _rematchButton.Top = 230;
        _rematchButton.Width = 180;
        _rematchButton.Enabled = false;

        Label noteLabel = new()
        {
            Left = 360,
            Top = 280,
            Width = 500,
            Height = 120,
            Text = "Players ask questions verbally (in person). " +
                   "Cross out faces locally in the checklist. " +
                   "Only final guess/result is sent on LAN."
        };

        Controls.Add(_roleLabel);
        Controls.Add(_statusLabel);
        Controls.Add(_myFaceLabel);
        Controls.Add(_facesChecklist);
        Controls.Add(guessLabel);
        Controls.Add(_guessCombo);
        Controls.Add(_submitGuessButton);
        Controls.Add(_rematchButton);
        Controls.Add(noteLabel);
    }

    private void WireEvents()
    {
        Load += async (_, _) => await StartNetworkAsync();
        FormClosing += (_, _) =>
        {
            _lifetimeCts.Cancel();
            _networkManager.Dispose();
        };

        _networkManager.ConnectionStatusChanged += status =>
        {
            SafeUi(() => _statusLabel.Text = status);
        };

        _networkManager.MessageReceived += async message =>
        {
            await HandleMessageAsync(message);
        };

        _submitGuessButton.Click += async (_, _) => await SubmitGuessAsync();
        _rematchButton.Click += async (_, _) => await RematchAsync();
    }

    private async Task StartNetworkAsync()
    {
        try
        {
            await _networkManager.StartAsync(_lifetimeCts.Token);
            SafeUi(() =>
            {
                _rematchButton.Enabled = true;
                _statusLabel.Text = "Connected. Waiting for game start...";
            });

            if (_config.Role == AppRole.Host)
            {
                await StartGameAsHostAsync();
            }
        }
        catch (Exception ex)
        {
            SafeUi(() => _statusLabel.Text = $"Connection failed: {ex.Message}");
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

        ApplyAssignment(hostFace.Id);
        SafeUi(() => _statusLabel.Text = "Game started. Ask questions verbally and submit final guess when ready.");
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

                SafeUi(() =>
                {
                    ResetBoard();
                    ApplyAssignment(assignedId);
                    _statusLabel.Text = "Game started. Ask questions verbally and submit final guess when ready.";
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
                SafeUi(() =>
                {
                    _statusLabel.Text = correct
                        ? $"Opponent guessed {guessedName} correctly. You lose."
                        : $"Opponent guessed {guessedName} incorrectly. You are still in the game.";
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
                SafeUi(() =>
                {
                    _statusLabel.Text = payload.Correct
                        ? $"Your guess ({guessedName}) was correct. You win."
                        : $"Your guess ({guessedName}) was wrong. Keep playing.";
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
                    SafeUi(() => _statusLabel.Text = "Rematch requested. Waiting for host to start a new game.");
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

        SafeUi(() =>
        {
            _submitGuessButton.Enabled = _gameStarted;
            _myFaceLabel.Text = face is null
                ? "Your assigned face: unknown"
                : $"Your assigned face: {face.DisplayName}";
        });
    }

    private async Task SubmitGuessAsync()
    {
        if (!_gameStarted || _guessCombo.SelectedItem is not string displayName)
        {
            return;
        }

        Face? guessedFace = _gameManager.Faces.FirstOrDefault(face => face.DisplayName == displayName);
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

        SafeUi(() => _statusLabel.Text = $"Sent final guess: {guessedFace.DisplayName}. Waiting for result...");
    }

    private async Task RematchAsync()
    {
        ResetBoard();

        if (_config.Role == AppRole.Host)
        {
            await StartGameAsHostAsync();
            return;
        }

        await _networkManager.SendAsync(MessageTypes.Rematch, new RematchPayload());
        SafeUi(() => _statusLabel.Text = "Rematch requested from host.");
    }

    private void ResetBoard()
    {
        _myFaceId = string.Empty;
        _gameStarted = false;
        _submitGuessButton.Enabled = false;
        _guessCombo.SelectedIndex = -1;

        for (int i = 0; i < _facesChecklist.Items.Count; i++)
        {
            _facesChecklist.SetItemChecked(i, false);
        }

        _myFaceLabel.Text = "Your assigned face: waiting for game start";
    }

    private void SafeUi(Action action)
    {
        if (IsHandleCreated && InvokeRequired)
        {
            BeginInvoke(action);
            return;
        }

        action();
    }
}
