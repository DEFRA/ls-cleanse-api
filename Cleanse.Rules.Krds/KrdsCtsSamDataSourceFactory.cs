using Cleanse.Rules.Abstractions;
using Cleanse.Rules.Krds.Snapshots;
using Microsoft.Extensions.Logging;

namespace Cleanse.Rules.Krds;

/// <summary>Acquires a snapshot and opens a reader over it, for the duration of one run.</summary>
internal sealed class KrdsCtsSamDataSourceFactory(
    IKrdsSnapshotSource snapshots,
    ILogger<KrdsCtsSamDataSourceFactory> logger) : ICtsSamDataSourceFactory
{
    public string Description => snapshots.Description;

    public async Task<ICtsSamDataSource> OpenAsync(CancellationToken cancellationToken = default)
    {
        var snapshot = await snapshots.AcquireAsync(cancellationToken);

        try
        {
            return new KrdsSqliteDataSource(snapshot, logger);
        }
        catch
        {
            await snapshot.DisposeAsync();
            throw;
        }
    }
}
