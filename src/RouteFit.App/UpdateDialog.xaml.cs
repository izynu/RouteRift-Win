using System.Windows;
using RouteFit.App.ViewModels;

namespace RouteFit.App;

public partial class UpdateDialog : Window
{
    private readonly MainViewModel _vm;

    public UpdateDialog(MainViewModel vm)
    {
        InitializeComponent();
        _vm = vm;
        DataContext = vm;
    }

    private void OnLater(object sender, RoutedEventArgs e) => Close();

    private async void OnUpdate(object sender, RoutedEventArgs e)
    {
        // Keep the dialog open to show real download progress; the VM launches
        // the verified installer when it finishes.
        await _vm.ApplyUpdateAsync();
    }
}
