using Tollgate.Core;

namespace Tollgate.Tests.Unit;

public class PlanTests
{
    [Fact]
    public void Plan_ids_are_unique() =>
        Assert.Equal(Plans.All.Count, Plans.All.Select(p => p.Id).Distinct().Count());

    [Theory]
    [InlineData("free")]
    [InlineData("PRO")]
    [InlineData("Demo")]
    public void Find_ignores_case(string id) => Assert.NotNull(Plans.Find(id));

    [Fact]
    public void Unknown_plans_are_not_found_and_Require_throws()
    {
        Assert.Null(Plans.Find("platinum"));
        Assert.Throws<ArgumentException>(() => Plans.Require("platinum"));
    }

    [Fact]
    public void Every_plan_is_internally_consistent()
    {
        foreach (var p in Plans.All)
        {
            Assert.True(p.HardCapCalls >= p.IncludedCalls, $"{p.Id}: the cap must not be below the included calls");
            Assert.True(p.RequestsPerMinute > 0, $"{p.Id}: needs a rate limit");
            Assert.True(p.OverageCentsPerThousand >= 0);
        }
    }

    [Fact]
    public void The_demo_plan_reaches_its_cap_in_a_handful_of_calls() =>
        Assert.True(Plans.Demo.HardCapCalls <= 50);
}
