namespace PromptPacker;

/// <summary>Reads the sample files: the instructions, the help articles, and a saved conversation.</summary>
public static class Samples
{
    public static string System(string dir) => File.ReadAllText(Path.Combine(dir, "system.txt")).Trim();

    /// <summary>Every .md file under kb/, in name order. The document name is the file name without .md.</summary>
    public static List<Doc> KnowledgeBase(string dir) =>
        Directory.GetFiles(Path.Combine(dir, "kb"), "*.md")
            .Order(StringComparer.Ordinal)
            .Select(f => new Doc(Path.GetFileNameWithoutExtension(f), File.ReadAllText(f).Trim()))
            .ToList();

    /// <summary>A saved conversation: one turn per line, written as "user: ..." or "assistant: ...".</summary>
    public static List<Turn> History(string dir) => ParseHistory(File.ReadAllLines(Path.Combine(dir, "history.txt")));

    public static List<Turn> ParseHistory(IEnumerable<string> lines)
    {
        var turns = new List<Turn>();
        foreach (string line in lines)
        {
            if (line.StartsWith("user: ")) turns.Add(new Turn(Role.User, line[6..]));
            else if (line.StartsWith("assistant: ")) turns.Add(new Turn(Role.Assistant, line[11..]));
        }
        return turns;
    }
}
