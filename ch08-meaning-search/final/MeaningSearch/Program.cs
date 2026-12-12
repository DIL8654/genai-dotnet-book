using System.ClientModel;
using MeaningSearch;
using Microsoft.Extensions.AI;
using Npgsql;
using OpenAI;

// Usage (from final/MeaningSearch; the database commands need `docker compose up -d postgres` from chapter 2):
//   dotnet run -- compare "Why was I charged twice?"           keyword ranking next to meaning ranking, in memory
//   dotnet run -- init                                         create the tables
//   dotnet run -- index acme                                   embed the articles for a tenant and store them
//   dotnet run -- search acme "How do I set up SSO?"           the closest pieces for this tenant only
//   dotnet run -- ask acme chat-1 "How do I set up SSO?"       answer, with saved history
string Env(string name, string fallback) =>
    Environment.GetEnvironmentVariable(name) is { Length: > 0 } v ? v : fallback;

string samples = Env("SEARCH_SAMPLES", "../../samples");
int chunkChars = int.Parse(Env("SEARCH_CHUNK_CHARS", "600"));
int topK = int.Parse(Env("SEARCH_TOP_K", "3"));
int dimensions = int.Parse(Env("SEARCH_DIMENSIONS", "768"));
string endpoint = Env("SEARCH_ENDPOINT", "http://localhost:11434/v1");
var openAi = new OpenAIClient(new ApiKeyCredential(Env("SEARCH_API_KEY", "ollama")), new OpenAIClientOptions { Endpoint = new Uri(endpoint) });

IEmbedder embedder = Env("SEARCH_EMBEDDER", "model") == "toy"
    ? new ToyEmbedder()
    : new GeneratorEmbedder(openAi.GetEmbeddingClient(Env("SEARCH_EMBED_MODEL", "nomic-embed-text")).AsIEmbeddingGenerator(),
        Env("SEARCH_DOC_PREFIX", "search_document: "), Env("SEARCH_QUERY_PREFIX", "search_query: "), dimensions);

void PrintHits(IEnumerable<Hit> hits, bool decimals)
{
    int i = 1;
    foreach (Hit h in hits)
        Console.WriteLine($"  {i++}. {h.Chunk.Source}#{h.Chunk.Index}  {h.Chunk.Title}  (score {(decimals ? h.Score.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture) : ((int)h.Score).ToString())})");
    if (i == 1) Console.WriteLine("  (nothing found)");
}

if (args.Length >= 2 && args[0] == "compare")
{
    string question = string.Join(' ', args.Skip(1));
    var memory = new InMemoryVectorStore();
    var all = new List<Chunk>();
    foreach ((string name, string text) in Samples.Articles(samples, "none")) all.AddRange(Chunker.Split(name, text, chunkChars));
    foreach (Chunk c in all) await memory.UpsertAsync("none", c, await embedder.EmbedDocumentAsync(c.EmbeddingInput));
    Console.WriteLine($"Question: {question}");
    Console.WriteLine("Keyword ranking (counts shared words):");
    PrintHits(KeywordRank.Rank(question, all, topK), false);
    Console.WriteLine("Meaning ranking (compares vectors):");
    PrintHits(await memory.SearchAsync("none", await embedder.EmbedQueryAsync(question), topK), true);
    return 0;
}

// The database from the chapter 2 workbench. These are the local-only defaults from its .env file.
await using NpgsqlDataSource db = NpgsqlDataSource.Create(Env("SEARCH_DB",
    "Host=localhost;Port=5432;Database=helpdesk;Username=helpdesk;Password=helpdesk-local-only"));
var store = new PgStore(db);

if (args is ["init"])
{
    await store.CreateSchemaAsync(embedder.Dimension);
    Console.WriteLine($"Tables created for vectors of size {embedder.Dimension}.");
}
else if (args is ["index", var tenant])
{
    int n = await Indexer.IndexAsync(tenant, Samples.Articles(samples, tenant), chunkChars, embedder, store);
    Console.WriteLine($"Stored {n} pieces for {tenant} ({await store.CountAsync(tenant)} in the database).");
}
else if (args.Length >= 3 && args[0] == "search")
{
    string question = string.Join(' ', args.Skip(2));
    PrintHits(await store.SearchAsync(args[1], await embedder.EmbedQueryAsync(question), topK), true);
}
else if (args.Length >= 4 && args[0] == "ask")
{
    string tenant2 = args[1], conversation = args[2], question = string.Join(' ', args.Skip(3));
    IChat chat = new ChatClientAdapter(openAi.GetChatClient(Env("SEARCH_CHAT_MODEL", "gemma3:4b")).AsIChatClient());
    List<Hit> hits = await store.SearchAsync(tenant2, await embedder.EmbedQueryAsync(question), topK);
    List<Turn> saved = await store.RecentAsync(tenant2, conversation, 6);
    string answer = await chat.CompleteAsync(PromptBuilder.Build(Samples.System(samples), saved, hits, question));
    await store.AppendAsync(tenant2, conversation, Role.User, question);
    await store.AppendAsync(tenant2, conversation, Role.Assistant, answer);
    Console.WriteLine(answer);
    Console.WriteLine($"  [history turns used: {saved.Count}]");
    Console.WriteLine("  Sources:");
    PrintHits(hits, true);
}
else
{
    Console.Error.WriteLine("Usage: compare <question> | init | index <tenant> | search <tenant> <question> | ask <tenant> <conversation> <question>");
    return 1;
}
return 0;
