using Cleanse.Rules.Groups.CtsSam;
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

        var settings = new[] { CtsSamRuleSettings.Default, new CtsSamRuleSettings(Rule04IncludeCtsLocationEmail: false) };
        var rule06 = new int[settings.Length];
        var someInSam = new int[settings.Length];
        var rule12 = new int[settings.Length];
        var both = new int[settings.Length];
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
                var unmatched = Rule06InconsistentEmailAddresses.UnmatchedCtsEmails(record, settings[i]);
                var missing = Rule12EmailAddressMissingInSam.IsMissingInSam(record, settings[i]);

                if (unmatched.Count > 0)
                {
                    rule06[i]++;
                    if (unmatched.Count < EmailAddresses.Cts(record, settings[i]).Count)
                    {
                        someInSam[i]++;
                    }
                }

                rule12[i] += missing ? 1 : 0;
                both[i] += unmatched.Count > 0 && missing ? 1 : 0;
            }
        }

        Assert.Equal(40_568, pairs);
        Assert.Equal([2_743, 2_499], rule06);
        Assert.Equal([248, 227], someInSam);
        Assert.Equal([213, 191], rule12);
        Assert.Equal([0, 0], both);
    }
}
