using System.Windows;

namespace HostSpike;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        LaunchOptions options;
        try
        {
            options = LaunchOptions.Parse(e.Args);
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "HostSpike", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(2);
            return;
        }

        var window = new MainWindow(options);
        MainWindow = window;
        window.Show();
    }
}
