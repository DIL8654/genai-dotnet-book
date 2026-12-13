namespace AgentDesk.Tests;

public class JsonRpcTests
{
    [Fact]
    public void QuoteEscapesNewLinesQuotesAndBackslashes()
    {
        Assert.Equal("\"a\\nb\\\"c\\\\d\"", JsonRpc.Quote("a\nb\"c\\d"));
    }

    [Fact]
    public void AMessageBuiltHereHasNoRawNewLine()
    {
        string line = JsonRpc.Request(1, "tools/call", "{\"text\":" + JsonRpc.Quote("two\nlines") + "}");

        Assert.DoesNotContain('\n', line);
    }

    [Fact]
    public void ARequestIsReadBackWithItsIdMethodAndParams()
    {
        RpcMessage m = JsonRpc.Parse(JsonRpc.Request(7, "tools/list", "{\"cursor\":\"x\"}"));

        Assert.True(m.IsRequest);
        Assert.Equal("7", m.Id);
        Assert.Equal("tools/list", m.Method);
        Assert.Equal("x", m.Params!.Value.GetProperty("cursor").GetString());
    }

    [Fact]
    public void ANotificationHasNoId()
    {
        RpcMessage m = JsonRpc.Parse(JsonRpc.Notification("notifications/initialized"));

        Assert.True(m.IsNotification);
        Assert.Null(m.Id);
    }

    [Fact]
    public void AResultAndAnErrorAreResponses()
    {
        RpcMessage ok = JsonRpc.Parse(JsonRpc.Result("3", "{\"a\":1}"));
        RpcMessage bad = JsonRpc.Parse(JsonRpc.Error("3", -32601, "Method not found"));

        Assert.True(ok.IsResponse);
        Assert.NotNull(ok.Result);
        Assert.True(bad.IsResponse);
        Assert.Equal(-32601, bad.Error!.Value.GetProperty("code").GetInt32());
    }

    [Fact]
    public void AStringIdIsKeptWithItsQuotes()
    {
        RpcMessage m = JsonRpc.Parse("{\"jsonrpc\":\"2.0\",\"id\":\"abc\",\"method\":\"ping\"}");

        Assert.Equal("\"abc\"", m.Id);
    }

    [Fact]
    public void StringObjectBuildsAnObjectOfText()
    {
        Assert.Equal("{\"id\":\"T-1\",\"note\":\"a\\nb\"}",
            JsonRpc.StringObject(new Dictionary<string, string> { ["id"] = "T-1", ["note"] = "a\nb" }));
    }

    [Fact]
    public void TextThatIsNotJsonIsRejected()
    {
        var e = Assert.Throws<ArgumentException>(() => JsonRpc.Parse("Server starting..."));

        Assert.Contains("not JSON", e.Message);
    }

    [Fact]
    public void JsonThatIsNotAJsonRpcMessageIsRejected()
    {
        var e = Assert.Throws<ArgumentException>(() => JsonRpc.Parse("{\"id\":1}"));

        Assert.Contains("not a JSON-RPC 2.0 message", e.Message);
    }
}
