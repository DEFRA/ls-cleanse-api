using Cleanse.Rules.Groups.CtsSam;
using Cleanse.Rules.Groups.CtsSam.Rules;
using Cleanse.Rules.Krds;
using Cleanse.Rules.Krds.Snapshots;

namespace Cleanse.Rules.Test;

/// <summary>
/// Reconciles rule 4 against the snapshot its definition was baselined on. Skipped where the
/// snapshot is not present, which includes every CI run. The expected figures are the design
/// baseline, agreed with the preview in cleanse-analysis: a change here is a change to what was
/// agreed, not a refactoring.
/// </summary>
public class Rule04BaselineTests
{
    private const string SnapshotPath = @"C:\livestock\data\sqlite_databases\krds-db_20261211070003.sqlite";

    private static bool SnapshotAvailable => File.Exists(SnapshotPath);

    [Fact]
    public async Task Reproduces_the_baseline_of_11_december_2026()
    {
        Assert.SkipUnless(SnapshotAvailable, $"No KRDS snapshot at {SnapshotPath}.");

        var settings = new[]
        {
            CtsSamRuleSettings.Default,
            new CtsSamRuleSettings(Rule04IncludeSamKeepers: true),
            new CtsSamRuleSettings(Rule04IncludeCtsLocationEmail: false),
            new CtsSamRuleSettings(Rule04IncludeSamKeepers: true, Rule04IncludeCtsLocationEmail: false)
        };
        var flagged = new int[settings.Length];
        var pairs = 0;

        await using var source = new KrdsSqliteDataSource(new KrdsSnapshot(SnapshotPath, ownsFile: false, "baseline"));

        await foreach (var record in source.StreamRecordsAsync(TestContext.Current.CancellationToken))
        {
            if (record.SamHoldingId is null)
            {
                continue;
            }

            pairs++;
            for (var i = 0; i < settings.Length; i++)
            {
                if (!Rule04NoEmailAddress.HasEmail(record, settings[i]))
                {
                    flagged[i]++;
                }
            }
        }

        Assert.Equal(40_568, pairs);
        Assert.Equal([1_279, 1_250, 1_299, 1_269], flagged);
    }
}
