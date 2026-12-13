using System.ClientModel;
using System.Globalization;
using AgentDesk;
using Microsoft.Extensions.AI;
using Npgsql;
using OpenAI;

// Usage (from final/AgentDesk; the database commands need `docker compose up -d postgres` from chapter 2):
//   dotnet run -- chunks ../../samples/inbox/export-limits.md          show how one file is cut (no database, no model)
//   dotnet run -- init                                                 create the tables
//   dotnet run -- ingest acme                                          bring the index in line with the inbox folders
//   dotnet run -- search acme "How do I reset a password?"             the closest pieces for this tenant only
//   dotnet run -- search acme product=onprem "How do I reset a password?"   only pieces for that product
//   dotnet run -- plan acme chat-1 "How long do you keep tickets?"     what would be sent, and why (no chat model is called)
//   dotnet run -- ask acme chat-1 "How long do you keep tickets?"      the full flow: a cited answer, or "not found"
//   dotnet run -- check                                                run the questions in samples/questions.txt
//   dotnet run -- agent acme "What does error SSO-102 mean?"           the agent: it chooses tools, you approve changes
//   dotnet run -- resume run-123 yes                                   answer a run that is waiting for your approval
//   dotnet run -- team acme "What is the status of T-1001 and what does its error mean?"   router, plan, specialists, writer
//   dotnet run -- eval ../../samples/evals/helpdesk.jsonl              run the evaluation set (needs the model)
//   dotnet run -- eval-compare base.json new.json                      compare two saved reports (no model)
//   dotnet run -- traces 10                                            the last runs, one line each (no model, no database)
//   dotnet run -- trace-show last                                      one run as a tree of spans: model calls, tools, times
//   dotnet run -- usage                                                runs, model calls, tokens and cost per tenant
//   dotnet run -- health                                               four health numbers now, against the window before
//   dotnet run -- sample                                               draft evaluation cases from real runs
//   dotnet run -- team-resume RUN_ID yes                               carry on with a plan that stopped at an approval
//   dotnet run -- mcp-tools acme                                       start the ticket MCP server and show which of its tools we admit
//   (dotnet run -- mcp-serve ../../samples acme                        is the MCP server itself; the program starts it for you)
string Env(string name, string fallback) =>
    Environment.GetEnvironmentVariable(name) is { Length: > 0 } v ? v : fallback;

// The MCP server mode comes first: its standard output must carry nothing but protocol messages.
if (args is ["mcp-serve", var serveSamples, var serveTenant]) return await TicketServer.RunAsync(serveSamples, serveTenant);

string samples = Env("SEARCH_SAMPLES", "../../samples");
int chunkChars = int.Parse(Env("SEARCH_CHUNK_CHARS", "600"));
int overlapChars = int.Parse(Env("SEARCH_OVERLAP_CHARS", "100"));
int topK = int.Parse(Env("SEARCH_TOP_K", "3"));
var settings = new Settings(
    Candidates: int.Parse(Env("ANSWER_CANDIDATES", "8")),
    MinScore: double.Parse(Env("ANSWER_MIN_SCORE", "0.55"), CultureInfo.InvariantCulture),
    Window: double.Parse(Env("ANSWER_WINDOW", "0.12"), CultureInfo.InvariantCulture),
    MaxPieces: int.Parse(Env("ANSWER_MAX_PIECES", "4")),
    BudgetTokens: int.Parse(Env("ANSWER_BUDGET_TOKENS", "3000")),
    HistoryTurns: int.Parse(Env("ANSWER_HISTORY_TURNS", "6")));
var agentSettings = new AgentSettings(
    MaxSteps: int.Parse(Env("AGENT_MAX_STEPS", "6")),
    MaxRepeats: int.Parse(Env("AGENT_MAX_REPEATS", "2")),
    MaxObservationChars: int.Parse(Env("AGENT_MAX_OBSERVATION_CHARS", "1500")));
