namespace AnswerDesk;

/// <summary>
/// Chooses the text that is sent to the search. A short follow-up such as "And on the server version?" means
/// nothing alone, so the previous customer question is put in front of it. A cheap trick. A model that rewrites
/// the question is better, and costs one more call.
/// </summary>
public static class QueryBuilder
{
    /// <summary>A question with fewer words than this is treated as a follow-up.</summary>
    internal const int ShortWords = 5;

    public static string SearchText(IReadOnlyList<Turn> history, string question)
    {
        if (question.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length >= ShortWords) return question;
        for (int i = history.Count - 1; i >= 0; i--)
        {
            if (history[i].Role == Role.User) return history[i].Text + " " + question;
        }
        return question;
    }
}
