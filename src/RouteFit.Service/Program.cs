using Microsoft.Extensions.Hosting;
using RouteFit.Core;
using RouteFit.Diagnostics;
using RouteFit.Networking;
using RouteFit.Service;

// RouteFit Windows service entry point.
// Runs as LocalSystem (installed by the installer). The GUI talks to it over
// the ACL-restricted named pipe; the GUI itself never needs admin.

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddWindowsService(options => options.ServiceName = RouteFitPaths.ServiceName);

var host = builder.Build();

using var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };

var service = new RouteFitServiceHost();
AppDomain.CurrentDomain.ProcessExit += (_, _) => { cts.Cancel(); service.Dispose(); };

var ipc = new IpcServer(service.HandleAsync);
Console.WriteLine($"RouteFit service starting; pipe {IpcProtocol.PipeName}");
await ipc.RunAsync(cts.Token);
