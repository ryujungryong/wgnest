using Wgnest.Network.Routing;
using Xunit;

namespace Wgnest.Network.Tests;

public sealed class RouteReclaimPlannerTests
{
    [Fact]
    public void MatchingLiveValuesBecomeDeleteList()
    {
        var recorded = new[]
        {
            TestData.Entry("0.0.0.0", 1),
            TestData.Entry("128.0.0.0", 1),
            TestData.Entry("203.0.113.10", 32, "192.168.1.1", TestData.PhysicalInterfaceLuid)
        };

        var plan = RouteReclaimPlanner.Plan(recorded, recorded);

        Assert.Equal(3, plan.Delete.Count);
        Assert.Empty(plan.Survivors);
        Assert.Empty(plan.AlreadyGone);
    }

    [Fact]
    public void AbsentLiveValueIsAlreadyGone()
    {
        var recorded = TestData.Entry();

        var plan = RouteReclaimPlanner.Plan([recorded], []);

        Assert.Empty(plan.Delete);
        Assert.Empty(plan.Survivors);
        Assert.Single(plan.AlreadyGone);
    }

    [Fact]
    public void ChangedTupleIsSurvivorAndNotDeleted()
    {
        var recorded = TestData.Entry(metric: 10);
        var live = TestData.Entry(metric: 20);

        var plan = RouteReclaimPlanner.Plan([recorded], [live]);

        Assert.Empty(plan.Delete);
        Assert.Single(plan.Survivors);
        Assert.Same(recorded, plan.Survivors[0]);
        Assert.Empty(plan.AlreadyGone);
    }

    [Fact]
    public void SamePrefixOnAnotherInterfaceIsNotOurs()
    {
        var recorded = TestData.Entry(interfaceLuid: TestData.TunnelInterfaceLuid);
        var live = TestData.Entry(interfaceLuid: TestData.PhysicalInterfaceLuid);

        var plan = RouteReclaimPlanner.Plan([recorded], [live]);

        Assert.Empty(plan.Delete);
        Assert.Empty(plan.Survivors);
        Assert.Single(plan.AlreadyGone);
    }

    [Fact]
    public void MixedTableProducesAllThreeLists()
    {
        var deleted = TestData.Entry("0.0.0.0", 1);
        var changed = TestData.Entry("128.0.0.0", 1, metric: 10);
        var gone = TestData.Entry("203.0.113.10", 32, "192.168.1.1", TestData.PhysicalInterfaceLuid);

        var live = new[]
        {
            TestData.Entry("0.0.0.0", 1),
            TestData.Entry("128.0.0.0", 1, metric: 20)
        };

        var plan = RouteReclaimPlanner.Plan([deleted, changed, gone], live);

        Assert.Single(plan.Delete);
        Assert.Equal(deleted, plan.Delete[0]);
        Assert.Single(plan.Survivors);
        Assert.Equal(changed, plan.Survivors[0]);
        Assert.Single(plan.AlreadyGone);
        Assert.Equal(gone, plan.AlreadyGone[0]);
    }
}
