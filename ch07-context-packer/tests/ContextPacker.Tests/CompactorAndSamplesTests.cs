using PromptPacker;

namespace PromptPacker.Tests;

public class CompactorAndSamplesTests
{
    private static Conversation LongConversation(string summary = "") =>
        // Eight turns of 20 tokens: 160 tokens in all.
        new(summary, [
            Fixtures.UserOf(20), Fixtures.AssistantOf(20), Fixtures.UserOf(20), Fixtures.AssistantOf(20),
            Fixtures.UserOf(20), Fixtures.AssistantOf(20), Fixtures.UserOf(20), Fixtures.AssistantOf(20)]);

    [Fact]
    public async Task LeavesAShortConversationAlone()
    {
        var s = new Fixtures.FakeSummarizer();
        Compactor.Result r = await Compactor.CompactAsync(LongConversation(), 200, s);

        Assert.False(r.Summarised);
        Assert.Equal(8, r.Conversation.Recent.Count);
        Assert.Null(s.Seen);
    }

    [Fact]
    public async Task FoldsOlderTurnsIntoTheSummaryAndKeepsTheNewest()
    {
        var s = new Fixtures.FakeSummarizer();
        Conversation c = LongConversation();
        Compactor.Result r = await Compactor.CompactAsync(c, 100, s); // half the budget, 50 tokens, keeps 2 turns

        Assert.True(r.Summarised);
        Assert.Equal("SUMMARY", r.Conversation.Summary);
        Assert.Equal(c.Recent.Skip(6), r.Conversation.Recent);
        Assert.Equal(c.Recent.Take(6), s.Seen);
    }

    [Fact]
    public async Task PassesThePreviousSummaryOnSoNothingIsForgottenTwice()
    {
        var s = new Fixtures.FakeSummarizer();
        await Compactor.CompactAsync(LongConversation("Customer uses Okta."), 100, s);

        Assert.Equal("Customer uses Okta.", s.Previous);
    }

    [Fact]
    public async Task IfTheSummaryFailsItDropsTheOldTurnsAndKeepsGoing()
    {
        var s = new Fixtures.FakeSummarizer { Fail = true };
        Compactor.Result r = await Compactor.CompactAsync(LongConversation("Customer uses Okta."), 100, s);

        Assert.True(r.Failed);
        Assert.False(r.Summarised);
        Assert.Equal("Customer uses Okta.", r.Conversation.Summary);
        Assert.Equal(2, r.Conversation.Recent.Count);
    }

    [Fact]
    public void AddStoresOnlyTheQuestionAndTheAnswer()
    {
        Conversation c = Conversation.Empty.Add("How?", "Like this.");
        Assert.Equal(new[] { Fixtures.User("How?"), Fixtures.Assistant("Like this.") }, c.Recent);
        Assert.Equal(Tokens.Of(c.Recent), c.Tokens);
    }

    [Fact]
    public async Task TheModelSummarizerSendsThePreviousSummaryAndTheOldTurns()
    {
        var chat = new Fixtures.FakeChat("  Short summary.  ");
        string output = await new ModelSummarizer(chat).SummarizeAsync("Earlier: Okta.", [Fixtures.User("It fails."), Fixtures.Assistant("Which code?")]);

        Assert.Equal("Short summary.", output);
        IReadOnlyList<Turn> sent = chat.Calls[0];
        Assert.Equal(Role.System, sent[0].Role);
        Assert.Contains("Earlier summary:", sent[^1].Text);
        Assert.Contains("Earlier: Okta.", sent[^1].Text);
        Assert.Contains("Customer: It fails.", sent[^1].Text);
        Assert.Contains("Assistant: Which code?", sent[^1].Text);
    }

    [Fact]
    public void ParsesASavedConversation() =>
        Assert.Equal(new[] { Fixtures.User("Hi"), Fixtures.Assistant("Hello") }, Samples.ParseHistory(["user: Hi", "assistant: Hello", "", "# a comment"]));

    [Fact]
    public void TheRealSamplesPackAsTheChapterSays()
    {
        string dir = Fixtures.SamplesDir();
        List<Doc> kb = Samples.KnowledgeBase(dir);
        Assert.Equal(6, kb.Count);
        Assert.Equal(8, Samples.History(dir).Count);

        const string q = "My SSO test shows an error. What do the error codes mean?";
        Packed p = new ContextPacker(1200).Pack(Samples.System(dir), "", Samples.History(dir), Relevance.Rank(q, kb), q);

        Assert.Equal(new[] { "sso-troubleshooting", "community-sso-tip", "sso-setup" }, p.Docs.Select(i => i.Name));
        Assert.All(p.Docs, i => Assert.True(i.Kept));
        Assert.Contains(p.Notes, n => n.Contains("community-sso-tip"));
    }
}
