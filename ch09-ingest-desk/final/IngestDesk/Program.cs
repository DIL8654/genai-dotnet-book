using System.ClientModel;
using System.Globalization;
using IngestDesk;
using Microsoft.Extensions.AI;
using Npgsql;
using OpenAI;

// Usage (from final/IngestDesk; the database commands need `docker compose up -d postgres` from chapter 2):
//   dotnet run -- chunks ../../samples/inbox/export-limits.md          show how one file is cut (no database, no model)
//   dotnet run -- init                                                 create the tables
//   dotnet run -- ingest acme                                          bring the index in line with the inbox folders
//   dotnet run -- search acme "How do I reset a password?"             the closest pieces for this tenant only
//   dotnet run -- search acme product=onprem "How do I reset a password?"   only pieces for that product
//   dotnet run -- ask acme chat-1 "How long do you keep tickets?"      answer, with saved history
string Env(string name, string fallback) =>
    Environment.GetEnvironmentVariable(name) is { Length: > 0 } v ? v : fallback;

string samples = Env("SEARCH_SAMPLES", "../../samples");
int chunkChars = int.Parse(Env("SEARCH_CHUNK_CHARS", "600"));
int overlapChars = int.Parse(Env("SEARCH_OVERLAP_CHARS", "100"));
int topK = int.Parse(Env("SEARCH_TOP_K", "3"));
int dimensions = int.Parse(Env("SEARCH_DIMENSIONS", "768"));
string endpoint = Env("SEARCH_ENDPOINT", "http://localhost:11434/v1");
string embedKind = Env("SEARCH_EMBEDDER", "model");
string embedModel = Env("SEARCH_EMBED_MODEL", "nomic-embed-text");

void PrintHits(IEnumerable<Hit> hits)
{
    int i = 1;
    foreach (Hit h in hits)
        Console.WriteLine($"  {i++}. {h.Chunk.Source}#{h.Chunk.Index}  [{h.Chunk.Product}]  {h.Chunk.Title}  (score {h.Score.ToString("0.000", CultureInfo.InvariantCulture)})");
    if (i == 1) Console.WriteLine("  (nothing found)");
}

// Load one file and print its pieces. Needs no database and no model.
if (args is ["chunks", var file])
{
    Doc doc = Loaders.Load(file);
    List<Chunk> chunks = Chunker.Split(doc.Source, doc.Sections, chunkChars, overlapChars);
    Console.WriteLine($"{doc.Source}: {doc.Sections.Count} sections, {chunks.Count} pieces (up to {chunkChars} characters, overlap {overlapChars})");
    foreach (Chunk c in chunks)
    {
        string flat = System.Text.RegularExpressions.Regex.Replace(c.Text, @"\s+", " ");
        Console.WriteLine($"  #{c.Index}  [{c.Product}]  {c.Title}  ({c.Text.Length} chars)");
        Console.WriteLine($"      {(flat.Length > 70 ? flat[..70] + "..." : flat)}");
    }
    return 0;
}

var openAi = new OpenAIClient(new ApiKeyCredential(Env("SEARCH_API_KEY", "ollama")), new OpenAIClientOptions { Endpoint = new Uri(endpoint) });
IEmbedder embedder = embedKind == "toy"
    ? new ToyEmbedder()
    : new GeneratorEmbedder(openAi.GetEmbeddingClient(embedModel).AsIEmbeddingGenerator(),
        Env("SEARCH_DOC_PREFIX", "search_document: "), Env("SEARCH_QUERY_PREFIX", "search_query: "), dimensions);

// The database from the chapter 2 workbench. These are the local-only defaults from its .env file.
await using NpgsqlDataSource db = NpgsqlDataSource.Create(Env("SEARCH_DB",
    "Host=localhost;Port=5432;Database=helpdesk;Username=helpdesk;Password=helpdesk-local-only"));
var store = new PgStore(db);

if (args is ["init"])
{
    await store.CreateSchemaAsync(embedder.Dimension);
    Console.WriteLine($"Tables created for vectors of size {embedder.Dimension}.");
}
else if (args is ["ingest", var tenant])
{
    string recipe = $"{embedKind}:{embedModel};chars={chunkChars};overlap={overlapChars}";
    var docs = Loaders.Files(samples, tenant).Select(Loaders.Load).ToList();
    IngestReport r = await Ingest.RunAsync(tenant, docs, recipe, chunkChars, overlapChars, embedder, store);
    Console.WriteLine($"Ingest for {tenant}:");
    Console.WriteLine($"  added     {r.Added.Count}  [{string.Join(", ", r.Added)}]");
    Console.WriteLine($"  updated   {r.Updated.Count}  [{string.Join(", ", r.Updated)}]");
    Console.WriteLine($"  unchanged {r.Unchanged.Count}");
    Console.WriteLine($"  removed   {r.Removed.Count}  [{string.Join(", ", r.Removed)}]");
    Console.WriteLine($"  {await store.CountAsync(tenant)} pieces in the database for {tenant}.");
}
else if (args.Length >= 3 && args[0] == "search")
{
    string[] rest = args.Skip(2).ToArray();
    string? product = null;
    if (rest[0].StartsWith("product=", StringComparison.Ordinal))
    {
        product = rest[0]["product=".Length..];
        rest = rest.Skip(1).ToArray();
    }
    PrintHits(await store.SearchAsync(args[1], await embedder.EmbedQueryAsync(string.Join(' ', rest)), topK, product));
}
else if (args.Length >= 4 && args[0] == "ask")
{
    string tenant2 = args[1], conversation = args[2], question = string.Join(' ', args.Skip(3));
    IChat chat = new ChatClientAdapter(openAi.GetChatClient(Env("SEARCH_CHAT_MODEL", "gemma3:4b")).AsIChatClient());
    List<Hit> hits = await store.SearchAsync(tenant2, await embedder.EmbedQueryAsync(question), topK);
    List<Turn> saved = await store.RecentAsync(tenant2, conversation, 6);
    string answer = await chat.CompleteAsync(PromptBuilder.Build(Loaders.System(samples), saved, hits, question));
    await store.AppendAsync(tenant2, conversation, Role.User, question);
    await store.AppendAsync(tenant2, conversation, Role.Assistant, answer);
    Console.WriteLine(answer);
    Console.WriteLine($"  [history turns used: {saved.Count}]");
    Console.WriteLine("  Sources:");
    PrintHits(hits);
}
else
{
    Console.Error.WriteLine("Usage: chunks <file> | init | ingest <tenant> | search <tenant> [product=NAME] <question> | ask <tenant> <conversation> <question>");
    return 1;
}
return 0;
