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
/// refactoring. They were rebaselined from 4,503 to 2,081 when a number's look started deciding its
/// type, as agreed with the SPOL alignment review: since then no CPH in this snapshot is flagged only
/// because SAM files a missing number under the other type.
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
        Assert.Equal(2_081, flagged);
        Assert.Equal(324, alsoRule09);
        Assert.Equal(0, heldAsOtherType);
        Assert.Equal(0, heldAsMobile);
        Assert.Equal(0, heldAsLandline);
        Assert.Equal(
            new Dictionary<string, int>(StringComparer.Ordinal)
            {
                [$"{TelephoneKind.Landline}"] = 1_328,
                [$"{TelephoneKind.Mobile}"] = 729,
                [$"{TelephoneKind.Landline}, {TelephoneKind.Mobile}"] = 24
            },
            byTypes);

        // CPHs with a missing number credited to each field, as the issue's ctsMissingNumbers shows.
        Assert.Equal(
            new Dictionary<string, int>(StringComparer.Ordinal)
            {
                ["KeeperTelNumber"] = 1_330,
                ["KeeperMobileNumber"] = 574,
                ["LocationMobileNumber"] = 116,
                ["CorrespondenceTelNumber"] = 107,
                ["LocationTelNumber"] = 83,
                ["ContactTelNumber"] = 53,
                ["CorrespondenceMobileNumber"] = 44,
                ["ContactMobileNumber"] = 9
            },
            byField);
    }
}