int maxPlanSteps = int.Parse(Env("TEAM_MAX_PLAN_STEPS", "4"));
string ticketsSource = Env("TICKETS_SOURCE", "mcp");
string mcpServerCommand = Env("MCP_SERVER_COMMAND", "");
var mcpPolicy = McpPolicy.Of(Env("MCP_ALLOW", "lookup_ticket,create_ticket"), Env("MCP_READ_ONLY", "lookup_ticket"),
    int.Parse(Env("MCP_MAX_DESCRIPTION_CHARS", "300")));
int mcpTimeoutMs = int.Parse(Env("MCP_TIMEOUT_MS", "10000"));
// Harness: the budget of one run (a resumed run gets a new one), and retries of failed model calls.
int budgetCalls = int.Parse(Env("HARNESS_MAX_CALLS", "30"));
long budgetChars = long.Parse(Env("HARNESS_MAX_CHARS", "60000"));
long budgetMillis = long.Parse(Env("HARNESS_MAX_MILLIS", "180000"));
var retryPolicy = new RetryPolicy(int.Parse(Env("HARNESS_RETRY_ATTEMPTS", "3")), long.Parse(Env("HARNESS_RETRY_BASE_MS", "500")),
    long.Parse(Env("HARNESS_RETRY_CAP_MS", "4000")));
string approveMode = Env("AGENT_APPROVE", "ask");
string runsDir = Env("AGENT_RUNS_DIR", "../../runs");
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

// Shows what the flow decided before any model call: the gate, the budget, and the last message of the prompt.
void PrintPlan(string question, AnswerFlow.Prepared p)
{
    Console.WriteLine($"Question: {question}");
    if (p.SearchText != question)
        Console.WriteLine($"Search text: {p.SearchText}   (a short follow-up, so the earlier question is added)");
    Console.WriteLine("Candidates and the gate:");
    int label = 1;
    foreach (Decision d in p.Decisions)
    {
        Chunk c = d.Hit.Chunk;
        string mark = d.Kept ? $"S{label++}" : "--";
        string score = d.Hit.Score.ToString("0.000", CultureInfo.InvariantCulture);
        Console.WriteLine($"  {mark,-3} {(d.Kept ? "kept" : "dropped"),-7} {c.Source}#{c.Index}  [{c.Product}]  {c.Title}  (score {score}){(d.Kept ? "" : "  <- " + d.Reason)}");
    }
    if (p.Packed is null)
    {
        Console.WriteLine($"Nothing passed the gate, so 'ask' would answer \"{AnswerFlow.NotFoundText}\" and not call the model.");
        return;
    }
    Console.WriteLine();
    Console.Write(PlanReport.Render(p.Packed));
    Console.WriteLine();
    Console.WriteLine("The last message that would be sent:");
    foreach (string line in p.Packed.Messages[^1].Text.Split('\n')) Console.WriteLine("    " + line.TrimEnd());
}

void PrintAnswer(AnswerFlow.Answer a)
{
    Console.WriteLine(a.Text);
    Console.WriteLine($"  [{a.Status.ToString().ToUpperInvariant()}]");
    if (a.Cited.Count > 0)
    {
        Console.WriteLine("  Sources cited:");
        foreach (AnswerFlow.Source s in a.Cited)
        {
            Chunk c = s.Hit.Chunk;
            Console.WriteLine($"    {s.Label}  {c.Source}#{c.Index}  [{c.Product}]  {c.Title}  (score {s.Hit.Score.ToString("0.000", CultureInfo.InvariantCulture)})");
        }
    }
    if (a.Status == AnswerFlow.Status.Uncited)
        Console.WriteLine("  Warning: no valid source is cited. Do not show this to a customer as it is.");
    if (a.Notes.Count > 0)
    {
        Console.WriteLine("  Notes:");
        foreach (string n in a.Notes) Console.WriteLine($"    - {n}");
    }
}

