using System.Net;
using Microsoft.Extensions.AI;
using Polly.Timeout;
using Xunit;

namespace ModelGateway.Tests;

public class TransientErrorsTests
{
    [Theory]
    [InlineData(408)] [InlineData(429)] [InlineData(500)] [InlineData(502)] [InlineData(503)] [InlineData(504)]
    public void ServerBusyStatusesAreTransient(int status) => Assert.True(TransientErrors.IsTransientStatus(status));

    [Theory]
    [InlineData(400)] [InlineData(401)] [InlineData(403)] [InlineData(404)] [InlineData(422)]
    public void ClientMistakesAreNotTransient(int status) => Assert.False(TransientErrors.IsTransientStatus(status));

    [Fact]
    public void OurOwnTimeoutIsTransient() => Assert.True(TransientErrors.IsTransient(new TimeoutRejectedException()));

    [Fact]
    public void ABusyServerIsTransient() => Assert.True(TransientErrors.IsTransient(
        new HttpRequestException("busy", null, HttpStatusCode.ServiceUnavailable)));

    [Fact]
    public void ABadRequestIsNotTransient() => Assert.False(TransientErrors.IsTransient(
        new HttpRequestException("bad", null, HttpStatusCode.BadRequest)));

    [Fact]
    public void ARefusedConnectionIsTransient() => Assert.True(TransientErrors.IsTransient(new HttpRequestException("refused")));

    [Fact]
    public void NetworkIoErrorsAreTransient() => Assert.True(TransientErrors.IsTransient(new IOException("reset")));

    [Fact]
    public void ProgrammingErrorsAreNotTransient() => Assert.False(TransientErrors.IsTransient(new ArgumentException("bug")));

    [Fact]
    public void TheCallerCancellingIsNotTransient() => Assert.False(TransientErrors.IsTransient(new OperationCanceledException()));
}

public class ProviderTests
{
    private const string Json = """
        { "default": "ollama", "providers": [
          { "name": "ollama", "endpoint": "http://localhost:11434/v1", "model": "gemma3:4b", "apiKeyEnv": null },
          { "name": "cloud",  "endpoint": "https://example.com/v1", "model": "<set a model>", "apiKeyEnv": "CLOUD_KEY" } ] }
        """;

    [Fact]
    public void DefaultProviderIsUsedWhenNoNameIsGiven() => Assert.Equal("ollama", ProviderFile.Parse(Json).Select(null).Name);

    [Fact]
    public void NamesIgnoreCase() => Assert.Equal("cloud", ProviderFile.Parse(Json).Select("CLOUD").Name);

    [Fact]
    public void UnknownProviderListsTheChoices()
    {
        var e = Assert.Throws<InvalidOperationException>(() => ProviderFile.Parse(Json).Select("nope"));
        Assert.Contains("ollama, cloud", e.Message);
    }

    [Fact]
    public void AnUnsetModelPlaceholderIsRejected()
    {
        var e = Assert.Throws<InvalidOperationException>(() => ProviderFile.Parse(Json).Select("cloud").Validate());
        Assert.Contains("no model yet", e.Message);
    }

    [Fact]
    public void LocalProvidersNeedNoKey() =>
        Assert.Equal("ollama", ProviderFile.Parse(Json).Select("ollama").ApiKey(_ => null));

    [Fact]
    public void ACloudProviderNamesTheMissingVariable()
    {
        var e = Assert.Throws<InvalidOperationException>(() => ProviderFile.Parse(Json).Select("cloud").ApiKey(_ => null));
        Assert.Contains("CLOUD_KEY", e.Message);
    }

    [Fact]
    public void TheKeyComesFromTheEnvironment() =>
        Assert.Equal("secret", ProviderFile.Parse(Json).Select("cloud").ApiKey(name => name == "CLOUD_KEY" ? "secret" : null));
}

public class ResilientChatClientTests
{
    private static readonly Exception Busy = new HttpRequestException("busy", null, HttpStatusCode.ServiceUnavailable);
    private static readonly Exception Bad = new HttpRequestException("bad", null, HttpStatusCode.BadRequest);

