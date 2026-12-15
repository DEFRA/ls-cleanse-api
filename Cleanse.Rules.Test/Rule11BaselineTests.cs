using Cleanse.Rules.Domain;
using Cleanse.Rules.Groups.CtsSam.Rules;
using Cleanse.Rules.Krds;
using Cleanse.Rules.Krds.Snapshots;
using Cleanse.Rules.Test.Support;

namespace Cleanse.Rules.Test;

/// <summary>
/// Reconciles rule 11 against the snapshot its definition was agreed on. Skipped where the snapshot
/// is not present, which includes every CI run. The expected figures are the design baseline, agreed
/// with the preview in cleanse-analysis: a change here is a change to what was agreed, not a
/// refactoring.
/// </summary>
public class Rule11BaselineTests
{
    private const string SnapshotPath = @"C:\livestock\data\sqlite_databases\krds-db_20261211070003.sqlite";

    private static bool SnapshotAvailable => File.Exists(SnapshotPath);

    [Fact]
    public async Task Reproduces_the_baseline_of_11_december_2026()
    {
        Assert.SkipUnless(SnapshotAvailable, $"No KRDS snapshot at {SnapshotPath}.");

        var rule = new Rule11TelephoneNumberMissingInSam();
        var pairs = 0;
        var flagged = 0;
        var heldAsOtherType = 0;
        var heldAsMobile = 0;
        var heldAsLandline = 0;
        var alsoRule09 = 0;
        var byTypes = new Dictionary<string, int>(StringComparer.Ordinal);
        var byField = new Dictionary<string, int>(StringComparer.Ordinal);

        await using var source = new KrdsSqliteDataSource(new KrdsSnapshot(SnapshotPath, ownsFile: false, "baseline"));

        await foreach (var record in source.StreamRecordsAsync(TestContext.Current.CancellationToken))
        {
            if (record.SamHoldingId is null)
            {
                continue;
            }

            pairs++;
            var missing = Rule11TelephoneNumberMissingInSam.MissingCtsNumbers(record);
            if (missing.Count == 0)
            {
                continue;
            }

            flagged++;
            var types = string.Join(", ", missing.Select(number => number.Kind).Distinct());
            byTypes[types] = byTypes.GetValueOrDefault(types) + 1;

            foreach (var field in missing.Select(number => number.Field).Distinct())
            {
                byField[field] = byField.GetValueOrDefault(field) + 1;
            }

            var finding = rule.Evaluate(Records.Context(record))!;
            if (finding.Context.TryGetValue("samHoldsAsOtherType", out var notes))
            {
                heldAsOtherType++;
                foreach (var note in notes.Split("; "))
                {
                    heldAsMobile += note.EndsWith("(mobile)", StringComparison.Ordinal) ? 1 : 0;
                    heldAsLandline += note.EndsWith("(landline)", StringComparison.Ordinal) ? 1 : 0;
                }
            }

            var compared = Rule09InconsistentTelephoneNumbers.UnmatchedCtsNumbers(record);
            alsoRule09 += compared.Count > 0 ? 1 : 0;
            Assert.DoesNotContain(compared, number => missing.Any(other => other.Kind == number.Kind));
        }

        Assert.Equal(40_568, pairs);
        Assert.Equal(4_503, flagged);
        Assert.Equal(710, alsoRule09);
        Assert.Equal(2_053, heldAsOtherType);
        Assert.Equal(1_976, heldAsMobile);
        Assert.Equal(88, heldAsLandline);
        Assert.Equal(
            new Dictionary<string, int>(StringComparer.Ordinal)
            {
                [$"{TelephoneKind.Landline}"] = 3_598,
                [$"{TelephoneKind.Mobile}"] = 877,
                [$"{TelephoneKind.Landline}, {TelephoneKind.Mobile}"] = 28
            },
            byTypes);

        // CPHs with a missing number credited to each field, as the issue's ctsMissingNumbers shows.
        Assert.Equal(
            new Dictionary<string, int>(StringComparer.Ordinal)
            {
                ["KeeperTelNumber"] = 3_429,
                ["KeeperMobileNumber"] = 776,
                ["CorrespondenceTelNumber"] = 207,
                ["LocationTelNumber"] = 153,
                ["LocationMobileNumber"] = 133,
                ["ContactTelNumber"] = 56,
                ["CorrespondenceMobileNumber"] = 47,
                ["ContactMobileNumber"] = 11
            },
            byField);
    }
}
