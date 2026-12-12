using System.ClientModel;
using Microsoft.Extensions.AI;
using OpenAI;
using PromptPacker;

// Usage (from final/ContextPacker):
//   dotnet run -- pack 900 How do I fix an SSO error?   show what the packer decided. No model needed.
//   dotnet run -- show 900 How do I fix an SSO error?   show the messages that would be sent. No model needed.
//   dotnet run -- chat                                  a real conversation with a rolling window and a summary
string Env(string name, string fallback) =>
    Environment.GetEnvironmentVariable(name) is { Length: > 0 } v ? v : fallback;

string samples = Env("CONTEXT_SAMPLES", "../../samples");
int budget = int.Parse(Env("CONTEXT_BUDGET", "1200"));
int historyTokens = int.Parse(Env("CONTEXT_HISTORY_TOKENS", "250"));

string system = Samples.System(samples);
List<Doc> kb = Samples.KnowledgeBase(samples);

if (args.Length >= 3 && args[0] is "pack" or "show")
{
    string question = string.Join(' ', args.Skip(2));
    Packed packed = new ContextPacker(int.Parse(args[1]))
        .Pack(system, "", Samples.History(samples), Relevance.Rank(question, kb), question);
    if (args[0] == "pack")
    {
        Console.Write(PlanReport.Render(packed));
    }
    else
    {
        foreach (Turn t in packed.Messages)
        {
            Console.WriteLine($"--- {t.Role.ToString().ToLowerInvariant()} ---");
            Console.WriteLine(t.Text);
        }
    }
    return 0;
}

if (args is ["chat"])
{
    IChatClient client = new OpenAIClient(
            new ApiKeyCredential(Env("CONTEXT_API_KEY", "ollama")),
            new OpenAIClientOptions { Endpoint = new Uri(Env("CONTEXT_ENDPOINT", "http://localhost:11434/v1")) })
        .GetChatClient(Env("CONTEXT_MODEL", "gemma3:4b"))
        .AsIChatClient();
    IChat chat = new ChatClientAdapter(client);
    var summarizer = new ModelSummarizer(chat);
    var packer = new ContextPacker(budget);
    Conversation conversation = Conversation.Empty;

    Console.WriteLine("Ask Helpdesk Copilot. Type /quit to stop.");
    while (true)
    {
        Console.Write("> ");
        string? line = Console.ReadLine();
        if (line is null || line.Trim() == "/quit") break;
        string question = line.Trim();
        if (question.Length == 0) continue;

        Compactor.Result compacted = await Compactor.CompactAsync(conversation, historyTokens, summarizer);
        conversation = compacted.Conversation;
        if (compacted.Summarised) Console.WriteLine("  [older turns were summarised]");
        else if (compacted.Failed) Console.WriteLine("  [the summary failed, older turns were dropped]");

        Packed packed;
        try
        {
            packed = packer.Pack(system, conversation.Summary, conversation.Recent, Relevance.Rank(question, kb), question);
        }
        catch (ContextTooLargeException e)
        {
            Console.WriteLine(e.Message);
            continue;
        }
        string answer = await chat.CompleteAsync(packed.Messages);
        Console.WriteLine(answer);
        Console.WriteLine($"  [context {packed.Total} of {packed.MaxTokens} tokens | {packed.HistoryKept} recent turns | " +
                          $"summary: {(string.IsNullOrWhiteSpace(conversation.Summary) ? "no" : "yes")} | documents: {packed.Docs.Count(i => i.Kept)}]");
        // Store only the question and the answer. The reference material is fetched again for each question.
        conversation = conversation.Add(question, answer);
    }
    return 0;
}

Console.Error.WriteLine("Usage: pack <max-tokens> <question> | show <max-tokens> <question> | chat");
return 1;
