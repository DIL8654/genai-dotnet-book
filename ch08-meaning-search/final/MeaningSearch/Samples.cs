namespace MeaningSearch;

/// <summary>Reads the sample files. Articles in kb/ are for everyone. Articles in kb-TENANT/ are for that tenant only.</summary>
public static class Samples
{
    public static string System(string dir) => File.ReadAllText(Path.Combine(dir, "system.txt")).Trim();

    /// <summary>Article name to text, in name order: the shared articles, then the tenant's own.</summary>
    public static Dictionary<string, string> Articles(string dir, string tenant)
    {
        var result = new Dictionary<string, string>();
        foreach (string folder in new[] { "kb", $"kb-{tenant}" })
        {
            string path = Path.Combine(dir, folder);
            if (!Directory.Exists(path)) continue;
            foreach (string f in Directory.GetFiles(path, "*.md").Order(StringComparer.Ordinal))
                result[Path.GetFileNameWithoutExtension(f)] = File.ReadAllText(f).Trim();
        }
        return result;
    }
}
