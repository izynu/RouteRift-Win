using System.Windows;
using System.Windows.Threading;
using RouteFit.App.ViewModels;

namespace RouteFit.App;

public partial class App : Application
{
    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        DispatcherUnhandledException += (_, args) =>
        {
            MessageBox.Show($"RouteFit hit an unexpected error:\n\n{args.Exception.Message}",
                "RouteFit", MessageBoxButton.OK, MessageBoxImage.Error);
            args.Handled = true;
        };

        var vm = new MainViewModel();
        var window = new MainWindow { DataContext = vm };

        // When a check confirms a newer release, show the update dialog over the main window.
        vm.UpdateReady = () =>
        {
            var dlg = new UpdateDialog(vm) { Owner = window };
            dlg.ShowDialog();
        };

        window.Show();

        try
        {
            await vm.InitialiseAsync();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"RouteFit started, but could not read its initial state:\n\n{ex.Message}",
                "RouteFit", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        // Background update check shortly after launch (non-blocking, one-shot).
        _ = Dispatcher.InvokeAsync(async () =>
        {
            await Task.Delay(TimeSpan.FromSeconds(4));
            try { await vm.CheckForUpdatesOnStartupAsync(); } catch { /* offline is fine */ }
        });
    }
}
