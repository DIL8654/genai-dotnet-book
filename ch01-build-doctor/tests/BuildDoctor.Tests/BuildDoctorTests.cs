using Microsoft.Extensions.AI;
using Xunit;

namespace BuildDoctor.Tests;

public class LogTrimmerTests
{
    [Fact]
    public void Keeps_short_logs_unchanged()
    {
        Assert.Equal("a\nb", LogTrimmer.KeepLast("a\r\nb\r\n", 5));
    }

    [Fact]
    public void Keeps_the_last_lines_and_says_what_was_removed()
    {
        string log = string.Join('\n', Enumerable.Range(1, 10).Select(i => $"line {i}"));

        string trimmed = LogTrimmer.KeepLast(log, 3);

        Assert.Equal("[... 7 earlier lines removed ...]\nline 8\nline 9\nline 10", trimmed);
    }
}

public class SecretMaskerTests
{
    [Theory]
    [InlineData("password=hunter2", "password=***")]
    [InlineData("API_KEY: sk-12345", "API_KEY: ***")]
    [InlineData("Authorization: Bearer eyJhbGciOi.abc", "Authorization: Bearer ***")]
    [InlineData("pushed with ghp_abcdefghijklmnopqrstuvwx1234", "pushed with ***")]
    [InlineData("key AKIAABCDEFGHIJKLMNOP used", "key *** used")]
    public void Hides_common_secrets(string input, string expected)
    {
        Assert.Equal(expected, SecretMasker.Hide(input));
    }

    [Fact]
    public void Leaves_normal_text_alone()
    {
        const string line = "error CS0103: The name 'tokenCount' does not exist";
        Assert.Equal(line, SecretMasker.Hide(line));
    }
}

public class DiagnoserTests
{
    [Fact]
    public async Task Streams_the_models_answer_piece_by_piece()
    {
        var fake = new FakeChatClient("Cause: ", "missing package.");
        var doctor = new Diagnoser(fake);

        List<string> pieces = [];
        await foreach (string piece in doctor.ExplainAsync("error: build failed"))
        {
            pieces.Add(piece);
        }

        Assert.Equal(["Cause: ", "missing package."], pieces);
    }

    [Fact]
    public async Task Sends_instructions_and_a_masked_trimmed_log()
    {
        var fake = new FakeChatClient("ok");
        var doctor = new Diagnoser(fake, maxLines: 2);

        await foreach (string _ in doctor.ExplainAsync("first\ntoken=abc123\nerror: failed")) { }

        Assert.Equal(2, fake.Sent.Count);
        Assert.Equal(ChatRole.System, fake.Sent[0].Role);
        string userMessage = fake.Sent[1].Text;
        Assert.Contains("token=***", userMessage);
        Assert.DoesNotContain("abc123", userMessage);
        Assert.DoesNotContain("first", userMessage);
        Assert.Equal(0.2f, fake.LastOptions?.Temperature);
    }
}
