using Cleanse.Core.Abstractions;
using Cleanse.Core.Commands.Maintenance;
using Cleanse.Core.Domain;

namespace Cleanse.Api.Maintenance;

/// <summary>
/// Moves the issues left In progress to To do when the service starts, now that In progress is
/// retired. Nothing can put an issue back there, so once every environment has run this it can go.
/// </summary>
public sealed class RetireInProgressService(
    IServiceScopeFactory scopeFactory,
    ILogger<RetireInProgressService> logger) : BackgroundService
{
    private static readonly Actor Mover = Actor.Machine("cleanse", "Cleanse");

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            using var scope = scopeFactory.CreateScope();
            var dispatcher = scope.ServiceProvider.GetRequiredService<ICleanseDispatcher>();
            var result = await dispatcher.SendAsync(new RetireInProgressCommand(Mover), stoppingToken);
            if (result.IsFailure)
            {
                logger.LogWarning("Issues left In progress were not moved to To do: {Error}", result.Error);
            }
            else if (result.Value > 0)
            {
                logger.LogInformation("Moved {Issues} issues from In progress, which is retired, to To do.", result.Value);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
        {
            logger.LogError(ex, "Issues left In progress could not be moved to To do, and will be at the next start.");
        }
    }
}
