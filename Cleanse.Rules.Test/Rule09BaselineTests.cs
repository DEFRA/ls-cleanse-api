using Cleanse.Rules.Domain;
using Cleanse.Rules.Groups.CtsSam.Rules;
using Cleanse.Rules.Krds;
using Cleanse.Rules.Krds.Snapshots;

namespace Cleanse.Rules.Test;

/// <summary>
/// Reconciles rule 9 against the snapshot its definition was agreed on. Skipped where the snapshot
/// is not present, which includes every CI run. The expected figures are the design baseline, agreed
/// with the preview in cleanse-analysis: a change here is a change to what was agreed, not a
/// refactoring. They were rebaselined from 8,209 to 8,207 when the number reader stopped restoring a
/// leading 0 to a fragment of a longer value, as agreed with rule 11, and from 8,207 to 7,627 when a
/// number's look started deciding its type, as agreed with the SPOL alignment review.
/// </summary>
public class Rule09BaselineTests
{
    private const string SnapshotPath = @"C:\livestock\data\sqlite_databases\krds-db_20261211070003.sqlite";

    private static bool SnapshotAvailable => File.Exists(SnapshotPath);

    [Fact]
    public async Task Reproduces_the_baseline_of_11_december_2026()
    {
        Assert.SkipUnless(SnapshotAvailable, $"No KRDS snapshot at {SnapshotPath}.");

        var pairs = 0;
        var flagged = 0;
        var landlineOnly = 0;
        var mobileOnly = 0;
        var byField = new Dictionary<string, int>(StringComparer.Ordinal);

        await using var source = new KrdsSqliteDataSource(new KrdsSnapshot(SnapshotPath, ownsFile: false, "baseline"));

        await foreach (var record in source.StreamRecordsAsync(TestContext.Current.CancellationToken))
        {
            if (record.SamHoldingId is null)
            {
                continue;
            }

            pairs++;
            var unmatched = Rule09InconsistentTelephoneNumbers.UnmatchedCtsNumbers(record);
            if (unmatched.Count == 0)
            {
                continue;
            }

            flagged++;
            var kinds = unmatched.Select(number => number.Kind).Distinct().ToList();
            landlineOnly += kinds is [TelephoneKind.Landline] ? 1 : 0;
            mobileOnly += kinds is [TelephoneKind.Mobile] ? 1 : 0;

            foreach (var field in unmatched.Select(number => number.Field).Distinct())
            {
                byField[field] = byField.GetValueOrDefault(field) + 1;
            }
        }

        Assert.Equal(40_568, pairs);
        Assert.Equal(7_627, flagged);
        Assert.Equal(3_838, landlineOnly);
        Assert.Equal(3_295, mobileOnly);

        // CPHs with an unmatched number credited to each field, as the issue's ctsUnmatchedNumbers shows.
        Assert.Equal(
            new Dictionary<string, int>(StringComparer.Ordinal)
            {
                ["KeeperTelNumber"] = 3_573,
                ["KeeperMobileNumber"] = 2_674,
                ["CorrespondenceMobileNumber"] = 581,
                ["CorrespondenceTelNumber"] = 531,
                ["ContactTelNumber"] = 463,
                ["LocationMobileNumber"] = 425,
                ["LocationTelNumber"] = 368,
                ["ContactMobileNumber"] = 69
            },
            byField);
    }
}
