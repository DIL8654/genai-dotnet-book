using System.ClientModel;
using System.ClientModel.Primitives;
using Microsoft.Extensions.AI;
using ModelGateway;
using OpenAI;

// Usage:
//   dotnet run -- providers
//   dotnet run -- ask  [--provider=claude] [--chaos=2] <question>
//   dotnet run -- chat [--provider=claude] [--chaos=2]
const string usage = """
    Model Gateway
      providers                 list the providers in providers.json
      ask  <question>           one question, streamed
      chat                      a conversation (type 'exit' to stop)
    Options: --provider=<name>  choose a provider (default: the one in providers.json)
             --chaos=<n>        fail the first n calls on purpose, to watch the retries
    """;

if (args.Length == 0) { Console.Error.WriteLine(usage); return 1; }

string? Option(string name) => args.FirstOrDefault(a => a.StartsWith($"--{name}="))?[($"--{name}=".Length)..];
string[] words = args.Skip(1).Where(a => !a.StartsWith("--")).ToArray();

string providersPath = Environment.GetEnvironmentVariable("GATEWAY_PROVIDERS") ?? "../../providers.json";
ProviderFile file = ProviderFile.Load(providersPath);

if (args[0] == "providers")
{
    foreach (Provider p in file.Providers)
        Console.WriteLine($"{(p.Name == file.Default ? "*" : " ")} {p.Name,-8} {p.Model,-28} {p.Endpoint}");
    return 0;
}

Provider provider = file.Select(Option("provider"));
provider.Validate();

// The model client. The OpenAI library retries on its own by default; we turn that off,
// so that exactly one layer (ours) decides when to retry, and the waits do not multiply.
var clientOptions = new OpenAIClientOptions { Endpoint = new Uri(provider.Endpoint), RetryPolicy = new ClientRetryPolicy(0) };
IChatClient inner = new OpenAIClient(new ApiKeyCredential(provider.ApiKey(Environment.GetEnvironmentVariable)), clientOptions)
    .GetChatClient(provider.Model)
    .AsIChatClient();

if (int.TryParse(Option("chaos"), out int chaos) && chaos > 0)
    inner = new FlakyChatClient(inner, chaos);

IChatClient gateway = new ResilientChatClient(inner, new ResilienceOptions
{
    OnRetry = message => Console.Error.WriteLine($"  [{message}]"),
});

// Chat models remember nothing. We keep the history and send all of it every time.
var history = new List<ChatMessage>
{
    new(ChatRole.System, "You are a concise assistant for a help desk. Answer in at most three sentences."),
};

async Task<string> Turn(string userText)
{
    history.Add(new ChatMessage(ChatRole.User, userText));
    var reply = new System.Text.StringBuilder();
    await foreach (ChatResponseUpdate update in gateway.GetStreamingResponseAsync(history))
    {
        Console.Write(update.Text);
        reply.Append(update.Text);
    }
    Console.WriteLine();
    history.Add(new ChatMessage(ChatRole.Assistant, reply.ToString()));
    return reply.ToString();
}

Console.WriteLine($"[{provider.Name}: {provider.Model}]");
switch (args[0])
{
    case "ask" when words.Length > 0:
        await Turn(string.Join(' ', words));
        return 0;

    case "chat":
        while (true)
        {
            Console.Write("\nyou> ");
            string? line = Console.ReadLine();
            if (string.IsNullOrWhiteSpace(line) || line.Equals("exit", StringComparison.OrdinalIgnoreCase)) return 0;
            await Turn(line);
            // This is the whole point of "stateless": the next call sends all of this again.
            Console.WriteLine($"[next call sends {history.Count} messages, {history.Sum(m => m.Text.Length)} characters]");
        }

    default:
        Console.Error.WriteLine(usage);
        return 1;
}
