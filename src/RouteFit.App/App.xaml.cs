using System.Windows;
using System.Windows.Threading;
using RouteFit.App.ViewModels;

namespace RouteFit.App;

public partial class App : Application
{
    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // Any unhandled UI-thread exception must not silently kill the window.
        DispatcherUnhandledException += (_, args) =>
        {
            MessageBox.Show($"RouteFit hit an unexpected error:\n\n{args.Exception.Message}",
                "RouteFit", MessageBoxButton.OK, MessageBoxImage.Error);
            args.Handled = true;
        };

        var vm = new MainViewModel();
        var window = new MainWindow { DataContext = vm };
        window.Show();
        try
        {
            await vm.InitialiseAsync();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"RouteFit started, but could not read its initial state:\n\n{ex.Message}",
                "RouteFit", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }
}
