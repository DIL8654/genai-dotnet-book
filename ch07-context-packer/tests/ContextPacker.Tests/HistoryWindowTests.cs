using PromptPacker;

namespace PromptPacker.Tests;

public class HistoryWindowTests
{
    [Fact]
    public void KeepsEverythingWhenItFits()
    {
        Turn[] turns = [Fixtures.UserOf(10), Fixtures.AssistantOf(10), Fixtures.UserOf(10)];
        Assert.Equal(turns, HistoryWindow.Trim(turns, 30));
    }

    [Fact]
    public void KeepsTheNewestTurnsInTheirOriginalOrder()
    {
        Turn a = Fixtures.UserOf(10), b = Fixtures.AssistantOf(10), c = Fixtures.UserOf(10), d = Fixtures.AssistantOf(10);
        // 25 tokens: only d and c fit (20). The kept run is c, d.
        Assert.Equal(new[] { c, d }, HistoryWindow.Trim([a, b, c, d], 25));
    }

    [Fact]
    public void NeverStartsWithAnAssistantTurn()
    {
        Turn a = Fixtures.UserOf(10), b = Fixtures.AssistantOf(10), c = Fixtures.UserOf(10), d = Fixtures.AssistantOf(10);
        // 35 tokens: b, c, d would fit, but b is an answer without its question, so it goes.
        Assert.Equal(new[] { c, d }, HistoryWindow.Trim([a, b, c, d], 35));
    }

    [Fact]
    public void StopsAtTheFirstTurnThatDoesNotFitAndNeverSkipsOverIt()
    {
        Turn small = Fixtures.UserOf(5), huge = Fixtures.AssistantOf(100), recent = Fixtures.UserOf(10);
        // The small old turn would fit, but a gap in the middle of a conversation is worse than a shorter history.
        Assert.Equal(new[] { recent }, HistoryWindow.Trim([small, huge, recent], 50));
    }

    [Fact]
    public void ReturnsNothingWhenEvenTheNewestTurnIsTooBig() =>
        Assert.Empty(HistoryWindow.Trim([Fixtures.UserOf(50)], 20));

    [Fact]
    public void HandlesAnEmptyHistory() => Assert.Empty(HistoryWindow.Trim([], 100));
}
