using System.ClientModel;
using BuildDoctor;
using Microsoft.Extensions.AI;
using OpenAI;

// Usage: dotnet run -- <path-to-build-log>
if (args.Length != 1 || !File.Exists(args[0]))
{
    Console.Error.WriteLine("Usage: dotnet run -- <path-to-build-log>");
    return 1;
}

ModelSettings settings = ModelSettings.FromEnvironment();

// One model client. Swap the endpoint and model, and the rest of the code stays the same.
IChatClient chat = new OpenAIClient(
        new ApiKeyCredential(settings.ApiKey),
        new OpenAIClientOptions { Endpoint = settings.Endpoint })
    .GetChatClient(settings.Model)
    .AsIChatClient();

string log = await File.ReadAllTextAsync(args[0]);
var doctor = new Diagnoser(chat);

Console.WriteLine($"Build Doctor ({settings.Model})\n");
await foreach (string text in doctor.ExplainAsync(log))
{
    Console.Write(text); // print each piece as soon as it arrives
}
Console.WriteLine();
return 0;
