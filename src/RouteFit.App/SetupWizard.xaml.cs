using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using RouteFit.App.ViewModels;
using RouteFit.Core;
using RouteFit.Core.Providers;

namespace RouteFit.App;

/// <summary>
/// First-run setup wizard. Guides the user from welcome to a validated configuration
/// without ever auto-connecting or fetching provider credentials.
/// </summary>
public partial class SetupWizard : Window
{
    private readonly MainViewModel _vm;
    private int _step; // 0 welcome, 1 source, 2 import, 3 done
    private string? _importedId;

    public SetupWizard(MainViewModel vm)
    {
        InitializeComponent();
        _vm = vm;
        DataContext = vm;
        ShowStep(0);
    }

    private void ShowStep(int step)
    {
        _step = step;
        PanelWelcome.Visibility = step == 0 ? Visibility.Visible : Visibility.Collapsed;
        PanelSource.Visibility = step == 1 ? Visibility.Visible : Visibility.Collapsed;
        PanelImport.Visibility = step == 2 ? Visibility.Visible : Visibility.Collapsed;
        PanelDone.Visibility = step == 3 ? Visibility.Visible : Visibility.Collapsed;
        BtnBack.IsEnabled = step is 2 or 1;
        BtnNext.Content = step switch { 0 => "Get started", 1 => "Continue", 2 => "Finish", _ => "Close" };
        BtnNext.Visibility = step == 3 ? Visibility.Collapsed : Visibility.Visible;
        if (step == 2) RefreshImportSummary();
    }

    private void OnBack(object sender, RoutedEventArgs e)
    {
        if (_step > 0) ShowStep(_step - 1);
    }

    private async void OnNext(object sender, RoutedEventArgs e)
    {
        if (_step == 0) { ShowStep(1); return; }
        if (_step == 1) { ShowStep(2); return; }
        if (_step == 2)
        {
            if (_importedId is null)
            {
                WizardStatus.Text = "Import a configuration first, or choose 'Open VPNBook guide' to get one.";
                return;
            }
            var store = new SettingsStore();
            store.Save(store.Load() with { SetupComplete = true });
            ShowStep(3);
        }
    }

    private void OnClose(object sender, RoutedEventArgs e) => Close();

    private void ChooseImport(object sender, RoutedEventArgs e) => _ = DoImportAsync(providerGuide: false);

    private void ChooseVpnBook(object sender, RoutedEventArgs e)
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(VpnBookProvider.OfficialUrl) { UseShellExecute = true });
            WizardStatus.Text = "Opened the official VPNBook WireGuard page. Download a .conf there, then click 'Choose file'.";
        }
        catch (Exception ex) { WizardStatus.Text = $"Could not open browser: {ex.Message}"; }
    }

    private void ChooseExisting(object sender, RoutedEventArgs e)
    {
        if (_vm.Locations.Count == 0) { WizardStatus.Text = "No saved connections yet. Import one."; return; }
        var first = _vm.Locations[0];
        _importedId = first.Id;
        _vm.SelectedEndpoint = first;
        WizardStatus.Text = $"Using saved connection: {first.Name}.";
    }

    private void PickFile(object sender, RoutedEventArgs e) => _ = DoImportAsync(providerGuide: false);

    private async Task DoImportAsync(bool providerGuide)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Select a WireGuard configuration",
            Filter = "WireGuard config (*.conf)|*.conf|All files (*.*)|*.*",
            CheckFileExists = true,
        };
        if (dlg.ShowDialog() != true) return;

        try
        {
            var text = File.ReadAllText(dlg.FileName);
            var cfg = WireGuardConfigParser.Parse(text); // validate locally first
            // Route through the service so the key is stored with DPAPI.
            var resp = await _vm.ImportConfigTextAsync(text);
            if (!resp.Ok) { WizardStatus.Text = $"Invalid configuration: {resp.Message}"; return; }
            _importedId = cfg.Endpoint.Id;
            var verb = resp.Message.StartsWith("updated") ? "Replaced existing" : "Imported";
            WizardStatus.Text = $"{verb} connection: {cfg.Endpoint.Host}:{cfg.Endpoint.Port} ({cfg.Endpoint.Protocol}).";
            RefreshImportSummary();
        }
        catch (Exception ex)
        {
            WizardStatus.Text = $"Invalid configuration: {ex.Message}";
        }
    }

    private void RefreshImportSummary()
    {
        SummaryPanel.Children.Clear();
        if (_importedId is null)
        {
            SummaryPanel.Children.Add(new TextBlock { Text = "No connection imported yet.", Foreground = (Brush)FindResource("MutedBrush") });
            return;
        }
        var ep = _vm.Locations.FirstOrDefault(l => l.Id == _importedId);
        if (ep is null) return;
        foreach (var (k, v) in new[] { ("Connection", ep.Name), ("Host", ep.Host), ("Protocol", ep.Protocol) })
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 0) };
            row.Children.Add(new TextBlock { Text = k + "  ", Width = 90, Foreground = (Brush)FindResource("MutedBrush") });
            row.Children.Add(new TextBlock { Text = v, Foreground = (Brush)FindResource("TextBrush") });
            SummaryPanel.Children.Add(row);
        }
    }
}