// ask = a question on the console, yes = approve everything, no = deny everything, wait = save and stop.
IApprover MakeApprover() => approveMode switch
{
    "yes" => FuncApprover.Always,
    "no" => FuncApprover.Never,
    "wait" => FuncApprover.Later,
    _ => new FuncApprover((tool, toolArgs) =>
    {
        Console.Write($"  Approve {tool} {{{string.Join(", ", toolArgs.Select(kv => kv.Key + "=" + kv.Value))}}}?  [y]es / [n]o / [l]ater: ");
        string line = (Console.ReadLine() ?? "").Trim().ToLowerInvariant();
        return line.StartsWith('y') ? ApprovalDecision.Approve : line.StartsWith('l') ? ApprovalDecision.Wait : ApprovalDecision.Deny;
    }),
};

void PrintSteps(AgentResult r)
{
    foreach (StepRecord st in r.Steps)
    {
        string what = st.Kind switch
        {
            "tool" => $"tool     {st.Tool} {{{string.Join(", ", st.Args.Select(kv => kv.Key + "=" + kv.Value))}}}",
            "denied" => $"denied   {st.Tool}",
            "pending" => $"waiting  {st.Tool}",
            "unknown" => $"unknown  {st.Tool}",
            "invalid" => "invalid  (the reply was not a valid action)",
            _ => "final",
        };
        Console.WriteLine($"  step {st.N}  {what}");
        if (st.Observation.Length > 0 && st.Kind != "final")
            Console.WriteLine("          -> " + st.Observation.Replace("\n", "\n             "));
    }
}

void PrintRun(AgentResult r, string runId)
{
    PrintSteps(r);
    Console.WriteLine();
    Console.WriteLine(r.Text);
    Console.WriteLine($"  [{r.Status.ToString().ToUpperInvariant()}]  run id: {runId}");
    if (r.Status == AgentStatus.Waiting) Console.WriteLine($"  To continue:  resume {runId} yes   (or no)");
}

void PrintTeam(TeamResult r, string runId)
{
    Console.WriteLine($"Route: {r.Route}");
    if (r.Plan is not null)
    {
        int i = 1;
        foreach (PlanStep s in r.Plan.Steps) Console.WriteLine($"  plan {i++}  {s.Specialist}: {s.Task}");
    }
    foreach (TeamOutcome o in r.Outcomes)
    {
        Console.WriteLine($"-- {o.Specialist}  (run {o.RunId}, {Team.StatusName(o.Result.Status)})");
        PrintSteps(o.Result);
    }
    Console.WriteLine();
    Console.WriteLine(r.Text);
    Console.WriteLine($"  [{r.Status.ToString().ToUpperInvariant()}]  run id: {runId}");
    if (r.Status == TeamStatus.Stopped && r.Plan is not null) Console.WriteLine($"  To continue the plan:  team-resume {runId} yes   (or no)");
}

// These commands only read files. They need no model and no database, so they come first.
ObsSettings obs = ObsSettings.From(Environment.GetEnvironmentVariable);
GuardSettings guardSettings = GuardSettings.From(Environment.GetEnvironmentVariable);
CostSettings costSettings = CostSettings.From(Environment.GetEnvironmentVariable);
TenantLimits tenantLimits = TenantLimits.From(Environment.GetEnvironmentVariable);
var tenantGate = new TenantGate(tenantLimits);
if (OfflineCommands.Run(args, runsDir, obs, guardSettings, tenantLimits, Console.Out)) return 0;

