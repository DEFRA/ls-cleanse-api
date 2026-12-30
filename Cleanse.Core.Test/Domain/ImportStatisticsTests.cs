using Cleanse.Core.Domain.Imports;

namespace Cleanse.Core.Test.Domain;

public class ImportStatisticsTests
{
    [Fact]
    public void Batches_add_up_to_the_same_statistics_whatever_order_they_come_in()
    {
        var first = new ImportStatistics
        {
            Statuses =
            [
                new ImportStatusOutcome("New", "todo", 2, 1, 0, 0, 1, 0, 0),
                new ImportStatusOutcome("Completed", "resolved", 3, 1, 1, 0, 0, 2, 0)
            ],
            StatusChanges = [new ImportStatusChange("todo", "resolved", 1)],
            ActionTypesAdded = ["Phone call", "Letter sent"],
            Actions = [new ImportCount("Phone call", 2)],
            Reports = [new ImportCount("suspect_date", 1)],
            Holdings = 2
        };
        var second = new ImportStatistics
        {
            Statuses = [new ImportStatusOutcome("Completed", "resolved", 1, 1, 1, 0, 0, 0, 0)],
            StatusChanges = [new ImportStatusChange("todo", "resolved", 1), new ImportStatusChange("resolved", "todo", 1)],
            Actions = [new ImportCount("Phone call", 1), new ImportCount("Letter sent", 3)],
            Reports = [new ImportCount("suspect_date", 2)],
            Holdings = 1,
            SpolIssuesAtEnd = 5
        };

        var sum = ImportStatistics.Empty.Add(first).Add(second);

        Assert.Equal(ImportStatistics.Empty.Add(second).Add(first), sum);
        Assert.Equal(
            [
                new ImportStatusOutcome("Completed", "resolved", 4, 2, 2, 0, 0, 2, 0),
                new ImportStatusOutcome("New", "todo", 2, 1, 0, 0, 1, 0, 0)
            ],
            sum.Statuses);
        Assert.Equal([new ImportStatusChange("resolved", "todo", 1), new ImportStatusChange("todo", "resolved", 2)], sum.StatusChanges);
        Assert.Equal(["Letter sent", "Phone call"], sum.ActionTypesAdded);
        Assert.Equal([new ImportCount("Letter sent", 3), new ImportCount("Phone call", 3)], sum.Actions);
        Assert.Equal([new ImportCount("suspect_date", 3)], sum.Reports);
        Assert.Equal((3, (int?)5), (sum.Holdings, sum.SpolIssuesAtEnd));
        Assert.NotEqual(sum, sum with { Reports = [] });
    }
}
