using System.ClientModel;
using Microsoft.Extensions.AI;
using OpenAI;
using TriageDesk;

// Usage:
//   dotnet run -- triage samples/ticket-sso.txt   typed answer only
//   dotnet run -- reply  samples/ticket-sso.txt   typed answer, then a draft reply using tools
if (args.Length != 2 || !File.Exists(args[1]) || args[0] is not ("triage" or "reply"))
{
    Console.Error.WriteLine("Usage: dotnet run -- <triage|reply> <ticket-file>");
    return 1;
}

ModelSettings settings = ModelSettings.FromEnvironment();

// One client for both steps. The tool step overrides the model name per call.
IChatClient chat = new OpenAIClient(
        new ApiKeyCredential(settings.ApiKey),
        new OpenAIClientOptions { Endpoint = settings.Endpoint })
    .GetChatClient(settings.Model)
    .AsIChatClient();

string ticket = await File.ReadAllTextAsync(args[1]);

TriageOutcome outcome = await new TriageService(chat).TriageAsync(ticket);
Console.WriteLine($"Triage ({outcome.Attempts} model call{(outcome.Attempts == 1 ? "" : "s")}):");
Console.WriteLine($"  {outcome.Triage}");

if (args[0] == "reply")
{
    var tools = new TicketTools();
    string draft = await new ReplyDrafter(chat, tools, settings.ToolModel, settings.MaxSteps)
        .DraftAsync(ticket, outcome.Triage);
    Console.WriteLine($"\nTools the model called: [{string.Join(", ", tools.Calls)}]");
    Console.WriteLine($"\nDraft reply:\n{draft}");
}
return 0;