// Chapter 19: the commands of a release. They read files and settings only.
if (args is ["version"])
{
    Console.Write(ReleaseCheck.Version(Environment.GetEnvironmentVariable("APP_VERSION"), Environment.GetEnvironmentVariable("APP_COMMIT")));
    return 0;
}
if (args is ["config-check"])
{
    var shown = new Dictionary<string, string?>();
    foreach (string name in new[] { "SEARCH_ENDPOINT", "SEARCH_DB", "OPENAI_API_KEY" })
        shown[name] = Environment.GetEnvironmentVariable(name);
    string report = ReleaseCheck.ConfigCheck(Environment.GetEnvironmentVariable, shown);
    Console.Write(report);
    return report.EndsWith("RESULT: ok\n") ? 0 : 1;
}
// Chapter 21: the whole product on one page, and its production checklist.
if (args is ["tour"])
{
    Console.Write(Tour.Render());
    return 0;
}
if (args is ["launch-check"])
{
    string launch = LaunchCheck.Render(LaunchCheck.Items(Environment.GetEnvironmentVariable));
    Console.Write(launch);
    return launch.Contains("VERDICT: NOT READY") ? 1 : 0;
}
if (args is ["release-check", var oldReport, var newReport])
    return ReleaseCheck.Run(oldReport, newReport, ReleaseSettings.From(Environment.GetEnvironmentVariable), Console.Out);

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

AnswerFlow NewFlow()
{
    IChat chat = new ChatClientAdapter(openAi.GetChatClient(Env("SEARCH_CHAT_MODEL", "gemma3:4b")).AsIChatClient());
    return new AnswerFlow(embedder, store, store, chat, Loaders.System(samples), settings);
}

AgentLoop NewAgent()
{
    AnswerFlow flow = NewFlow();
    var book = TicketBook.Load(Path.Combine(samples, "tickets.json"));
    var toolbox = new ToolBox([Tools.AskKb(flow), Tools.LookupTicket(book), Tools.CreateTicket(book)]);
    IChat chat = new ChatClientAdapter(openAi.GetChatClient(Env("SEARCH_CHAT_MODEL", "gemma3:4b")).AsIChatClient());
    return new AgentLoop(chat, toolbox, MakeApprover(), new FileCheckpoints(runsDir), agentSettings,
        File.ReadAllText(Path.Combine(samples, "agent-system.txt")));
}

/// <summary>The ticket tools, built in the program (the way chapters 11 and 12 did it).</summary>
List<ITool> LocalTicketTools()
{
    var book = TicketBook.Load(Path.Combine(samples, "tickets.json"));
    return [Tools.LookupTicket(book), Tools.CreateTicket(book)];
}

/// <summary>
/// Starts the ticket MCP server for one tenant as a child process. With no command given, the program starts itself in
/// "mcp-serve" mode. A different command can run any MCP server that speaks stdio.
/// </summary>
McpClient StartServer(string tenant)
{
    string[] command = mcpServerCommand.Length > 0
        ? mcpServerCommand.Split(' ', StringSplitOptions.RemoveEmptyEntries)
        : [Environment.ProcessPath!, .. SelfArguments(), "mcp-serve", Path.GetFullPath(samples), tenant];
    return new McpClient(new StdioTransport(command), mcpTimeoutMs);
}

// "dotnet run" starts dotnet, which needs the program's dll as its first argument. A published executable needs none.
string[] SelfArguments() =>
    Path.GetFileNameWithoutExtension(Environment.ProcessPath) == "dotnet" ? [System.Reflection.Assembly.GetEntryAssembly()!.Location] : [];

ChatCache? NewCache() => costSettings.Cache
    ? new ChatCache(costSettings.MaxEntries, costSettings.TtlSeconds * 1000, NowMs, Path.Combine(runsDir, ChatCache.File)) : null;

long NowMs() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

