using Cleanse.Rules.Groups.CtsSam.Rules;
using Cleanse.Rules.Krds;
using Cleanse.Rules.Krds.Snapshots;

namespace Cleanse.Rules.Test;

/// <summary>
/// Reconciles rules 6 and 12 against the snapshot their definitions were agreed on. Skipped where
/// the snapshot is not present, which includes every CI run. The expected figures are the design
/// baseline, agreed with the preview in cleanse-analysis: a change here is a change to what was
/// agreed, not a refactoring.
/// </summary>
public class Rule06And12BaselineTests
{
    private const string SnapshotPath = @"C:\livestock\data\sqlite_databases\krds-db_20261211070003.sqlite";

    private static bool SnapshotAvailable => File.Exists(SnapshotPath);

    [Fact]
    public async Task Reproduces_the_baseline_of_11_december_2026()
    {
        Assert.SkipUnless(SnapshotAvailable, $"No KRDS snapshot at {SnapshotPath}.");

        var pairs = 0;
        var rule06 = 0;
        var someMatch = 0;
        var rule12 = 0;
        var both = 0;

        await using var source = new KrdsSqliteDataSource(new KrdsSnapshot(SnapshotPath, ownsFile: false, "baseline"));

        await foreach (var record in source.StreamRecordsAsync(TestContext.Current.CancellationToken))
        {
            if (record.SamHoldingId is null)
            {
                continue;
            }

            pairs++;
            var unmatched = Rule06InconsistentEmailAddresses.UnmatchedCtsEmails(record);
            var missing = Rule12EmailAddressMissingInSam.IsMissingInSam(record);

            if (unmatched.Count > 0)
            {
                rule06++;
                if (unmatched.Count < EmailAddresses.Cts(record).Count)
                {
                    someMatch++;
                }
            }

            rule12 += missing ? 1 : 0;
            both += unmatched.Count > 0 && missing ? 1 : 0;
        }

        Assert.Equal(40_568, pairs);
        Assert.Equal(2_901, rule06);
        Assert.Equal(629, someMatch);
        Assert.Equal(191, rule12);
        Assert.Equal(0, both);
    }
}
