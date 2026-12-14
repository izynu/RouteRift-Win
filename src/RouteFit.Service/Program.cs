using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RouteFit.Core;
using RouteFit.Service;

// RouteFit Windows service entry point.
// Uses the .NET Windows service host so the Service Control Manager receives a
// timely control response. On a non-Windows host it still runs as a console app
// (for diagnostics), but the supported target is Windows.

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddWindowsService(options => options.ServiceName = RouteFitPaths.ServiceName);
builder.Services.AddSingleton<RouteFitServiceHost>();
builder.Services.AddHostedService<IpcWorker>();

var host = builder.Build();
await host.RunAsync();

/// <summary>Runs the named-pipe server as a hosted background service.</summary>
public sealed class IpcWorker : BackgroundService
{
    private readonly RouteFitServiceHost _service;
    private readonly ILogger<IpcWorker> _log;

    public IpcWorker(RouteFitServiceHost service, ILogger<IpcWorker> log)
    {
        _service = service;
        _log = log;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _log.LogInformation("RouteFit service starting; pipe {Pipe}", IpcProtocol.PipeName);
        try
        {
            var server = new IpcServer(_service.HandleAsync);
            await server.RunAsync(stoppingToken);
        }
        catch (OperationCanceledException) { /* normal shutdown */ }
        catch (Exception ex)
        {
            _log.LogError(ex, "IPC server terminated unexpectedly");
            throw;
        }
    }
}
