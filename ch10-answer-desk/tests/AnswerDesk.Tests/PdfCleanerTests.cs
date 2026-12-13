namespace AnswerDesk.Tests;

public class PdfCleanerTests
{
    private static readonly string[] Pages =
    [
        "Security Overview Confidential\n1. Data protection\nWe store data in the Euro-\npean Economic Area.\nAll data is encrypted.\nAcme AS, Oslo Page 1 of 3\n",
        "Security Overview Confidential\n2. Retention\nTickets are kept for 24 months.\nAcme AS, Oslo Page 2 of 3\n",
        "Security Overview Confidential\n3. Backups\nBackups run every night.\nAcme AS, Oslo Page 3 of 3\n",
    ];

    [Fact]
    public void HeadersAndFootersThatRepeatOnMostPagesAreRemoved()
    {
        List<string> cleaned = PdfCleaner.DropRepeatedLines(Pages);

        Assert.Equal(3, cleaned.Count);
        string all = string.Join("\n", cleaned);
        Assert.DoesNotContain("Confidential", all);
        Assert.DoesNotContain("Acme AS", all);
        Assert.DoesNotContain("Page 2 of 3", all);
        Assert.Contains("1. Data protection", all);
        Assert.Contains("Tickets are kept for 24 months.", all);
    }

    [Fact]
    public void ALineThatAppearsOnOnlyOnePageIsKept()
    {
        List<string> cleaned = PdfCleaner.DropRepeatedLines(["Header\nOnly here\n", "Header\nOther\n", "Header\nMore\n"]);

        Assert.Contains("Only here", cleaned[0]);
        Assert.DoesNotContain("Header", cleaned[0]);
    }

    [Fact]
    public void ALineRepeatedTwiceOnOnePageDoesNotCountAsAHeader()
    {
        List<string> cleaned = PdfCleaner.DropRepeatedLines(["Note\nNote\nBody one\n", "Body two\n", "Body three\n"]);

        Assert.Contains("Note", cleaned[0]);
    }

    [Fact]
    public void ASinglePageKeepsEverything() =>
        Assert.Equal("A\nA\nB\n", PdfCleaner.DropRepeatedLines(["A\nA\nB\n"])[0]);

    [Fact]
    public void CleanJoinsSplitWordsAndWrappedLines()
    {
        string text = PdfCleaner.Clean(Pages);

        Assert.Contains("We store data in the European Economic Area. All data is encrypted.", text);
        Assert.DoesNotContain("Euro-", text);
    }

    [Fact]
    public void CleanKeepsBlankLinesAsParagraphBreaks() =>
        Assert.Equal("First line second line\n\nNew paragraph", PdfCleaner.Clean(["First line\nsecond line\n\nNew paragraph\n"]));

    [Fact]
    public void ARealHyphenBeforeACapitalLetterOrDigitIsKept()
    {
        string text = PdfCleaner.Clean(["Use SSO-\n101 codes and e-\nmail.\n"]);

        Assert.Contains("SSO- 101", text);
        Assert.Contains("email", text);
    }

    [Fact]
    public void APdfWithNoTextGivesNoSections()
    {
        Assert.Empty(PdfCleaner.Sections("scan.pdf", ["", "\n"]));
        Assert.Single(PdfCleaner.Sections("a.pdf", Pages));
    }
}
