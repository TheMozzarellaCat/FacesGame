using System.Net;
using System.IO;

namespace FacesGame;

public enum AppRole
{
    Host,
    Client
}

public sealed class AppConfig
{
    public AppRole Role { get; init; }
    public string HostIp { get; init; } = "127.0.0.1";
    public int Port { get; init; } = 5000;

    public static (string HostIp, int Port) LoadNetworkSettings()
    {
        string configPath = Path.Combine(AppContext.BaseDirectory, "config.txt");
        if (!File.Exists(configPath))
        {
            throw new FileNotFoundException(
                $"Could not find config.txt next to the app executable at: {configPath}");
        }

        Dictionary<string, string> values = ParseConfigValues(configPath);

        string hostIp = values.TryGetValue("host_ip", out string? configuredIp)
            ? configuredIp
            : "127.0.0.1";

        if (!IPAddress.TryParse(hostIp, out _))
        {
            throw new InvalidOperationException("Invalid host_ip in config.txt.");
        }

        int port = 5000;
        if (values.TryGetValue("port", out string? portValue) && !int.TryParse(portValue, out port))
        {
            throw new InvalidOperationException("Invalid port in config.txt.");
        }

        return (hostIp, port);
    }

    public static AppConfig Load()
    {
        string configPath = Path.Combine(AppContext.BaseDirectory, "config.txt");
        if (!File.Exists(configPath))
        {
            throw new FileNotFoundException(
                $"Could not find config.txt next to the app executable at: {configPath}");
        }

        Dictionary<string, string> values = ParseConfigValues(configPath);

        if (!values.TryGetValue("role", out string? roleValue))
        {
            throw new InvalidOperationException("Missing 'role' in config.txt.");
        }

        AppRole role = roleValue.Equals("host", StringComparison.OrdinalIgnoreCase)
            ? AppRole.Host
            : roleValue.Equals("client", StringComparison.OrdinalIgnoreCase)
                ? AppRole.Client
                : throw new InvalidOperationException("Invalid role in config.txt. Use 'host' or 'client'.");

        (string hostIp, int port) = LoadNetworkSettings();

        return new AppConfig
        {
            Role = role,
            HostIp = hostIp,
            Port = port
        };
    }

    private static Dictionary<string, string> ParseConfigValues(string configPath)
    {
        Dictionary<string, string> values = new(StringComparer.OrdinalIgnoreCase);

        foreach (string rawLine in File.ReadAllLines(configPath))
        {
            string line = rawLine.Trim();
            if (string.IsNullOrWhiteSpace(line) || line.StartsWith('#'))
            {
                continue;
            }

            int separatorIndex = line.IndexOf('=');
            if (separatorIndex <= 0 || separatorIndex == line.Length - 1)
            {
                continue;
            }

            string key = line[..separatorIndex].Trim();
            string value = line[(separatorIndex + 1)..].Trim();
            values[key] = value;
        }

        return values;
    }
}
