namespace AnswerDesk;

/// <summary>
/// The whole answer flow, in one place:
///
///   question -> search text -> search -> gate -> label S1, S2 ... -> pack with a budget -> model -> check the citations
///
/// If the gate keeps nothing, the model is not called and the answer is "not found". If the model cites a label that
/// was not in the prompt, or cites nothing, the answer says so. Nothing here trusts the model to follow the rules.
/// </summary>
public sealed class AnswerFlow(IEmbedder embedder, IVectorStore store, IConversationStore history, IChat chat, string system, Settings settings)
{
    /// <summary>The one sentence for "I do not know". The system prompt asks the model to use it too.</summary>
    public const string NotFoundText = "I could not find that in the knowledge base.";

    public enum Status
    {
        /// <summary>The answer cites at least one source that was in the prompt.</summary>
        Answered,
        /// <summary>Nothing in the knowledge base matched, or the model said it could not find the answer.</summary>
        NotFound,
        /// <summary>The model answered but cited no valid source. Do not show it to a customer as it is.</summary>
        Uncited,
    }

    /// <summary>A piece that went through the gate, with the label the model sees.</summary>
    public sealed record Source(string Label, Hit Hit);

    /// <summary>Everything decided before the model is called. The <c>plan</c> command prints it.</summary>
    public sealed record Prepared(string SearchText, List<Decision> Decisions, List<Source> Sources, Packed? Packed)
    {
        /// <summary>The labels that are in the prompt, after the packer has dropped what did not fit.</summary>
        public HashSet<string> LabelsInPrompt() =>
            Packed is null ? new HashSet<string>() : Packed.Passages.Where(i => i.Kept).Select(i => i.Name).ToHashSet();
    }

    public sealed record Answer(Status Status, string Text, List<Source> Cited, List<string> Notes, Prepared Prepared);

    /// <summary>Search, gate and pack. Calls no chat model, so it is cheap and safe to run to see what would happen.</summary>
    public async Task<Prepared> PrepareAsync(string tenant, string conversation, string question)
    {
        List<Turn> saved = await history.RecentAsync(tenant, conversation, settings.HistoryTurns);
        string searchText = QueryBuilder.SearchText(saved, question);
        List<Hit> hits = await store.SearchAsync(tenant, await embedder.EmbedQueryAsync(searchText), settings.Candidates);
        List<Decision> decisions = Gate.Decide(hits, settings.MinScore, settings.Window, settings.MaxPieces);

        var sources = new List<Source>();
        foreach (Decision d in decisions)
        {
            if (d.Kept) sources.Add(new Source($"S{sources.Count + 1}", d.Hit));
        }
        if (sources.Count == 0) return new Prepared(searchText, decisions, sources, null);

        List<Passage> passages = sources.Select(s => new Passage(s.Label, s.Hit.Chunk.Title + "\n" + s.Hit.Chunk.Text)).ToList();
        Packed packed = new ContextPacker(settings.BudgetTokens).Pack(system, "", saved, passages, question);
        return new Prepared(searchText, decisions, sources, packed);
    }

    public async Task<Answer> AskAsync(string tenant, string conversation, string question)
    {
        Prepared prepared = await PrepareAsync(tenant, conversation, question);
        Answer answer;
        if (prepared.Packed is null)
        {
            answer = new Answer(Status.NotFound, NotFoundText, [], ["No piece was close enough, so the model was not asked."], prepared);
        }
        else
        {
            string text = (await chat.CompleteAsync(prepared.Packed.Messages)).Trim();
            answer = Judge(text, prepared, prepared.Packed);
        }
        await history.AppendAsync(tenant, conversation, Role.User, question);
        await history.AppendAsync(tenant, conversation, Role.Assistant, answer.Text);
        return answer;
    }

    /// <summary>Decide what the model's text is worth: a cited answer, a "not found", or an answer with no support.</summary>
    internal static Answer Judge(string text, Prepared prepared, Packed packed)
    {
        var notes = new List<string>(packed.Notes);
        if (text.Contains(NotFoundText, StringComparison.OrdinalIgnoreCase))
            return new Answer(Status.NotFound, text, [], notes, prepared);

        HashSet<string> inPrompt = prepared.LabelsInPrompt();
        var cited = new List<Source>();
        foreach (string label in Citations.Labels(text))
        {
            Source? found = prepared.Sources.FirstOrDefault(s => s.Label == label);
            if (found is not null && inPrompt.Contains(label)) cited.Add(found);
            else notes.Add($"The answer cites {label}, which was not in the prompt.");
        }
        if (cited.Count == 0)
        {
            notes.Add("The answer cites no source from the prompt.");
            return new Answer(Status.Uncited, text, cited, notes, prepared);
        }
        return new Answer(Status.Answered, text, cited, notes, prepared);
    }
}
