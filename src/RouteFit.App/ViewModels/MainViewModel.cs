using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using System.Windows.Threading;
using RouteFit.App.Services;
using RouteFit.Core;

namespace RouteFit.App.ViewModels;

/// <summary>
/// Main window state. Talks to the service over IPC; every value shown is a real
/// observation from the service, never invented. Real operations:
///   - import a WireGuard .conf (parsed, key stored via the service)
///   - select an endpoint and connect/disconnect
///   - live connection timer and byte counters
///   - update and uninstall the product
/// </summary>
public sealed class MainViewModel : INotifyPropertyChanged
{
    private readonly ServiceClient _client = new();
    private readonly ProfileStore _profiles = new();
    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromSeconds(1) };
    private DateTimeOffset _connectedSince;

    public MainViewModel()
    {
        ConnectCommand = new RelayCommand(async () => await ToggleConnectAsync());
        RefreshCommand = new RelayCommand(async () => await RefreshAsync());
        UpdateCommand = new RelayCommand(async () => await CheckUpdateAsync());
        UninstallCommand = new RelayCommand(async () => await UninstallAsync());
        ImportCommand = new RelayCommand(async () => await ImportFromPathAsync(_importPath));
        SelectEndpointCommand = new RelayCommand(async () => await SelectEndpointsAsync());
        SignInCommand = new RelayCommand(async () => await SignInAsync());
        ConnectViaBackendCommand = new RelayCommand(async () => await ConnectViaBackendAsync());
        _tick.Tick += (_, _) => { if (IsConnected) OnPropertyChanged(nameof(Elapsed)); };
        _tick.Start();
    }

    public string AppVersion { get; } = typeof(MainViewModel).Assembly.GetName().Version?.ToString(3) ?? "1.0.0";

    // ----- connection state -----
    private string _state = "Disconnected";
    public string State { get => _state; set { _state = value; OnPropertyChanged(); OnPropertyChanged(nameof(IsConnected)); OnPropertyChanged(nameof(IsConnecting)); OnPropertyChanged(nameof(ConnectLabel)); OnPropertyChanged(nameof(StatusText)); } }
    public bool IsConnected => State is "Connected" or "ProtectionDegraded";
    public bool IsConnecting => State is "Connecting" or "Reconnecting";
    public string ConnectLabel => IsConnected ? "Disconnect" : (IsConnecting ? "Cancel" : "Connect");
    public string StatusText => State switch
    {
        "Connected" => "Protected",
        "ProtectionDegraded" => "Protected (limited)",
        "Connecting" => "Connecting…",
        "Reconnecting" => "Reconnecting…",
        "Disconnecting" => "Disconnecting…",
        "Blocked" => "Blocked (kill switch)",
        "Failed" => "Connection failed",
        _ => "Not connected",
    };

    public string Elapsed => IsConnected
        ? (DateTimeOffset.Now - _connectedSince) is var t ? $"{(int)t.TotalHours:00}:{t.Minutes:00}:{t.Seconds:00}" : "00:00:00"
        : "00:00:00";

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

    private string _importPath = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");

    // Account / backend sign-in
    private string _accountEmail = "";
    public string AccountEmail { get => _accountEmail; set { _accountEmail = value; OnPropertyChanged(); } }
    private string _accountPassword = "";
    public string AccountPassword { get => _accountPassword; set { _accountPassword = value; OnPropertyChanged(); } }
    private string _backendUrl = "https://api.routefit.example";
    public string BackendUrl { get => _backendUrl; set { _backendUrl = value; OnPropertyChanged(); } }
    private bool _signedIn;
    public bool SignedIn { get => _signedIn; set { _signedIn = value; OnPropertyChanged(); OnPropertyChanged(nameof(AccountLabel)); } }
    public string AccountLabel => _signedIn ? AccountEmail : "Not signed in";
    private string? _sessionRefresh;
    private string? _devicePrivateKey;
    public ICommand SignInCommand { get; }
    public ICommand ConnectViaBackendCommand { get; }
    public string ImportPath { get => _importPath; set { _importPath = value; OnPropertyChanged(); } }

    private double _updateProgress;
    public double UpdateProgress { get => _updateProgress; set { _updateProgress = value; OnPropertyChanged(); OnPropertyChanged(nameof(UpdateProgressPct)); } }
    public int UpdateProgressPct => (int)(_updateProgress * 100);

    // Available-update state, populated only after a real check confirms one.
    private ReleaseInfo? _availableUpdate;
    public ReleaseInfo? AvailableUpdate { get => _availableUpdate; set { _availableUpdate = value; OnPropertyChanged(); OnPropertyChanged(nameof(HasUpdate)); OnPropertyChanged(nameof(AvailableVersion)); OnPropertyChanged(nameof(ReleaseNotes)); } }
    public bool HasUpdate => _availableUpdate is not null;
    public string AvailableVersion => _availableUpdate?.TagName ?? "";
    public string ReleaseNotes => _availableUpdate?.Body ?? "(no release notes published)";
    public string ReleaseDate => _availableUpdate is null ? "" : _availableUpdate.PublishedAt.UtcDateTime.ToString("yyyy-MM-dd");
    public string ReleaseSize => _availableUpdate is null ? "" : FormatSize(_availableUpdate.Assets.Sum(a => a.Size));

    [System.Text.Json.Serialization.JsonIgnore]
    public Action? UpdateReady { get; set; }  // raised to open the update dialog

    private static string FormatSize(long bytes) => bytes <= 0 ? "unknown" : $"{bytes / 1024.0 / 1024.0:0.0} MB";

    private EndpointRow? _selectedEndpoint;
    public EndpointRow? SelectedEndpoint { get => _selectedEndpoint; set { _selectedEndpoint = value; OnPropertyChanged(); OnPropertyChanged(nameof(HasEndpoint)); } }
    public bool HasEndpoint => SelectedEndpoint is not null;
    public string EndpointLabel => SelectedEndpoint?.Name ?? "No server selected";

    public ObservableCollection<EndpointRow> Locations { get; } = new();
    public ObservableCollection<string> Diagnostics { get; } = new();

    public ICommand ConnectCommand { get; }
    public ICommand RefreshCommand { get; }
    public ICommand UpdateCommand { get; }
    public ICommand UninstallCommand { get; }
    public ICommand ImportCommand { get; }
    public ICommand SelectEndpointCommand { get; }

    public async Task InitialiseAsync()
    {
        var st = new SettingsStore().Load();
        BackendUrl = st.BackendUrl; AccountEmail = st.AccountEmail ?? "";
        LoadEndpoints();
        await RefreshAsync();
    }

    /// <summary>Reads endpoints from the shared profile store.</summary>
    public void LoadEndpoints()
    {
        try
        {
            Locations.Clear();
            foreach (var e in _profiles.List())
                Locations.Add(new EndpointRow(e.Id, e.DisplayName, e.Country, e.City, e.Protocol.ToString(), e.Host));
            if (SelectedEndpoint is null && Locations.Count > 0)
                SelectedEndpoint = Locations[0];
        }
        catch (Exception ex)
        {
            StatusMessage = $"Could not read profiles: {ex.Message}";
        }
        OnPropertyChanged(nameof(EndpointLabel));
    }

    /// <summary>Register with the backend, then sign in and provision a config.</summary>
    public async Task SignInAsync()
    {
        if (string.IsNullOrWhiteSpace(AccountEmail) || string.IsNullOrWhiteSpace(AccountPassword))
        { StatusMessage = "Enter email and password first."; return; }
        try
        {
            StatusMessage = "Signing in…";
            var client = new BackendClient(BackendUrl);
            // Key is generated locally; only the public key leaves the device.
            var (priv, pub) = WireGuardKeys.GenerateKeyPair();
            _devicePrivateKey = priv;
            BackendClient.Session session;
            try { session = await client.LoginAsync(AccountEmail, AccountPassword, pub, Environment.MachineName); }
            catch (BackendException ex) when (ex.Message.Contains("401"))
            {
                // Try registering, then log in.
                await client.RegisterAsync(AccountEmail, AccountPassword);
                session = await client.LoginAsync(AccountEmail, AccountPassword, pub, Environment.MachineName);
            }
            _sessionRefresh = session.RefreshToken;
            SignedIn = true;
            var store = new SettingsStore(); store.Save(store.Load() with { AccountEmail = AccountEmail, BackendUrl = BackendUrl });
            StatusMessage = $"Signed in as {AccountEmail}.";
        }
        catch (Exception ex) { StatusMessage = $"Sign-in failed: {ex.Message}"; }
    }

    /// <summary>Provision a server from the backend and connect through the service.</summary>
    public async Task ConnectViaBackendAsync()
    {
        if (!SignedIn || _devicePrivateKey is null) { StatusMessage = "Sign in first."; return; }
        try
        {
            StatusMessage = "Provisioning from RouteFit…";
            var client = new BackendClient(BackendUrl);
            // Re-login with the SAME device public key registered at sign-in, so the
            // backend reuses this device rather than creating a new one.
            var session = await client.LoginAsync(AccountEmail, AccountPassword, WireGuardKeys.DerivePublicKey(_devicePrivateKey), Environment.MachineName);
            var cfg = await client.ProvisionAsync(null);
            var wgConfig = BackendClient.BuildWireGuardConfig(cfg, _devicePrivateKey);
            // Hand the provisioned config to the privileged service, which stores the key and connects.
            var resp = await _client.SendAsync(new IpcRequest(IpcCommands.ImportConfig, new() { ["config"] = wgConfig }));
            if (!resp.Ok) { StatusMessage = $"Provision failed: {resp.Message}"; return; }
            var conn = await _client.ConnectAsync();
            StatusMessage = conn.Message;
            await RefreshAsync();
            _ = session;
        }
        catch (Exception ex) { StatusMessage = $"Connect failed: {ex.Message}"; }
    }

    public async Task ImportFromPathAsync(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) { StatusMessage = "Choose a WireGuard .conf file first."; return; }
        try
        {
            var text = File.ReadAllText(path);
            // Validate locally first for an immediate, clear error.
            var cfg = WireGuardConfigParser.Parse(text);
            // The service stores the profile and the DPAPI-protected private key.
            var resp = await _client.SendAsync(new IpcRequest(IpcCommands.ImportConfig,
                new() { ["config"] = text }));
            if (!resp.Ok) { StatusMessage = $"Import failed: {resp.Message}"; return; }
            StatusMessage = $"Imported {cfg.Endpoint.DisplayName} ({cfg.Endpoint.Host}:{cfg.Endpoint.Port})";
            LoadEndpoints();
            SelectedEndpoint = Locations.FirstOrDefault(l => l.Id == cfg.Endpoint.Id);
        }
        catch (Exception ex)
        {
            StatusMessage = $"Import failed: {ex.Message}";
        }
    }

    private Task SelectEndpointsAsync()
    {
        if (SelectedEndpoint is not null)
            StatusMessage = $"Selected {SelectedEndpoint.Name}";
        return Task.CompletedTask;
    }

    public async Task RefreshAsync()
    {
        var status = await _client.StatusAsync();
        if (!status.Ok)
        {
            ServiceState = "not reachable";
            StatusMessage = status.Message;
            State = "Disconnected";
            return;
        }
        ServiceState = "running";
        var prev = State;
        State = status.State ?? "Disconnected";
        if (State == "Connected" && prev != "Connected") _connectedSince = DateTimeOffset.Now;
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

    /// <summary>
    /// Startup update check. Only surfaces the dialog when a newer version is
    /// available and the user has not skipped that exact version.
    /// </summary>
    public async Task CheckForUpdatesOnStartupAsync()
    {
        var settings = new SettingsStore().Load();
        var svc = new UpdateService(AppVersion);
        var release = await svc.GetLatestAsync(default);
        if (release is null) return;
        if (!svc.IsNewer(release.TagName)) return;
        if (string.Equals(settings.SkippedUpdateVersion, release.TagName, StringComparison.OrdinalIgnoreCase)) return;
        AvailableUpdate = release;
        UpdateReady?.Invoke();
    }

    /// <summary>Records the currently-offered version as skipped.</summary>
    public void SkipCurrentUpdate()
    {
        if (_availableUpdate is null) return;
        var store = new SettingsStore();
        store.Save(store.Load() with { SkippedUpdateVersion = _availableUpdate.TagName });
        AvailableUpdate = null;
    }

    private async Task CheckUpdateAsync()
    {
        StatusMessage = "Checking for updates…";
        var svc = new UpdateService(AppVersion);
        var release = await svc.GetLatestAsync(default);
        if (release is null) { StatusMessage = "Could not reach GitHub (offline or no releases yet)."; return; }
        if (!svc.IsNewer(release.TagName)) { StatusMessage = $"Up to date ({AppVersion})."; _availableUpdate = null; OnPropertyChanged(nameof(HasUpdate)); return; }
        AvailableUpdate = release;
        StatusMessage = $"Update {release.TagName} available.";
        UpdateReady?.Invoke();
    }

    /// <summary>Downloads, verifies, and launches the installer for the available update.</summary>
    public async Task ApplyUpdateAsync()
    {
        if (_availableUpdate is null) return;
        StatusMessage = $"Downloading {_availableUpdate.TagName}…";
        try
        {
            var svc = new UpdateService(AppVersion);
            var path = await svc.DownloadVerifiedInstallerAsync(_availableUpdate, new Progress<double>(p => UpdateProgress = p), default);
            StatusMessage = $"Verified. Launching installer for {_availableUpdate.TagName}…";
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

public sealed record EndpointRow(string Id, string Name, string Country, string City, string Protocol, string Host);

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
        finally { _running = false; CanExecuteChanged?.Invoke(this, EventArgs.Empty); }
    }
    public event EventHandler? CanExecuteChanged;
}
