using System.ClientModel;
using Microsoft.Extensions.AI;
using OpenAI;
using TokenLab;

// Usage:
//   dotnet run -- tokens  <text | file>        how a tokenizer splits text
//   dotnet run -- similar <corpus-file> <query> which lines mean the most like the query
//   dotnet run -- usage   <text>                our estimate next to the model's own count
const string usage = """
    Token Lab
      tokens  <text | file>          show how text is split into tokens
      similar <corpus-file> <query>  rank the lines of a file by closeness in meaning
      usage   <text>                 compare our token estimate with the model's own count
    """;

if (args.Length < 2) { Console.Error.WriteLine(usage); return 1; }

string command = args[0];
string[] rest = args[1..];
ModelSettings settings = ModelSettings.FromEnvironment();
var client = new OpenAIClient(
    new ApiKeyCredential(settings.ApiKey),
    new OpenAIClientOptions { Endpoint = settings.Endpoint });

switch (command)
{
    case "tokens":
        // One line per input line, so you can compare English, Norwegian, code and JSON side by side.
        foreach (string line in InputLines(rest))
        {
            IReadOnlyList<string> pieces = Tokens.Pieces(line);
            Console.WriteLine(TokenReport.Pieces(pieces));
            Console.WriteLine($"  {TokenReport.Summary(line, pieces.Count)}\n");
        }
        return 0;

    case "similar" when rest.Length >= 2 && File.Exists(rest[0]):
    {
        string[] corpus = File.ReadAllLines(rest[0]).Where(l => l.Trim().Length > 0).ToArray();
        string query = string.Join(' ', rest[1..]);

        IEmbeddingGenerator<string, Embedding<float>> embedder =
            client.GetEmbeddingClient(settings.EmbeddingModel).AsIEmbeddingGenerator();

        // One call embeds the query and every line. Each result is a list of numbers.
        var vectors = await embedder.GenerateAsync(corpus.Prepend(query).ToList());
        float[] queryVector = vectors[0].Vector.ToArray();
        var candidates = corpus
            .Select((text, i) => (text, vectors[i + 1].Vector.ToArray()))
            .ToList();

        Console.WriteLine($"Query: {query}   ({queryVector.Length} numbers per vector, {settings.EmbeddingModel})\n");
        foreach (Match m in Similarity.Rank(queryVector, candidates, top: 5))
            Console.WriteLine($"  {m.Score:0.000}  {m.Text}");
        return 0;
    }

    case "usage":
    {
        string text = string.Join(' ', rest);
        IChatClient chat = client.GetChatClient(settings.ChatModel).AsIChatClient();

        // Ask for one short reply. We only want the numbers the model reports.
        ChatResponse response = await chat.GetResponseAsync(text, new ChatOptions { MaxOutputTokens = 20 });
        Console.WriteLine(TokenReport.Compare(Tokens.Pieces(text).Count, response.Usage?.InputTokenCount));
        Console.WriteLine($"output tokens reported: {response.Usage?.OutputTokenCount}");
        return 0;
    }

    default:
        Console.Error.WriteLine(usage);
        return 1;
}

// If the only argument is a file, use its non-empty lines. Otherwise treat the arguments as one line of text.
static IEnumerable<string> InputLines(string[] input) =>
    input.Length == 1 && File.Exists(input[0])
        ? File.ReadAllLines(input[0]).Where(l => l.Trim().Length > 0)
        : new[] { string.Join(' ', input) };
