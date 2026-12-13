namespace AgentDesk.Tests;

public class EscalationTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" \n\t")]
    public void BlankAndNullAreBlank(string? reply) => Assert.Equal("blank", Escalation.Reason(reply));

    [Theory]
    [InlineData("Thirty days.")]
    [InlineData("Use the {name} field")]
    [InlineData("{\"tool\": \"lookup\", \"args\": {\"id\": \"T-1\"}}")]
    [InlineData("  [1, 2, {\"a\": 1}]  ")]
    [InlineData("{\"final\": \"use } and { in text\"}")]
    [InlineData("{\"final\": \"she said \\\"hi\\\" }\"}")]
    public void GoodRepliesAreKept(string reply) => Assert.Null(Escalation.Reason(reply));

    [Theory]
    [InlineData("{\"tool\": \"lookup\", \"args\": {\"id\": \"T-1\"")]
    [InlineData("[1, 2")]
    [InlineData("{\"final\": \"the answer is")]
    [InlineData("{\"a\": 1}}")]
    public void CutOffOrUnbalancedJsonIsNotKept(string reply) => Assert.Equal("cut-off", Escalation.Reason(reply));
}
