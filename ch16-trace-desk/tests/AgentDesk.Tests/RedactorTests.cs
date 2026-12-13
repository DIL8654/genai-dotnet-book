namespace AgentDesk.Tests;

public class RedactorTests
{
    [Fact]
    public void AnEmailAddressIsReplaced() =>
        Assert.Equal("write to [email] now", Redactor.Redact("write to anna.berg@acme.example now"));

    [Fact]
    public void EveryEmailAddressInTheTextIsReplaced() =>
        Assert.Equal("[email] and [email]", Redactor.Redact("a@x.io and b+tag@y.example.com"));

    [Fact]
    public void ABearerTokenIsReplacedAndTheWordStays() =>
        Assert.Equal("Authorization: Bearer [secret]", Redactor.Redact("Authorization: Bearer abcdef1234567890xyz"));

    [Fact]
    public void ALabelledSecretKeepsItsLabelAndItsSeparator()
    {
        Assert.Equal("login with password=[secret] please", Redactor.Redact("login with password=hunter2hunter2 please"));
        Assert.Equal("api_key: [secret]", Redactor.Redact("api_key: abc123"));
    }

    [Fact]
    public void TheLabelMayBeInAnyCase() =>
        Assert.Equal("PASSWORD = [secret]", Redactor.Redact("PASSWORD = s3cret!"));

    [Fact]
    public void AKeyThatStartsWithSkIsReplaced() =>
        Assert.Equal("my key is [secret]", Redactor.Redact("my key is sk-abc123def456ghi789"));

    [Fact]
    public void APhoneNumberWithSpacesIsReplaced() =>
        Assert.Equal("call [number] today", Redactor.Redact("call +47 912 34 567 today"));

    [Fact]
    public void NineDigitsAreReplacedButEightAreNot()
    {
        Assert.Equal("12345678", Redactor.Redact("12345678"));
        Assert.Equal("[number]", Redactor.Redact("123456789"));
    }

    [Fact]
    public void TicketIdsErrorCodesAndDatesStay()
    {
        const string text = "T-1001 failed with SSO-102 on 2026-12-13";

        Assert.Equal(text, Redactor.Redact(text));
    }

    [Fact]
    public void ATextWithNothingToHideIsNotChanged() =>
        Assert.Equal("How long do you keep tickets?", Redactor.Redact("How long do you keep tickets?"));

    [Fact]
    public void NullGivesAnEmptyText() => Assert.Equal("", Redactor.Redact(null));

    [Fact]
    public void SeveralKindsInOneTextAreAllReplaced() =>
        Assert.Equal("mail [email], token: [secret], tel [number]", Redactor.Redact("mail anna@acme.example, token: abcdef12345, tel 0047 9123 4567"));
}
