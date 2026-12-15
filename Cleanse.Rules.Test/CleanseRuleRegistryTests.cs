using Cleanse.Rules.Abstractions;
using Cleanse.Rules.Domain;
using Cleanse.Rules.Engine;
using Cleanse.Rules.Groups.CtsSam;
using Cleanse.Rules.Groups.CtsSam.Rules;
using Cleanse.Rules.Test.Support;

namespace Cleanse.Rules.Test;

public class CleanseRuleRegistryTests
{
    [Fact]
    public void Orders_rules_by_priority_not_by_number()
    {
        var registry = new CleanseRuleRegistry(CleanseRuleRegistry.CreateDefaultRules());

        Assert.Equal(["2", "1", "3", "10", "4", "5", "6", "12", "9", "11"], registry.All.Select(r => r.Descriptor.RuleNumber));
    }

    [Fact]
    public void Refuses_to_be_built_empty()
    {
        // The container resolves an unregistered IEnumerable to an empty sequence, which would
        // otherwise produce runs that silently find nothing.
        Assert.Throws<ArgumentException>(() => new CleanseRuleRegistry([]));
    }

    [Fact]
    public void Refuses_duplicate_rule_ids_because_issue_keys_would_collide()
    {
        var rules = new ICleanseRule[] { new Rule02CtsCphNotInSam(), new Rule02CtsCphNotInSam() };

        var ex = Assert.Throws<ArgumentException>(() => new CleanseRuleRegistry(rules));
        Assert.Contains("collide", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Excludes_rules_on_hold_from_evaluation()
    {
        var registry = new CleanseRuleRegistry([new Rule02CtsCphNotInSam(), new OnHoldRule()]);

        Assert.Equal(2, registry.All.Count);
        Assert.Single(registry.Active);
    }

    [Fact]
    public void Finds_a_rule_by_its_business_number()
    {
        var registry = new CleanseRuleRegistry(CleanseRuleRegistry.CreateDefaultRules());

        Assert.Equal("No cattle unit in Sam", registry.ByNumber("1")!.Descriptor.Name);
        Assert.Null(registry.ByNumber("99"));
    }

    [Fact]
    public void Subordinate_rules_stay_silent_when_rule_2_fires()
    {
        var registry = new CleanseRuleRegistry(CleanseRuleRegistry.CreateDefaultRules());

        var findings = registry.Evaluate(Records.Context(Records.CtsOnly()));

        Assert.Single(findings);
        Assert.Equal("2", findings[0].Descriptor.RuleNumber);
    }

    [Fact]
    public void Rule_1_is_evaluated_once_rule_2_has_passed()
    {
        var registry = new CleanseRuleRegistry(CleanseRuleRegistry.CreateDefaultRules());

        var findings = registry.Evaluate(Records.Context(Records.InBoth("01/036/8000", "SHP")));

        Assert.Single(findings);
        Assert.Equal("1", findings[0].Descriptor.RuleNumber);
    }

    [Fact]
    public void A_clean_record_produces_nothing()
    {
        var registry = new CleanseRuleRegistry(CleanseRuleRegistry.CreateDefaultRules());

        Assert.Empty(registry.Evaluate(Records.Context(Records.InBoth())));
    }

    [Fact]
    public void Rules_1_and_3_are_independent_of_each_other()
    {
        var registry = new CleanseRuleRegistry(CleanseRuleRegistry.CreateDefaultRules());
        var record = Records.InBoth("01/036/8000", "SHP") with { CtsLocationName = "MANOR FARM" };

        var findings = registry.Evaluate(Records.Context(record));

        Assert.Equal(["1", "3"], findings.Select(f => f.Descriptor.RuleNumber));
    }

    [Fact]
    public void Rule_10_is_independent_of_rules_1_and_3()
    {
        var registry = new CleanseRuleRegistry(CleanseRuleRegistry.CreateDefaultRules());
        var record = Records.InBoth("01/036/8000", "SHP") with
        {
            CtsLocationName = "MANOR FARM",
            SamPartyAddresses = [Records.Holder("C100", "LS1 1AA")]
        };

        var findings = registry.Evaluate(Records.Context(record));

        Assert.Equal(["1", "3", "10"], findings.Select(f => f.Descriptor.RuleNumber));
        Assert.Equal(["10"], registry.Evaluate(Records.Context(record with { SamSpeciesCodes = new HashSet<string> { "CTT" }, CtsLocationName = null }))
            .Select(f => f.Descriptor.RuleNumber));
    }

    [Fact]
    public void Rule_4_is_independent_of_the_other_comparison_rules()
    {
        var registry = new CleanseRuleRegistry(CleanseRuleRegistry.CreateDefaultRules());
        var record = Records.InBoth("01/036/8000", "SHP") with
        {
            CtsLocationName = "MANOR FARM",
            SamPartyAddresses = [Records.Holder("C100", "LS1 1AA")],
            CtsKeeperEmailAddress = null,
            SamPartyEmails = []
        };

        Assert.Equal(["1", "3", "10", "4"], registry.Evaluate(Records.Context(record)).Select(f => f.Descriptor.RuleNumber));
        Assert.Equal(["4"], registry.Evaluate(Records.Context(Records.InBoth() with { CtsKeeperEmailAddress = null, SamPartyEmails = [] }))
            .Select(f => f.Descriptor.RuleNumber));
    }

    [Theory]
    [InlineData(null, null, "4")]
    [InlineData("office@woodfarm.example", null, "12")]
    [InlineData("office@woodfarm.example", "farm@woodfarm.example", "6")]
    [InlineData("office@woodfarm.example", "OFFICE@woodfarm.example", null)]
    [InlineData(null, "farm@woodfarm.example", null)]
    public void Rules_4_12_and_6_never_flag_the_same_cph(string? ctsEmail, string? samHolderEmail, string? expected)
    {
        var registry = new CleanseRuleRegistry(CleanseRuleRegistry.CreateDefaultRules());
        var record = Records.InBoth() with
        {
            CtsKeeperEmailAddress = ctsEmail,
            SamPartyEmails = samHolderEmail is null ? [] : [new SamPartyEmail("C100", SamPartyAddress.HolderRole, samHolderEmail)]
        };

        string[] want = expected is null ? [] : [expected];
        Assert.Equal(want, registry.Evaluate(Records.Context(record)).Select(f => f.Descriptor.RuleNumber));
    }

    private sealed class OnHoldRule : ICleanseRule
    {
        public RuleDescriptor Descriptor { get; } =
            new("99", "99", "Parked", "99", "Parked-rule", "Not yet agreed with the business.");

        public int Priority => 99;

        public RuleStatus Status => RuleStatus.OnHold;

        public bool AppliesTo(CtsSamRuleContext context) => true;

        public RuleFinding? Evaluate(CtsSamRuleContext context) => context.Issue(Descriptor);
    }
}
