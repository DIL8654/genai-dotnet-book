using System.Text;

namespace PromptPacker;

/// <summary>Prints what the packer decided, so you can see why the prompt looks the way it does.</summary>
public static class PlanReport
{
    public static string Render(Packed p)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"Budget {p.MaxTokens} tokens, used {p.Total}.");
        sb.AppendLine($"  {"instructions",-22} {p.SystemTokens,5}");
        sb.AppendLine($"  {"history",-22} {p.HistoryTokens,5}   ({p.HistoryKept} of {p.HistoryTotal} turns kept)");
        int kept = p.Docs.Count(i => i.Kept);
        sb.AppendLine($"  {"reference material",-22} {p.ReferenceTokens,5}   ({kept} of {p.Docs.Count} documents kept)");
        foreach (PackedItem i in p.Docs)
            sb.AppendLine($"      {(i.Kept ? "kept" : "dropped"),-8} {i.Name} ({i.Tokens}){(i.Kept ? "" : ": " + i.Reason)}");
        sb.AppendLine($"  {"question and framing",-22} {p.QuestionTokens,5}");
        if (p.Notes.Count > 0)
        {
            sb.AppendLine("Notes:");
            foreach (string n in p.Notes) sb.AppendLine($"  - {n}");
        }
        return sb.ToString();
    }
}
