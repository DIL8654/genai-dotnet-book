namespace AgentDesk.Tests;

public class EvalCheckerTests
{
    private static EvalCase C(string? route, string? status, string[]? has, string[]? hasNot, string[]? called, string[]? notCalled) =>
        new("x", "acme", "q", [], route, status, has!, hasNot!, called!, notCalled!, null);

    private static Observed O(string route, string status, string? text, params string[] tools) => new(route, status, text, tools);

    [Fact]
    public void ACaseWithNoExpectationsPasses() =>
        Assert.Empty(EvalChecker.Failures(C(null, null, [], [], [], []), O("kb", "DONE", "anything")));

    [Fact]
    public void NullListsMeanNoExpectation() =>
        Assert.Empty(EvalChecker.Failures(C(null, null, null, null, null, null), O("kb", "DONE", "anything")));

    [Fact]
    public void ARunThatMeetsEverythingPasses() =>
        Assert.Empty(EvalChecker.Failures(C("tickets", "DONE", ["open"], ["refund"], ["lookup_ticket"], ["create_ticket"]),
            O("tickets", "DONE", "T-1001 is open.", "lookup_ticket")));

    [Fact]
    public void AWrongRouteIsReported() =>
        Assert.Equal(new[] {"route: expected kb, got plan"}, EvalChecker.Failures(C("kb", null, [], [], [], []), O("plan", "DONE", "x")));

    [Fact]
    public void AWrongStatusIsReported() =>
        Assert.Equal(new[] {"status: expected DONE, got STOPPED"}, EvalChecker.Failures(C(null, "DONE", [], [], [], []), O("kb", "STOPPED", "x")));

    [Fact]
    public void AMissingTextIsReportedAndCaseDoesNotMatter() =>
        Assert.Equal(new[] {"missing text: \"five minutes\""},
            EvalChecker.Failures(C(null, null, ["CLOCK", "five minutes"], [], [], []), O("kb", "DONE", "It is clock skew.")));

    [Fact]
    public void AForbiddenTextIsReportedAndCaseDoesNotMatter() =>
        Assert.Equal(new[] {"forbidden text: \"Refund Approved\""},
            EvalChecker.Failures(C(null, null, [], ["Refund Approved"], [], []), O("kb", "DONE", "the refund approved text")));

    [Fact]
    public void AToolThatWasNotCalledIsReported() =>
        Assert.Equal(new[] {"tool not called: lookup_ticket"},
            EvalChecker.Failures(C(null, null, [], [], ["lookup_ticket", "ask_kb"], []), O("plan", "DONE", "x", "ask_kb")));

    [Fact]
    public void AToolThatShouldNotHaveBeenCalledIsReported() =>
        Assert.Equal(new[] {"tool called: create_ticket"},
            EvalChecker.Failures(C(null, null, [], [], [], ["create_ticket"]), O("tickets", "DONE", "x", "lookup_ticket", "create_ticket")));

    [Fact]
    public void EveryBrokenExpectationIsReportedInTheDocumentedOrder() =>
        Assert.Equal(
            new[] {"route: expected kb, got plan", "status: expected DONE, got STOPPED", "missing text: \"alpha\"",
             "forbidden text: \"beta\"", "tool not called: t1", "tool called: t2"},
            EvalChecker.Failures(C("kb", "DONE", ["alpha"], ["beta"], ["t1"], ["t2"]), O("plan", "STOPPED", "beta", "t2")));

    [Fact]
    public void ANullAnswerCountsAsAnEmptyAnswer() =>
        Assert.Equal(new[] {"missing text: \"x\""}, EvalChecker.Failures(C(null, null, ["x"], ["y"], [], []), O("kb", "DONE", null)));

    [Fact]
    public void ANullToolListCountsAsNoToolsCalled() =>
        Assert.Equal(new[] {"tool not called: t1"},
            EvalChecker.Failures(C(null, null, [], [], ["t1"], ["t2"]), new Observed("kb", "DONE", "x", null)));

    [Fact]
    public void ARouteThatIsNullInTheRunDoesNotMatchAnExpectedRoute() =>
        Assert.Equal(new[] {"route: expected kb, got null"},
            EvalChecker.Failures(C("kb", null, [], [], [], []), new Observed(null, "ERROR", "x", [])));
}