Team NewTeam(List<ITool> ticketTools, Tracer tracer, RunGuard guard, string tenant, ChatCache? cache, IApprover? approver = null, ITeamStates? teamStates = null)
{
    AnswerFlow flow = NewFlow();
    // Two specialists with their own tools: kb can only read the knowledge base, tickets gets its tools from the caller.
    var kb = new Specialist("kb", "Answers questions about how the product works, from the knowledge base.",
        new ToolBox(GuardedTool.WrapAll(TracedTool.WrapAll([Tools.AskKb(flow)], tracer), guard)));
    var tickets = new Specialist("tickets", "Looks up the customer's tickets and opens new ones.",
        new ToolBox(GuardedTool.WrapAll(TracedTool.WrapAll(ticketTools, tracer), guard)));
    var prompts = new Prompts(
        File.ReadAllText(Path.Combine(samples, "router.txt")),
        File.ReadAllText(Path.Combine(samples, "planner.txt")),
        File.ReadAllText(Path.Combine(samples, "writer.txt")),
        File.ReadAllText(Path.Combine(samples, "specialist-system.txt")));
    // Every run gets its own budget. The retry is outside the budget, so every retry is a counted call. The trace sits
    // between them: every attempt is a span, and a budget stop is seen too.
    // From the inside out: the model, its budget (ONE budget for both models of a cascade), the trace, the retry; then, if set,
    // the cascade to a larger model, the answer cache, and the guard. The cache is never used in an evaluation.
    var budget = new RunBudget(budgetCalls, budgetChars, budgetMillis);
    IChat Tier(string model) => new RetryingChat(
        new TracedChat(new BudgetedChat(new ChatClientAdapter(openAi.GetChatClient(model).AsIChatClient()), budget), tracer), retryPolicy);
    IChat inner = Tier(Env("SEARCH_CHAT_MODEL", "gemma3:4b"));
    if (costSettings.Cascade) inner = new CascadeChat(inner, Tier(costSettings.LargeModel), tracer);
    if (cache is not null) inner = new CachedChat(inner, cache, tenant, tracer);
    IChat chat = new GuardedChat(inner, guard);
    return new Team(chat, [kb, tickets], approver ?? MakeApprover(), new FileCheckpoints(runsDir), agentSettings,
        new TeamSettings(maxPlanSteps), prompts, teamStates ?? new FileTeamStates(runsDir));
}

// Chapter 20: may this tenant run now? A refusal is a short trace with the status LIMITED, so the bill shows it.
bool AllowRun(string tenant, string runId, string question)
{
    long now = NowMs();
    TenantGate.Verdict v = tenantGate.Check(tenant, TraceStore.ReadAll(Path.Combine(runsDir, TraceStore.Traces)), now);
    if (v.Allowed) return true;
    TraceStore.Append(Path.Combine(runsDir, TraceStore.Traces), new Trace(runId, tenant, question, v.Kind, "LIMITED", now, now,
        [new Span(0, -1, "limit", v.Kind, now, now, "ok", new Dictionary<string, string> { ["reason"] = v.Message })]));
    Console.WriteLine("limited: " + v.Message);
    return false;
}

