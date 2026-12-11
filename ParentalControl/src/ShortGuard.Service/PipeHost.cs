using ShortGuard.Core.Ipc;

namespace ShortGuard.Service;

/// <summary>Runs the pipe that monitors talk to, for as long as the service runs.</summary>
internal sealed class PipeHost(MonitorRequestHandler handler, ILogger<PipeHost> logger) : BackgroundService
{
    protected override Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var server = new PipeServer(handler, PipeProtocol.PipeName,
            (message, ex) => logger.LogError(ex, "{Message}", message));
        logger.LogInformation("Listening for monitors on pipe '{Pipe}'.", PipeProtocol.PipeName);
        return server.RunAsync(stoppingToken);
    }
}
