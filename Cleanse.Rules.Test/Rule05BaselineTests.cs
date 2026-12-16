using Cleanse.Rules.Groups.CtsSam.Rules;
using Cleanse.Rules.Krds;
using Cleanse.Rules.Krds.Snapshots;

namespace Cleanse.Rules.Test;

/// <summary>
/// Reconciles rule 5 against the snapshot its definition was agreed on. Skipped where the snapshot
/// is not present, which includes every CI run. The expected figures are the design baseline, agreed
/// with the preview in cleanse-analysis: a change here is a change to what was agreed, not a
/// refactoring.
/// </summary>
public class Rule05BaselineTests
{
    private const string SnapshotPath = @"C:\livestock\data\sqlite_databases\krds-db_20261211070003.sqlite";

    private static bool SnapshotAvailable => File.Exists(SnapshotPath);

    [Fact]
    public async Task Reproduces_the_baseline_of_11_december_2026()
    {
        Assert.SkipUnless(SnapshotAvailable, $"No KRDS snapshot at {SnapshotPath}.");

        var flagged = new List<string>();
        var pairs = 0;

        await using var source = new KrdsSqliteDataSource(new KrdsSnapshot(SnapshotPath, ownsFile: false, "baseline"));

        await foreach (var record in source.StreamRecordsAsync(TestContext.Current.CancellationToken))
        {
            if (record.SamHoldingId is null)
            {
                continue;
            }

            pairs++;
            if (!Rule05NoTelephoneNumber.HasTelephoneNumber(record))
            {
                flagged.Add(record.Cph.Value);
            }
        }

        Assert.Equal(40_568, pairs);
        Assert.Equal(["07/195/0017", "10/253/0392", "10/402/0010", "18/043/0053"], flagged.Order(StringComparer.Ordinal));
    }
}
