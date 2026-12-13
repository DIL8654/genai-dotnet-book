namespace AnswerDesk.Tests;

public class LoadersTests
{
    [Fact]
    public void MarkdownSectionsUseTheHeadingPathAsTitle()
    {
        string md = "# Export\n\nIntro text.\n\n## Limits\n\nUp to 50,000 tasks.\n\n### Attachments\n\nNot in the ZIP.\n\n## Timing\n\nUnder a minute.";

        List<Section> sections = MarkdownLoader.Sections("export.md", md);

        Assert.Equal(new[] { "Export", "Export > Limits", "Export > Limits > Attachments", "Export > Timing" }, sections.Select(s => s.Title).ToArray());
        Assert.Equal("Up to 50,000 tasks.", sections[1].Text);
    }

    [Fact]
    public void FrontMatterSetsTheProductAndIsNotPartOfTheText()
    {
        List<Section> sections = MarkdownLoader.Sections("a.md", "---\nproduct: onprem\n---\n# Title\n\nBody.");

        Section only = Assert.Single(sections);
        Assert.Equal("onprem", only.Product);
        Assert.Equal("Body.", only.Text);
    }

    [Fact]
    public void TheProductIsGeneralWhenThereIsNoFrontMatter() =>
        Assert.Equal("general", MarkdownLoader.Sections("a.md", "# T\n\nBody.")[0].Product);

    [Fact]
    public void AHashInsideACodeBlockIsNotAHeading()
    {
        List<Section> sections = MarkdownLoader.Sections("a.md", "# Title\n\nRun this:\n\n```\n# not a heading\necho hi\n```");

        Section only = Assert.Single(sections);
        Assert.Contains("# not a heading", only.Text);
    }

    [Fact]
    public void TextWithoutAnyHeadingUsesTheSourceNameAsTitle() =>
        Assert.Equal("notes.md", MarkdownLoader.Sections("notes.md", "Just a paragraph.")[0].Title);

    [Fact]
    public void EmptyHeadingsAndEmptyFilesGiveNoSections()
    {
        Assert.Empty(MarkdownLoader.Sections("a.md", "# Only a title"));
        Assert.Empty(MarkdownLoader.Sections("a.md", ""));
    }

    [Fact]
    public void JsonRecordsBecomeOneSectionEach()
    {
        string json = "[{\"question\":\"Q1?\",\"answer\":\"A1.\",\"product\":\"cloud\"},{\"question\":\"Q2?\",\"answer\":\"A2.\"}]";

        List<Section> sections = JsonLoader.Sections("faq.json", json);

        Assert.Equal(new[] { "Q1?", "Q2?" }, sections.Select(s => s.Title).ToArray());
        Assert.Equal(new[] { "cloud", "general" }, sections.Select(s => s.Product).ToArray());
        Assert.Equal("A2.", sections[1].Text);
    }

    [Fact]
    public void JsonProblemsAreReportedWithTheFileAndTheRecord()
    {
        Assert.Contains("faq.json", Assert.Throws<ArgumentException>(() => JsonLoader.Sections("faq.json", "{\"a\": 1}")).Message);
        Assert.Contains("record 1", Assert.Throws<ArgumentException>(() => JsonLoader.Sections("faq.json", "[{\"question\":\"Q?\"}]")).Message);
        Assert.Contains("Bad JSON", Assert.Throws<ArgumentException>(() => JsonLoader.Sections("faq.json", "[{\"question\":")).Message);
    }

    [Fact]
    public void TheLoaderPicksTheFormatByExtensionAndHashesTheContent()
    {
        Doc md = Loaders.FromText("a.md", "# T\n\nBody.");
        Doc same = Loaders.FromText("b.md", "# T\n\nBody.");
        Doc other = Loaders.FromText("a.md", "# T\n\nBody changed.");

        Assert.Equal(md.ContentHash, same.ContentHash);
        Assert.NotEqual(md.ContentHash, other.ContentHash);
        Assert.Throws<ArgumentException>(() => Loaders.FromText("a.docx", "x"));
    }
}
