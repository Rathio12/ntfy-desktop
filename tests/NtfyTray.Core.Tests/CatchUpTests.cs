using NtfyTray.Core;

namespace NtfyTray.Core.Tests;

public class CatchUpTests
{
    [Fact]
    public void Only_a_few_missed_messages_pop_up_then_one_summary()
    {
        var catchUp = new CatchUp();
        var results = Enumerable.Range(0, CatchUp.Limit + 3).Select(_ => catchUp.Next(3)).ToList();

        Assert.All(results.Take(CatchUp.Limit), r => Assert.Equal(CatchUpAction.Show, r));
        Assert.Equal(CatchUpAction.Summarize, results[CatchUp.Limit]);
        Assert.All(results.Skip(CatchUp.Limit + 1), r => Assert.Equal(CatchUpAction.Skip, r));
    }

    [Theory]
    [InlineData(4)]
    [InlineData(5)]
    public void Missed_alerts_of_high_priority_always_pop_up(int priority)
    {
        var catchUp = new CatchUp();
        for (var i = 0; i < CatchUp.Limit + 3; i++) catchUp.Next(3);
        Assert.Equal(CatchUpAction.Show, catchUp.Next(priority));
    }

    [Fact]
    public void A_new_connection_starts_counting_again()
    {
        var catchUp = new CatchUp();
        for (var i = 0; i < CatchUp.Limit + 3; i++) catchUp.Next(3);
        catchUp.Reset();
        Assert.Equal(CatchUpAction.Show, catchUp.Next(3));
    }
}
