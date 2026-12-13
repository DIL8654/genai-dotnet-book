namespace AgentDesk.Tests;

/// <summary>The lab of chapter 18. In the start project these fail until CacheKey.Of is written.</summary>
public class CacheKeyTests
{
    private static List<Turn> User(string text) => [new Turn(Role.User, text)];

    [Fact]
    public void TheKeyIsTheSha256OfTheDescribedText() =>
        Assert.Equal("82dd0140ebf3ca0274eea24fa133149c00c0ccf1a390cbf66ce220a0c7a4bd05", CacheKey.Of("acme", User("hello world")));

    [Fact]
    public void TheKeyIs64LowerCaseHexDigits()
    {
        string key = CacheKey.Of("acme", User("hi"));
        Assert.Equal(64, key.Length);
        Assert.Matches("^[0-9a-f]+$", key);
    }

    [Fact]
    public void WhiteSpaceInsideAndAtTheEndsDoesNotChangeTheKey()
    {
        string a = CacheKey.Of("acme", User("hello world"));
        Assert.Equal(a, CacheKey.Of("acme", User("  hello \t world \n")));
        Assert.Equal(a, CacheKey.Of("acme", User("hello\n\nworld")));
    }

    [Fact]
    public void CaseCounts() => Assert.NotEqual(CacheKey.Of("acme", User("T-1001")), CacheKey.Of("acme", User("t-1001")));

    [Fact]
    public void AnotherTenantGetsAnotherKey()
    {
        Assert.NotEqual(CacheKey.Of("acme", User("hello")), CacheKey.Of("globex", User("hello")));
        Assert.NotEqual(CacheKey.Of("acme", User("hello")), CacheKey.Of("Acme", User("hello")));
    }

    [Fact]
    public void TheOrderAndTheRoleOfTheMessagesCount()
    {
        List<Turn> ab = [new Turn(Role.User, "a"), new Turn(Role.User, "b")];
        List<Turn> ba = [new Turn(Role.User, "b"), new Turn(Role.User, "a")];
        Assert.NotEqual(CacheKey.Of("acme", ab), CacheKey.Of("acme", ba));
        Assert.NotEqual(CacheKey.Of("acme", User("a")), CacheKey.Of("acme", [new Turn(Role.Assistant, "a")]));
    }

    [Fact]
    public void MessagesCannotBeMergedIntoOne() =>
        Assert.NotEqual(CacheKey.Of("acme", [new Turn(Role.User, "a"), new Turn(Role.User, "b")]), CacheKey.Of("acme", User("a b")));

    [Fact]
    public void TextWithAccentsAndSymbolsIsHashedAsUtf8() =>
        Assert.Equal("7a6de038ae0236f087c5851019b7afa400d4887cc63daf3220a7a24c475f0b68",
            CacheKey.Of("acme", [new Turn(Role.System, "You are helpful."), new Turn(Role.User, "Wie geht’s, Bjørn?")]));

    [Fact]
    public void AMissingTenantOrMessagesIsAnError()
    {
        Assert.Throws<ArgumentException>(() => CacheKey.Of(null, User("a")));
        Assert.Throws<ArgumentException>(() => CacheKey.Of("acme", null));
    }
}
