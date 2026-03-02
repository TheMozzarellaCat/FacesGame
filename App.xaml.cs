using System.Windows;

namespace FacesGame;

public partial class App : Application
{
    private void OnStartup(object sender, StartupEventArgs e)
    {
        try
        {
            Exit += (_, _) => AppSession.NetworkManager?.Dispose();

            (string hostIp, int port) = AppConfig.LoadNetworkSettings();
            RoleSelectionWindow window = new(hostIp, port);
            window.Show();
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                ex.Message,
                "Configuration Error",
                MessageBoxButton.OK,
                MessageBoxImage.Error);

            Shutdown(-1);
        }
    }
}
