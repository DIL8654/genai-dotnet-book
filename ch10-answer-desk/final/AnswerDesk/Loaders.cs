using System.Security.Cryptography;
using System.Text;

namespace AnswerDesk;

/// <summary>Picks the right loader for a file by its extension, and finds the files for a tenant.</summary>
public static class Loaders
{
    public static bool Supported(string file) =>
        Path.GetExtension(file).ToLowerInvariant() is ".md" or ".json" or ".pdf";

    /// <summary>Text formats. Used directly by tests, which have no files.</summary>
    public static Doc FromText(string source, string content)
    {
        string ext = Path.GetExtension(source).ToLowerInvariant();
        List<Section> sections = ext switch
        {
            ".md" => MarkdownLoader.Sections(source, content),
            ".json" => JsonLoader.Sections(source, content),
            _ => throw new ArgumentException($"Not a text format: {source}"),
        };
        return new Doc(source, Sha256(Encoding.UTF8.GetBytes(content)), sections);
    }

    public static Doc Load(string file)
    {
        string source = Path.GetFileName(file);
        if (Path.GetExtension(file).Equals(".pdf", StringComparison.OrdinalIgnoreCase))
            return new Doc(source, Sha256(File.ReadAllBytes(file)), PdfCleaner.Sections(source, PdfText.Pages(file)));
        return FromText(source, File.ReadAllText(file));
    }

    /// <summary>The shared files in inbox/, then the tenant's own files in inbox-TENANT/. Each folder is read in name order.</summary>
    public static List<string> Files(string samples, string tenant)
    {
        var result = new List<string>();
        foreach (string folder in new[] { "inbox", $"inbox-{tenant}" })
        {
            string dir = Path.Combine(samples, folder);
            if (Directory.Exists(dir))
                result.AddRange(Directory.GetFiles(dir).Where(Supported).Order(StringComparer.Ordinal));
        }
        return result;
    }

    public static string System(string samples) => File.ReadAllText(Path.Combine(samples, "system.txt")).Trim();

    public static string Sha256(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
}
