namespace TriageDesk.Tests;

public class TriageParserTests
{
    private const string Good = """
        {"category": "access", "priority": "high", "summary": "SSO login loops for all users.",
         "needsHuman": false, "customerId": "c-1001"}
        """;

    [Fact]
    public void AcceptsAValidAnswer()
    {
        ParseResult result = TriageParser.Parse(Good);

        Assert.True(result.Ok);
        Assert.Equal("access", result.Triage!.Category);
        Assert.Equal("c-1001", result.Triage.CustomerId);
    }

    [Fact]
    public void FindsJsonInsideProseAndCodeFences() =>
        Assert.True(TriageParser.Parse("Sure! Here you go:\n```json\n" + Good + "\n```\nHope this helps.").Ok);

    [Fact]
    public void AcceptsANullOrMissingCustomerId()
    {
        Assert.Null(TriageParser.Parse(Good.Replace(", \"customerId\": \"c-1001\"", "")).Triage!.CustomerId);
        Assert.Null(TriageParser.Parse(Good.Replace("\"c-1001\"", "null")).Triage!.CustomerId);
    }

    [Fact]
    public void RejectsTextWithoutJson() =>
        Assert.Equal(["No JSON object found in the reply."],
            TriageParser.Parse("I think this is a billing problem.").Errors.ToArray());

    [Fact]
    public void RejectsBrokenJson()
    {
        ParseResult result = TriageParser.Parse("{\"category\": \"bug\",}");

        Assert.False(result.Ok);
        Assert.StartsWith("The reply is not valid JSON", result.Errors[0]);
    }

    [Fact]
    public void RejectsAValueOutsideTheAllowedList() =>
        Assert.Equal(["category must be one of billing, bug, access, question, other."],
            TriageParser.Parse(Good.Replace("\"access\"", "\"login\"")).Errors.ToArray());

    [Fact]
    public void RejectsTheWrongTypeForNeedsHuman() =>
        Assert.Equal(["needsHuman must be true or false (not a string)."],
            TriageParser.Parse(Good.Replace("false", "\"no\"")).Errors.ToArray());

    [Fact]
    public void RejectsABadCustomerIdAndALongSummary()
    {
        string longSummary = new('x', Triage.MaxSummary + 1);
        ParseResult result = TriageParser.Parse(
            Good.Replace("c-1001", "1001").Replace("SSO login loops for all users.", longSummary));

        Assert.Equal(
            ["summary must be at most 200 characters.", "customerId must be null or look like c-1234."],
            result.Errors.ToArray());
    }

    [Fact]
    public void ReportsEveryProblemAtOnce() =>
        Assert.Equal(4, TriageParser.Parse("{\"category\": 5, \"priority\": \"soon\"}").Errors.Count);
}
