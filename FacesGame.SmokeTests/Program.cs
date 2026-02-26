using FacesGame;

List<(string Name, Action Test)> tests =
[
    ("GameManager exposes 24 unique faces", TestFaceCatalog),
    ("GenerateAssignments always returns two different faces", TestAssignmentsAreDifferent),
    ("FindById is case-insensitive", TestFindByIdCaseInsensitive),
    ("AppConfig.Load parses valid config", TestAppConfigValid),
    ("AppConfig.Load rejects invalid role", TestAppConfigInvalidRole)
];

int passed = 0;

foreach ((string name, Action test) in tests)
{
    try
    {
        test();
        Console.WriteLine($"[PASS] {name}");
        passed++;
    }
    catch (Exception ex)
    {
        Console.WriteLine($"[FAIL] {name}");
        Console.WriteLine($"       {ex.Message}");
    }
}

Console.WriteLine();
Console.WriteLine($"Result: {passed}/{tests.Count} passed");

Environment.ExitCode = passed == tests.Count ? 0 : 1;

static void TestFaceCatalog()
{
    GameManager gameManager = new();

    Assert(gameManager.Faces.Count == 24, $"Expected 24 faces but got {gameManager.Faces.Count}.");
    Assert(gameManager.Faces.Select(face => face.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count() == 24,
        "Face IDs should be unique.");
}

static void TestAssignmentsAreDifferent()
{
    GameManager gameManager = new();

    for (int i = 0; i < 500; i++)
    {
        (var hostFace, var clientFace) = gameManager.GenerateAssignments();
        Assert(!hostFace.Id.Equals(clientFace.Id, StringComparison.OrdinalIgnoreCase),
            "Host and client faces should never be the same.");
    }
}

static void TestFindByIdCaseInsensitive()
{
    GameManager gameManager = new();
    var found = gameManager.FindById("ALEX");

    Assert(found is not null, "Expected to find face 'alex'.");
    Assert(found!.Id.Equals("alex", StringComparison.OrdinalIgnoreCase),
        $"Expected id 'alex' but got '{found.Id}'.");
}

static void TestAppConfigValid()
{
    string configContent = """
        role=host
        host_ip=127.0.0.1
        port=5000
        """;

    WithTemporaryConfig(configContent, () =>
    {
        AppConfig config = AppConfig.Load();

        Assert(config.Role == AppRole.Host, "Expected role=Host.");
        Assert(config.HostIp == "127.0.0.1", $"Expected host_ip=127.0.0.1 but got {config.HostIp}.");
        Assert(config.Port == 5000, $"Expected port=5000 but got {config.Port}.");
    });
}

static void TestAppConfigInvalidRole()
{
    string configContent = """
        role=teacher
        host_ip=127.0.0.1
        port=5000
        """;

    WithTemporaryConfig(configContent, () =>
    {
        bool thrown = false;
        try
        {
            _ = AppConfig.Load();
        }
        catch (InvalidOperationException)
        {
            thrown = true;
        }

        Assert(thrown, "Expected InvalidOperationException for invalid role.");
    });
}

static void WithTemporaryConfig(string content, Action assertion)
{
    string configPath = Path.Combine(AppContext.BaseDirectory, "config.txt");
    string backupPath = $"{configPath}.bak_smoketest";
    bool hadOriginalConfig = File.Exists(configPath);

    if (hadOriginalConfig)
    {
        File.Copy(configPath, backupPath, overwrite: true);
    }

    try
    {
        File.WriteAllText(configPath, content);
        assertion();
    }
    finally
    {
        if (hadOriginalConfig && File.Exists(backupPath))
        {
            File.Copy(backupPath, configPath, overwrite: true);
            File.Delete(backupPath);
        }
        else if (File.Exists(configPath))
        {
            File.Delete(configPath);
        }
    }
}

static void Assert(bool condition, string message)
{
    if (!condition)
    {
        throw new InvalidOperationException(message);
    }
}