// A finished real run: save its trace and say where to look at it.
void SaveTrace(Trace finishedTrace)
{
    TraceStore.Append(Path.Combine(runsDir, TraceStore.Traces), finishedTrace);
    Console.WriteLine($"  trace: {finishedTrace.Id}  ({finishedTrace.Spans.Count} spans, {finishedTrace.Millis} ms)   see it:  trace-show {finishedTrace.Id}");
}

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
else if (args.Length >= 4 && (args[0] == "ask" || args[0] == "plan"))
{
    string tenant2 = args[1], conversation = args[2], question = string.Join(' ', args.Skip(3));
    AnswerFlow flow = NewFlow();
    if (args[0] == "plan") PrintPlan(question, await flow.PrepareAsync(tenant2, conversation, question));
    else PrintAnswer(await flow.AskAsync(tenant2, conversation, question));
}
else if (args is ["check"])
{
    List<CheckQuestion> questions = Checks.Parse(File.ReadAllText(Path.Combine(samples, "questions.txt")));
    AnswerFlow flow = NewFlow();
    string run = $"check-{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}";
    int passed = 0, n = 1;
    foreach (CheckQuestion q in questions)
    {
        AnswerFlow.Answer a = await flow.AskAsync(q.Tenant, $"{run}-{n++}", q.Text);
        bool ok = Checks.Passed(q, a);
        if (ok) passed++;
        string got = a.Cited.Count == 0 ? a.Status.ToString()
            : $"{a.Status} from [{string.Join(", ", a.Cited.Select(s => s.Hit.Chunk.Source).Distinct())}]";
        Console.WriteLine($"  {(ok ? "PASS" : "FAIL"),-4} {q.Tenant,-7} {q.Text}");
        Console.WriteLine($"        expected {(q.ExpectsNotFound ? "notfound" : "answer from [" + string.Join(", ", q.ExpectedFiles) + "]")}, got {got}");
    }
    Console.WriteLine($"{passed} of {questions.Count} checks passed.");
}
else if (args.Length >= 3 && args[0] == "agent")
{
    string agentQuestion = string.Join(' ', args.Skip(2));
    string runId = $"run-{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}";
    Console.WriteLine($"Run {runId} for {args[1]} (approval mode: {approveMode})");
    PrintRun(await NewAgent().RunAsync(args[1], runId, agentQuestion), runId);
}
else if (args.Length >= 3 && args[0] == "team")
{
    string teamQuestion = string.Join(' ', args.Skip(2));
    string runId = $"run-{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}";
    var tracer = new Tracer(runId, NowMs);
    if (!AllowRun(args[1], runId, teamQuestion)) return 3;
    // The ticket tools come from an MCP server (a child process for this tenant), or from the program itself.
    using McpClient? mcp = ticketsSource == "mcp" ? StartServer(args[1]) : null;
    List<ITool> ticketTools = mcp is null
        ? LocalTicketTools()
        : (await McpTools.ConnectAsync(mcp, mcpPolicy, new HashSet<string> { "ask_kb" })).Tools.ToList();
    Console.WriteLine($"Run {runId} for {args[1]} (approval mode: {approveMode}, tickets from {ticketsSource})");
    PrintTeam(await Traced.RunAsync(tracer, args[1], teamQuestion, () => NewTeam(ticketTools, tracer, new RunGuard(guardSettings, args[1], tracer), args[1], NewCache()).AnswerAsync(args[1], runId, teamQuestion), SaveTrace), runId);
}
else if (args is ["team-resume", var resumeTeamId, var resumeTeamAnswer])
{
    TeamState saved = new FileTeamStates(runsDir).Load(resumeTeamId) ?? throw new ArgumentException($"no saved team run with id {resumeTeamId}");
    if (!AllowRun(saved.Tenant, $"{resumeTeamId}-limited-{NowMs()}", "(resumed)")) return 3;
    using McpClient? mcp = ticketsSource == "mcp" ? StartServer(saved.Tenant) : null;
    List<ITool> ticketTools = mcp is null
        ? LocalTicketTools()
        : (await McpTools.ConnectAsync(mcp, mcpPolicy, new HashSet<string> { "ask_kb" })).Tools.ToList();
    bool? answer = resumeTeamAnswer == "yes" ? true : resumeTeamAnswer == "no" ? false : null;
    // A resumed run is a new trace, because it is new work.
    var tracer = new Tracer($"{resumeTeamId}-resume-{NowMs()}", NowMs);
    PrintTeam(await Traced.RunAsync(tracer, saved.Tenant, "(resumed)", () => NewTeam(ticketTools, tracer, new RunGuard(guardSettings, saved.Tenant, tracer), saved.Tenant, NewCache()).ResumeAsync(resumeTeamId, answer), SaveTrace), resumeTeamId);
}
else if (args.Length is 2 or 3 && args[0] == "eval")
{
    string evalFile = args[1];
    // Evaluation never changes anything: every change needs a yes, and the answer here is always no.
    List<EvalCase> cases = EvalParser.Parse(File.ReadAllText(evalFile));
    IJudge? judge = Env("EVAL_JUDGE", "off") == "on"
        ? new ModelJudge(new ChatClientAdapter(openAi.GetChatClient(Env("SEARCH_CHAT_MODEL", "gemma3:4b")).AsIChatClient()))
        : null;
    async Task<Observed> RunCase(EvalCase c)
    {
        using McpClient? mcp = ticketsSource == "mcp" ? StartServer(c.Tenant) : null;
        List<ITool> ticketTools = mcp is null
            ? LocalTicketTools()
            : (await McpTools.ConnectAsync(mcp, mcpPolicy, new HashSet<string> { "ask_kb" })).Tools.ToList();
        string id = $"eval-{c.Id}-{NowMs()}";
        var tracer = new Tracer(id, NowMs);
        // Evaluation traces go to their own file, so that they never count as real traffic.
        return TeamObserver.Observe(await Traced.RunAsync(tracer, c.Tenant, c.Question,
            () => NewTeam(ticketTools, tracer, new RunGuard(guardSettings, c.Tenant, tracer), c.Tenant, null, FuncApprover.Never, new InMemoryTeamStates()).AnswerAsync(c.Tenant, id, c.Question),
            finished => TraceStore.Append(Path.Combine(runsDir, TraceStore.EvalTraces), finished)));
    }
    EvalReport report = await EvalRunner.RunAsync($"eval-{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}", cases, RunCase, judge);
    foreach (EvalResult r in report.Results)
    {
        Console.WriteLine((r.Passed ? "PASS  " : "FAIL  ") + r.Id);
        foreach (string f in r.Failures) Console.WriteLine("        " + f);
    }
    Console.WriteLine($"\n{report.Passed} of {report.Total} passed ({report.PassRate * 100:0}%)");
    foreach (var (tag, c) in report.ByTag()) Console.WriteLine($"  {tag}: {c.Passed} of {c.Total}");
    string outFile = args.Length == 3 ? args[2] : Path.Combine(runsDir, report.Name + ".json");
    Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outFile))!);
    File.WriteAllText(outFile, report.ToJson());
    Console.WriteLine($"Report saved to {outFile}");
}
else if (args is ["mcp-tools", var mcpTenant])
{
    using McpClient mcp = StartServer(mcpTenant);
    foreach (ToolAdmission.Decision d in (await McpTools.ConnectAsync(mcp, mcpPolicy, new HashSet<string> { "ask_kb" })).Decisions)
    {
        Console.WriteLine((d.Admitted ? "admitted  " : "rejected  ") + d.Name
            + (d.Admitted ? $"({string.Join(", ", d.Params)})  approval: {(d.NeedsApproval ? "needed" : "not needed")}  {d.Description}" : $"  ({d.Reason})"));
    }
}
else if (args is ["resume", var resumeId, var resumeAnswer])
{
    bool? answer = resumeAnswer == "yes" ? true : resumeAnswer == "no" ? false : null;
    PrintRun(await NewAgent().ResumeAsync(resumeId, answer), resumeId);
}
else
{
    Console.Error.WriteLine("Usage: chunks <file> | init | ingest <tenant> | search <tenant> [product=NAME] <question> | plan <tenant> <conversation> <question> | ask <tenant> <conversation> <question> | check | agent <tenant> <question> | team <tenant> <question> | team-resume <runId> yes|no | eval <cases.jsonl> [out.json] | eval-compare <base.json> <new.json> | mcp-tools <tenant> | resume <runId> yes|no | traces [n] | trace-show <id|last> | usage | health | sample [out.jsonl] | guard-report | redteam <file.jsonl> | cost-report | cache-clear | release-check <old.json> <new.json> | config-check | version | tenant-bill [YYYY-MM-DD] | launch-check | tour");
    return 1;
}
return 0;
