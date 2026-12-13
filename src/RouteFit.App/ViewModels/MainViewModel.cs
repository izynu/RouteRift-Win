using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using RouteFit.App.Services;
using RouteFit.Core;

namespace RouteFit.App.ViewModels;

/// <summary>
/// Main window state. Talks to the service over IPC; every value shown is a real
/// observation from the service, never invented. Update/Uninstall call real
/// UpdateService/UninstallService paths.
/// </summary>
public sealed class MainViewModel : INotifyPropertyChanged
{
    private readonly ServiceClient _client = new();

    public string AppVersion { get; } = typeof(MainViewModel).Assembly.GetName().Version?.ToString(3) ?? "1.0.0";

    private string _state = "Disconnected";
    public string State { get => _state; set { _state = value; OnPropertyChanged(); OnPropertyChanged(nameof(IsConnected)); OnPropertyChanged(nameof(ConnectLabel)); } }
    public bool IsConnected => State == "Connected";
    public string ConnectLabel => IsConnected ? "Disconnect" : "Connect";

    private string _exitIp = "—";
    public string ExitIp { get => _exitIp; set { _exitIp = value; OnPropertyChanged(); } }

    private string _originalIp = "—";
    public string OriginalIp { get => _originalIp; set { _originalIp = value; OnPropertyChanged(); } }

    private string _serviceState = "checking…";
    public string ServiceState { get => _serviceState; set { _serviceState = value; OnPropertyChanged(); } }

    private string _killSwitch = "unknown";
    public string KillSwitch { get => _killSwitch; set { _killSwitch = value; OnPropertyChanged(); } }

    private string _statusMessage = "";
    public string StatusMessage { get => _statusMessage; set { _statusMessage = value; OnPropertyChanged(); } }

    private double _updateProgress;
    public double UpdateProgress { get => _updateProgress; set { _updateProgress = value; OnPropertyChanged(); } }

    public ObservableCollection<EndpointRow> Locations { get; } = new();
    public ObservableCollection<string> Diagnostics { get; } = new();

    public ICommand ConnectCommand { get; }
    public ICommand RefreshCommand { get; }
    public ICommand UpdateCommand { get; }
    public ICommand UninstallCommand { get; }

    public MainViewModel()
    {
        ConnectCommand = new RelayCommand(async () => await ToggleConnectAsync());
        RefreshCommand = new RelayCommand(async () => await RefreshAsync());
        UpdateCommand = new RelayCommand(async () => await CheckUpdateAsync());
        UninstallCommand = new RelayCommand(async () => await UninstallAsync());
    }

    public async Task InitialiseAsync()
    {
        await RefreshAsync();
    }

    public async Task RefreshAsync()
    {
        var status = await _client.StatusAsync();
        if (!status.Ok)
        {
            ServiceState = "not reachable";
            StatusMessage = status.Message;
            return;
        }
        ServiceState = "running";
        State = status.State ?? "Disconnected";
        ExitIp = status.ExitIp ?? "—";
        KillSwitch = status.Data is { } d && d.TryGetProperty("killSwitch", out var ks) ? (ks.GetBoolean() ? "engaged" : "off") : "unknown";
    }

    private async Task ToggleConnectAsync()
    {
        StatusMessage = IsConnected ? "Disconnecting…" : "Connecting…";
        var resp = IsConnected ? await _client.DisconnectAsync() : await _client.ConnectAsync();
        StatusMessage = resp.Message;
        await RefreshAsync();
    }

    private async Task CheckUpdateAsync()
    {
        StatusMessage = "Checking for updates…";
        var svc = new UpdateService(AppVersion);
        var release = await svc.GetLatestAsync(default);
        if (release is null) { StatusMessage = "Could not reach GitHub (offline or no releases yet)."; return; }
        if (!svc.IsNewer(release.TagName)) { StatusMessage = $"Up to date ({AppVersion})."; return; }
        StatusMessage = $"New release {release.TagName} found. Downloading…";
        try
        {
            var path = await svc.DownloadVerifiedInstallerAsync(release, new Progress<double>(p => UpdateProgress = p), default);
            StatusMessage = $"Verified {release.TagName}. Launching installer…";
            UpdateService.LaunchInstaller(path);
        }
        catch (Exception ex)
        {
            StatusMessage = $"Update blocked: {ex.Message}";
        }
    }

    private async Task UninstallAsync()
    {
        StatusMessage = "Uninstalling RouteFit…";
        var svc = new UninstallService(m => StatusMessage = m);
        var results = await Task.Run(() => svc.Uninstall(removeData: true));
        var failed = results.Where(r => !r.Ok).ToList();
        StatusMessage = failed.Count == 0
            ? "Uninstalled. You can close the window."
            : $"Uninstall incomplete: {string.Join("; ", failed.Select(f => f.Name))}";
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public sealed record EndpointRow(string Name, string Country, string City, string Protocol);

/// <summary>Minimal async relay command.</summary>
public sealed class RelayCommand : ICommand
{
    private readonly Func<Task> _execute;
    private bool _running;
    public RelayCommand(Func<Task> execute) => _execute = execute;
    public bool CanExecute(object? parameter) => !_running;
    public async void Execute(object? parameter)
    {
        if (_running) return;
        _running = true;
        try { await _execute(); }
        finally { _running = false; }
    }
    public event EventHandler? CanExecuteChanged { add { } remove { } }
}
