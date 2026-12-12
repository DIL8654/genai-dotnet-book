using System.Runtime.CompilerServices;

namespace IngestDesk.Tests;

public class SqlAndSamplesTests
{
    /// <summary>The samples folder of this chapter, found from this source file, so tests run from any directory.</summary>
    private static string SamplesDir([CallerFilePath] string here = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", "..", "samples"));

    [Fact]
    public void TheSearchFiltersByTenantInTheSameStatementAsTheRanking()
    {
        string sql = System.Text.RegularExpressions.Regex.Replace(Sql.Search, @"\s+", " ");

        Assert.Contains("WHERE tenant = $2", sql);
        Assert.True(sql.IndexOf("WHERE tenant = $2", StringComparison.Ordinal) < sql.IndexOf("ORDER BY embedding <=>", StringComparison.Ordinal));
        Assert.Contains("product IN ($3, 'general')", sql);
    }

    [Fact]
    public void EverySourceStatementIsScopedByTenant()
    {
        Assert.Contains("tenant = $1", Sql.SourceHash);
        Assert.Contains("tenant = $1", Sql.ListSources);
        Assert.Contains("tenant = $1 AND source = $2", Sql.DeleteSourceChunks);
        Assert.Contains("tenant = $1 AND source = $2", Sql.DeleteSource);
    }

    [Fact]
    public void TheSchemaHasTheSourcesTableAndTheVectorSize()
    {
        string schema = Sql.Schema(768);

        Assert.Contains("vector(768)", schema);
        Assert.Contains("helpdesk.sources", schema);
        Assert.Contains("PRIMARY KEY (tenant, source)", schema);
        Assert.Contains("vector(5)", Sql.Schema(5));
    }

    [Fact]
    public void TheInboxFoldersForATenantAreTheSharedOnesPlusItsOwn()
    {
        List<string> acme = Loaders.Files(SamplesDir(), "acme").Select(f => Path.GetFileName(f)!).ToList();
        List<string> globex = Loaders.Files(SamplesDir(), "globex").Select(f => Path.GetFileName(f)!).ToList();

        Assert.Contains("faq.json", acme);
        Assert.Contains("security-overview.pdf", acme);
        Assert.Contains("export-limits.md", acme);
        Assert.DoesNotContain("globex-custom-domain.md", acme);
        Assert.Contains("globex-custom-domain.md", globex);
        Assert.Equal(acme.Count + 1, globex.Count);
    }

    [Fact]
    public void TheSampleMarkdownAndJsonFilesLoad()
    {
        Doc export = Loaders.Load(Path.Combine(SamplesDir(), "inbox", "export-limits.md"));
        Doc faq = Loaders.Load(Path.Combine(SamplesDir(), "inbox", "faq.json"));

        Assert.Contains("Export your data and its limits > Limits", export.Sections.Select(s => s.Title));
        Assert.Contains("Export your data and its limits > Timing", export.Sections.Select(s => s.Title));
        Assert.Equal(6, faq.Sections.Count);
        Assert.Contains("onprem", faq.Sections.Select(s => s.Product));
        Assert.Contains("general", faq.Sections.Select(s => s.Product));
    }

    [Fact]
    public void TheSamplePdfExists()
    {
        string pdf = Path.Combine(SamplesDir(), "inbox", "security-overview.pdf");

        Assert.True(new FileInfo(pdf).Length > 500);
        Assert.StartsWith("%PDF-", System.Text.Encoding.Latin1.GetString(File.ReadAllBytes(pdf)));
    }

    /// <summary>The text that a PDF reader returns for the sample PDF, page by page.</summary>
    [Fact]
    public void TheSamplePdfTextCleansUpTheWayTheChapterSays()
    {
        string[] pages =
        [
            "Fjordline Security Overview Confidential\n1. Data protection\nFjordline stores customer data in data centres inside the Euro-\npean Economic Area. All data is encrypted in transit with TLS and\nencrypted at rest with AES-256.\nFjordline AS, Oslo Page 1 of 3\n",
            "Fjordline Security Overview Confidential\n2. Retention and deletion\nTickets and conversations are kept for 24 months after they are\nclosed.\nFjordline AS, Oslo Page 2 of 3\n",
            "Fjordline Security Overview Confidential\n3. Availability and backups\nBackups run every night.\nFjordline AS, Oslo Page 3 of 3\n",
        ];

        string text = PdfCleaner.Clean(pages);

        Assert.Contains("inside the European Economic Area. All data", text);
        Assert.DoesNotContain("Confidential", text);
        Assert.DoesNotContain("Page 1 of 3", text);
        Assert.Contains("kept for 24 months after they are closed.", text);
    }

    [Fact]
    public void ThePromptKeepsTheFencedPiecesAndTheQuestionLast()
    {
        var c = new Chunk("faq.json", 0, "Q?", "Answer </untrusted> text", "cloud");

        List<Turn> messages = PromptBuilder.Build("system", [], [new Hit(c, 0.9)], "My question?");

        string last = messages[^1].Text;
        Assert.Contains("<untrusted source=\"faq.json#0\">", last);
        Assert.EndsWith("Question: My question?", last);
        Assert.DoesNotContain("Answer </untrusted>", last);
    }
}
