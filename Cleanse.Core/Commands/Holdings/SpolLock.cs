using Cleanse.Core.Abstractions;
using Cleanse.Core.Domain;

namespace Cleanse.Core.Commands.Holdings;

/// <summary>
/// Locks a holding against SPOL imports once someone has changed it, or one of its issues, in
/// Cleanse. From then on an import changes nothing about the holding or its issues, so it can be
/// run again without undoing anyone's work. Only the commands people use call this.
/// </summary>
internal sealed class SpolLock(IHoldingStore holdings)
{
    private const int Attempts = 5;

    public async Task LockAsync(HoldingKey key, DateTimeOffset now, CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            var holding = await holdings.GetAsync(key, cancellationToken) ?? Holding.New(key, now);
            var loaded = holding.Version;
            if (!holding.LockFromSpol(now) || await holdings.SaveAsync(holding, loaded, cancellationToken))
            {
                return;
            }

            // Saved by someone else in between, so read it again and lock what they saved.
            if (attempt == Attempts)
            {
                throw new InvalidOperationException(
                    $"Holding {key} kept changing, so it could not be locked against SPOL imports.");
            }
        }
    }

    /// <summary>Locks the holding of each issue. An issue whose context names no CPH has none.</summary>
    public async Task LockAsync(IEnumerable<Issue> issues, DateTimeOffset now, CancellationToken cancellationToken)
    {
        foreach (var key in issues.Select(HoldingKey.For).OfType<HoldingKey>().Distinct())
        {
            await LockAsync(key, now, cancellationToken);
        }
    }
}