    private static ResilienceOptions Fast(int retries = 3, int timeoutMs = 2000) => new()
    {
        MaxRetries = retries,
        BaseDelay = TimeSpan.FromMilliseconds(1),
        AttemptTimeout = TimeSpan.FromMilliseconds(timeoutMs),
        FirstTokenTimeout = TimeSpan.FromMilliseconds(timeoutMs),
    };

    private static async Task<string> Stream(IChatClient client)
    {
        var text = new System.Text.StringBuilder();
        await foreach (var update in client.GetStreamingResponseAsync([new ChatMessage(ChatRole.User, "hi")]))
            text.Append(update.Text);
        return text.ToString();
    }

    [Fact]
    public async Task RetriesTransientFailuresThenSucceeds()
    {
        var model = new ScriptedChatClient(new Step(Fail: Busy), new Step(Fail: Busy), new Step(Tokens: ["ok"]));
        var gateway = new ResilientChatClient(model, Fast());

        var response = await gateway.GetResponseAsync([new ChatMessage(ChatRole.User, "hi")]);

        Assert.Equal("ok", response.Text);
        Assert.Equal(3, model.Calls);
    }

    [Fact]
    public async Task DoesNotRetryABadRequest()
    {
        var model = new ScriptedChatClient(new Step(Fail: Bad));
        var gateway = new ResilientChatClient(model, Fast());

        await Assert.ThrowsAsync<HttpRequestException>(() => gateway.GetResponseAsync([new ChatMessage(ChatRole.User, "hi")]));

        Assert.Equal(1, model.Calls);
    }

    [Fact]
    public async Task GivesUpAfterTheMaximumRetries()
    {
        var model = new ScriptedChatClient(new Step(Fail: Busy));
        var gateway = new ResilientChatClient(model, Fast(retries: 2));

        await Assert.ThrowsAsync<HttpRequestException>(() => gateway.GetResponseAsync([new ChatMessage(ChatRole.User, "hi")]));

        Assert.Equal(3, model.Calls); // the first try plus two retries
    }

    [Fact]
    public async Task StreamingRetriesBeforeTheFirstToken()
    {
        var model = new ScriptedChatClient(new Step(Fail: Busy), new Step(Tokens: ["Hel", "lo"]));
        var gateway = new ResilientChatClient(model, Fast());

        Assert.Equal("Hello", await Stream(gateway));
        Assert.Equal(2, model.Calls);
    }

    [Fact]
    public async Task StreamingDoesNotRetryAfterTheFirstToken()
    {
        var model = new ScriptedChatClient(new Step(Tokens: ["Hel"], FailAfterTokens: Busy), new Step(Tokens: ["Hello"]));
        var gateway = new ResilientChatClient(model, Fast());
        var seen = new System.Text.StringBuilder();

        await Assert.ThrowsAsync<HttpRequestException>(async () =>
        {
            await foreach (var update in gateway.GetStreamingResponseAsync([new ChatMessage(ChatRole.User, "hi")]))
                seen.Append(update.Text);
        });

        Assert.Equal("Hel", seen.ToString()); // no repeated text
        Assert.Equal(1, model.Calls);
    }

    [Fact]
    public async Task ASlowFirstTokenIsTimedOutAndRetried()
    {
        var model = new ScriptedChatClient(new Step(Tokens: ["late"], Delay: TimeSpan.FromSeconds(5)), new Step(Tokens: ["ok"]));
        var gateway = new ResilientChatClient(model, Fast(timeoutMs: 100));

        Assert.Equal("ok", await Stream(gateway));
        Assert.Equal(2, model.Calls);
    }

    [Fact]
    public async Task ChaosFailsTheRequestedNumberOfTimes()
    {
        var model = new ScriptedChatClient(new Step(Tokens: ["ok"]));
        var gateway = new ResilientChatClient(new FlakyChatClient(model, failFirst: 2), Fast());

        var response = await gateway.GetResponseAsync([new ChatMessage(ChatRole.User, "hi")]);

        Assert.Equal("ok", response.Text);
        Assert.Equal(1, model.Calls); // the flaky layer failed twice before the real model was reached
    }
}
