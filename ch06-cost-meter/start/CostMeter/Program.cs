using System.ClientModel;
using CostMeter;
using Microsoft.Extensions.AI;
using OpenAI;

// Usage (from final/CostMeter):
//   dotnet run -- ask acme Why is my invoice wrong?   one real call, priced and written to the ledger
//   dotnet run -- simulate acme 20                    20 pretend calls, to watch the budget stop
//   dotnet run -- report [price-model]                the table. Add a model name to re-price it.
const string SystemPrompt = "You are a concise support assistant. Answer in at most four sentences.";

string Env(string name, string fallback) =>
    Environment.GetEnvironmentVariable(name) is { Length: > 0 } v ? v : fallback;

string modelName = Env("COSTMETER_MODEL", "gemma3:4b");
string pricesFile = Env("COSTMETER_PRICES", "../../prices.json");
string ledgerFile = Env("COSTMETER_LEDGER", "usage.jsonl");
decimal dailyBudget = decimal.Parse(Env("COSTMETER_BUDGET", "0.01"), System.Globalization.CultureInfo.InvariantCulture);
const int maxOutputTokens = 300;

PriceTable prices = PriceTable.Load(pricesFile);
var ledger = new Ledger(LedgerFile.Load(ledgerFile));
TimeProvider clock = TimeProvider.System;
var guard = new BudgetGuard(ledger, dailyBudget, clock);

async Task<bool> CallAsync(MeteredChat chat, string tenant, string question)
{
    try
    {
        MeteredChat.Answer a = await chat.AskAsync(tenant, SystemPrompt, question);
        LedgerFile.Append(ledgerFile, ledger.Entries[^1]);
        Console.WriteLine(a.Text);
        Console.WriteLine($"  [{a.Source} tokens: {a.Usage.InputTokens} in, {a.Usage.OutputTokens} out, cost {Report.Money(a.Cost)} USD]");
        return true;
    }
    catch (BudgetExceededException e)
    {
        Console.WriteLine(e.Message);
        return false;
    }
}

if (args.Length >= 3 && args[0] == "ask")
{
    IChatClient client = new OpenAIClient(
            new ApiKeyCredential(Env("COSTMETER_API_KEY", "ollama")),
            new OpenAIClientOptions { Endpoint = new Uri(Env("COSTMETER_ENDPOINT", "http://localhost:11434/v1")) })
        .GetChatClient(modelName)
        .AsIChatClient();
    var chat = new MeteredChat(client, modelName, prices.PriceFor(modelName), maxOutputTokens, ledger, guard, clock);
    await CallAsync(chat, args[1], string.Join(' ', args.Skip(2)));
}
else if (args.Length == 3 && args[0] == "simulate")
{
    // A pretend model: 800 tokens in, 300 out, priced like "example-small".
    var chat = new MeteredChat(new SimulatedChatClient(800, 300), "example-small", prices.PriceFor("example-small"),
        maxOutputTokens, ledger, guard, clock);
    for (int i = 1; i <= int.Parse(args[2]); i++)
    {
        Console.Write($"call {i}: ");
        if (!await CallAsync(chat, args[1], $"Simulated question {i}"))
        {
            break;
        }
    }
}
else if (args.Length >= 1 && args[0] == "report")
{
    Console.Write(Report.Render(ledger.Entries, prices, args.Length > 1 ? args[1] : null));
}
else
{
    Console.Error.WriteLine("Usage: ask <tenant> <question> | simulate <tenant> <calls> | report [price-model]");
    return 1;
}
return 0;
