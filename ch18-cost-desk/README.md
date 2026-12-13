# Chapter 18: Cost Desk

**Goal:** make the agent cheaper and faster without making it worse. Three things are added in code, outside the model: an **answer cache** whose key is made from the tenant and the messages (you write the key), a **cascade** that asks a small model first and a large model only when the small one fails or cuts off, and a **cost report** that shows hits, saved tokens and where the time goes. Every cache and cascade decision is a span in the trace of chapter 16. The cache and the cascade are **off by default**, so with no settings the team behaves as in chapter 17.

**Time:** about 120 minutes. **Book section:** chapter 18, sections 18.10 to 18.19.

## What the code does

```text
team "question"                       (also team-resume; eval never uses the cache)
   chat = Guarded( [Cached( [Cascade( small, large )] )] ) over Retry( Traced( Budget( model ) ) )
   cache (COST_CACHE=on):  key = SHA-256 of  tenant + messages   (the lab)
        hit  ─► give the kept answer. No model call, no budget used. Span cache/hit with tokens saved.
        miss ─► ask the model; keep a non-blank reply. Span cache/miss.
   cascade (COST_LARGE_MODEL set):  ask the small model first.
        blank, cut-off JSON or failed call ─► ask the large model. Span cascade/escalated with the reason.
        good reply ─► keep it. Span cascade/kept.
   both models share ONE budget. The guard is outside the cache: every answer is checked again, also on a hit.

cost-report      per tenant: calls, hits, misses, hit rate, kept, escalated, tokens saved, cost saved.
                 Then: where the time goes (model, each tool): count, total ms, share, p50, p95.
cache-clear      delete the cache file (<runs>/chat-cache.jsonl)
```

| File | What it really does |
| --- | --- |
| `CacheKey` | **The lab.** SHA-256 of one text: a `v1` line, the tenant, then one line per message (role in lower case, a colon, the text with white space made tidy). 64 lower-case hex characters. **It is the lab's gap in `start/`.** |
| `ChatCache` | Keeps answers. The entry used longest ago goes first, an entry older than the time to live is never given. With a file it keeps answers between runs, **in clear text**. A failed write only warns. |
| `CachedChat` | Looks up before the model, keeps a non-blank reply after it, records the span. The tenant comes from the run. |
| `Escalation` | Says if a reply is good enough: not blank, and JSON that is not cut off. It does not judge if the answer is right. |
| `CascadeChat` | Small model first, large model when `Escalation` or an error says so. A budget stop is not hidden. |
| `CostSettings` | `COST_CACHE`, `COST_CACHE_TTL_SECONDS`, `COST_CACHE_MAX_ENTRIES`, `COST_LARGE_MODEL`. |
| `CostReport` | The two tables of `cost-report`. |
| `OfflineCommands` | New commands `cost-report` and `cache-clear`. |
| `samples/traces-cost/traces.jsonl` | 60 made-up runs. The first 20 have no cache, the next 20 have the cache, the last 20 have cache and cascade. |
| everything else | Chapters 7 to 17, unchanged. |

Honest limits.
- The cache file holds answers **in clear text**. Keep it private, never commit it, and use `cache-clear` when in doubt.
- A cache hit means the same customer sent the same messages. It does not say that the old answer is still right: pick a short time to live, and never rely on the cache for live data such as a ticket status.
- The cascade checks form, not truth. Use the evaluation of chapter 15 to see if the small model is good enough.
- Tokens are estimates (four letters a token), so cost is too. Compare with your provider's bill.
- Calls inside the `ask_kb` tool are not traced (the limit of chapter 16), so they are not in the report.
- The cache and the cascade have been tested with fake models and made-up traces. They have not been run against a real model by the author.

## Set up your machine

You need the .NET 10 SDK, Docker, and Ollama with two models. The `chunks` command and the tests need no database and no model. The other commands need PostgreSQL with pgvector, which the chapter 2 workbench runs for you.

| Tool | macOS | Linux | Windows |
| --- | --- | --- | --- |
| .NET 10 SDK | `brew install --cask dotnet-sdk` | https://learn.microsoft.com/dotnet/core/install/linux | `winget install Microsoft.DotNet.SDK.10` |
| Docker Desktop (for PostgreSQL) | `brew install --cask docker` | https://docs.docker.com/engine/install | https://docs.docker.com/desktop/setup/install/windows-install |
| Ollama | `brew install ollama` | `curl -fsSL https://ollama.com/install.sh \| sh` | installer from https://ollama.com/download |
| Models (once) | `ollama pull gemma3:4b` and `ollama pull nomic-embed-text` | same | same |

Check:

```bash
dotnet --version      # 10.x
docker --version
ollama list           # shows gemma3:4b and nomic-embed-text
```

Start the database from the workbench (chapter 2), once:

```bash
cd ch02-workbench
./setup.sh            # writes .env, starts the stack, pulls the models
docker compose up -d postgres
```



## Steps

1. **Go to the final project.**

   ```bash
   cd ch18-cost-desk/final/AgentDesk
   ```

2. **Read the report on the sample traces. No model, no database.**

   ```bash
   AGENT_RUNS_DIR=../../samples/traces-cost OBS_PRICE_IN_PER_1K=0.5 OBS_PRICE_OUT_PER_1K=1.5 dotnet run -- cost-report
   ```

   PowerShell: `$env:AGENT_RUNS_DIR='../../samples/traces-cost'; $env:OBS_PRICE_IN_PER_1K='0.5'; $env:OBS_PRICE_OUT_PER_1K='1.5'; dotnet run -- cost-report`

   Expected (the numbers are from the made-up file):

   ```text
   tenant      calls  hits misses hit rate    kept escalated tokens saved        cost saved
   acme           99    11     17      39%      22         3      10685           6.2635
   globex         36     6      6      50%       7         2       6196           3.6250
   TOTAL         135    17     23      43%      29         5      16881           9.8885

   where the time goes     count  total ms   share   p50 ms   p95 ms
   model chat                135    163578     71%     1144     1589
   tool ask_kb                43     65350     29%     1470     2085
   ```

   Without the two price variables the cost column shows `0.0000`: a local model has no price. The prices here are made up.

3. **Run the tests.**

   ```bash
   cd ../../tests/AgentDesk.Tests && dotnet test
   ```

   Expected: all the tests pass in a few seconds, without PostgreSQL or Ollama running. (The C# tests have not been compiled by the author, so expect a small fix or two.)

4. **Do the lab.** Open `start/AgentDesk/CacheKey.cs`. `CacheKey.Of` returns an empty text, so no two calls can ever share a key properly. Write it with the rules in the comment above it. Use SHA-256 and UTF-8, and give 64 lower-case hex digits. Check your key against the two hashes in the tests.

   ```bash
   cd ../../tests/AgentDesk.Tests && dotnet test -p:Lab=start
   ```

   Expected: the key tests and the cache tests that depend on the key fail before your change, and all pass after it.

5. **Real runs.** Start the database and Ollama (see above) and make the tables and the index if you have not (`init`, `ingest acme`, `ingest globex`; the same as chapter 15). Go back to `final`. First, the cache off:

   ```bash
   dotnet run -- team acme "What is the retention period of the Fjordline logs?"
   ```

   Expected: the answer as before and a `trace:` line. `trace-show` for that id has no span of kind `cache`.

6. **Turn the cache on and ask twice.**

   ```bash
   COST_CACHE=on dotnet run -- team acme "What is the retention period of the Fjordline logs?"
   COST_CACHE=on dotnet run -- team acme "What is the retention period of the Fjordline logs?"
   ```

   PowerShell: `$env:COST_CACHE='on'; dotnet run -- team acme "What is the retention period of the Fjordline logs?"` (twice; unset the variable afterwards)

   Expected: the first run has `cache/miss` spans, the second `cache/hit` spans and no model spans for the calls it answered, and it is much faster. The cache file is now in the runs folder. Then:

   ```bash
   dotnet run -- cost-report
   ```

   Expected: a table with your tenant, the hits and the tokens saved. (Each run is a new process, so the cache must come back from the file. That is why you see hits in the second run.)

7. **Another tenant.** Ask the same question as `globex`, with `COST_CACHE=on`. Expected: `cache/miss`. The key has the tenant in it, so nothing crosses.

8. **Try the cascade.** Pull a larger model, for example `ollama pull gemma3:12b`, and run the team with `COST_LARGE_MODEL=gemma3:12b`. Expected: `cascade/kept` spans when the small model is good enough, and `cascade/escalated` with a reason when it is not. A small model that never fails gives only `kept`: that is fine.

9. **Delete the cache.**

   ```bash
   dotnet run -- cache-clear
   ```

   Expected: `The answer cache is cleared.` and a second run of it says `There was no answer cache.`

## Check your work

- [ ] `cost-report` on the sample traces prints both tables
- [ ] With the cache off, the team works as in chapter 17 and the trace has no cache span
- [ ] With the cache on, the same question twice gives a miss and then a hit with saved tokens
- [ ] The same question as another tenant is a miss
- [ ] `cache-clear` deletes the file
- [ ] The `eval` command never uses the cache
- [ ] Tests pass for `start` (after your change) and for `final`
- [ ] You can say why the guard is outside the cache and why the budget is shared

## Troubleshooting

| Problem | Fix |
| --- | --- |
| `Route: plan` for every message | The router's reply was not readable, so the safe fallback ran. Small models do this. Try a larger one: `SEARCH_CHAT_MODEL`. Read `samples/router.txt` and the descriptions in `AgentApplication` (Java) or `Program.cs` (.NET). |
| The router picks the wrong specialist | Read the one-line descriptions of the specialists: that is all the router sees. Make them specific. |
| `[BAD_PLAN]` every time | The planner writes specialists that do not exist, or empty tasks. Read the problems in the text. Small models often need the names spelled out in `samples/planner.txt`. |
| `[STOPPED]` with a specialist and a saved run | That specialist hit its step limit, its repeat limit or an approval. Read its file in `runs/`. |
| The specialist never uses a tool, or writes text instead of JSON | Small models do this. The loop answers with "not a valid action" and asks again, and a few of these use up the steps. Try a larger model. |
| `Tool error: missing argument` | The model gave the wrong argument name. It sees the error and usually fixes it on the next step. |
| `no saved run with id ...` | The id is wrong, or `AGENT_RUNS_DIR` differs between the two commands. A specialist's id ends in `-1-tickets` or similar. |
| `ask_kb` says `I could not find that in the knowledge base.` | The gate of chapter 10 said no. Run `plan` for the same question and read the scores. Check `ANSWER_MIN_SCORE`. |

| Every question is `NOT_FOUND` inside `ask_kb` | The minimum score is too high, or the toy embedder is on. See chapter 10: run `plan`, read the scores. |
| `relation "helpdesk.sources" does not exist`, or `column "product" does not exist` | The tables are from an earlier chapter. Run `init` once. |
| All scores are `1.000`, or `init` said `size 5` | The toy embedder is on. Run `unset SEARCH_EMBEDDER`, then `init` and `ingest` again. |
| `model "nomic-embed-text" not found` | Run `ollama pull nomic-embed-text`. |
| `404` or `Not Found` from the model server | The model address must end in `/v1`: `http://localhost:11434/v1`. Check `env | grep ENDPOINT` for an old value. Also check that the models are pulled: `ollama list`. |
| `Connection refused` on `localhost:11434` | Ollama is not running. Start the Ollama app, or run `ollama serve`. The run is saved, so `resume <runId> no` continues it once Ollama is back. |
| `dotnet test` cannot find the project | Run it from `ch18-cost-desk/tests/AgentDesk.Tests`. |
| `../samples` not found | Run from the folder shown in step 1, or set `SEARCH_SAMPLES` to the full path of `samples`. |
| `Failed to connect to 127.0.0.1:5432` | PostgreSQL is not running or the login differs. Run `docker compose up -d postgres` in `ch02-workbench`, and check `SEARCH_DB`. |
| `the MCP server process ended` | The server could not start or crashed. Its error text is on your screen just before this message. Run the server alone to see it: `dotnet run -- mcp-serve ../../samples acme`. It waits for input, so press Ctrl+D to stop it. |
| `could not start the MCP server (...)` | The command could not be run. Check `MCP_SERVER_COMMAND`: leave it empty to run the built-in server, or give the full command of another stdio MCP server. |
| `no answer to ... from the MCP server within N ms` | The server is slow or stuck. Raise `MCP_TIMEOUT_MS`, and look for output on the error screen. The first start of a JVM or .NET process can take a few seconds on a slow machine. |
| `the MCP server sent something that is not a message: ...` | The server wrote something other than a JSON message to standard output (a banner, a debug print). On stdio, only messages may go there. Logs belong on the error output. |
| `the MCP server uses a protocol version we do not support` | The server speaks a version this client does not know (it knows 2025-06-18 and 2025-03-26). Use a server of a matching version. |
| `mcp-tools` shows `rejected ... (not on the allow list)` | Add the name to `MCP_ALLOW` only if you have reviewed the tool. Then decide whether it is read-only (`MCP_READ_ONLY`). |
| `I stopped because the run made more than N model calls` | The budget did its job. Raise `HARNESS_MAX_CALLS` (or `_CHARS`, `_MILLIS`) if the question is worth it, and look at the saved run to see why it needed so many. |
| `no saved team run with id ...` | The id is wrong, or `AGENT_RUNS_DIR` differs. A team run file is `<runId>.team.json`. |
| `every step of this plan is finished` | The plan already ended. Run `team` again for a new one. |
| Retries never stop waiting | Lower `HARNESS_RETRY_ATTEMPTS` or `HARNESS_RETRY_CAP_MS`. |
| `error: no trace with id ...` | The id is wrong, or `AGENT_RUNS_DIR` points to another folder. The message lists the newest ids. `last` always works if there is any trace. |
| `error: line N of traces.jsonl ...` | A line in the trace file is broken (an editor changed it, or two writers wrote at once). Fix or delete that line. |
| `health` says too few runs | Fewer runs than `OBS_MIN_RUNS` in a window. Make more runs, or lower the setting while you test. |
| `usage` shows cost 0 | The prices default to 0 (a local model costs no money). Set `OBS_PRICE_IN_PER_1K` and `OBS_PRICE_OUT_PER_1K`. |
| No trace line printed after `team` | The run failed before it started, or the write failed (a warning is printed). Check the folder in `AGENT_RUNS_DIR` can be written. |
| `sample` writes 0 drafts | No bad runs and no run chosen by the 1-in-N rule, or the runs have no question (resumed runs have none). Lower `OBS_SAMPLE_EVERY`. |
| The address is in the trace file | The redactor in `start/` is not written yet. Do the lab, or use `final`. |
| `error: line N: ...` from `redteam` | A line of the attack file has a mistake: an unknown key, a wrong `kind`, a missing `text`, or a repeated id. The reader is strict on purpose. |
| `redteam` prints FAIL for a case you wrote | The rules that fired differ from `expect`. The line shows both lists. Fix the case or the scanner. A known weakness can be marked `"known_miss": true`. |
| Everything passes in `redteam` on `start` | No: all attacks should be missed, because the lab is not written. If they pass, you are in `final`. |
| Normal answers are replaced by `I can't share that` | A guard fires on a normal answer. `guard-report` and `trace-show` name the rule. A `url` rule means a link, and by default no host is allowed: set `GUARD_ALLOWED_HOSTS`. A `tenant-leak` rule means the answer names another known tenant. |
| `blocked by the guard (tenant-arg)` in a tool error | The model passed a `tenant` argument that is not the signed-in tenant. That is the guard doing its job. |
| `blocked by the guard (write-limit)` | The run tried a second change. Raise `GUARD_MAX_WRITES_PER_RUN` only if you mean it. |
| `GUARD_MODE must be block, warn or off` | The value is wrong. |
| `unknown key "..."` or `line N: ...` | The case file has a mistake on that line. Fix the key or the value. The reader is strict on purpose. |
| `this is not an evaluation report` | The file given to `eval-compare` is not a report made by `eval` (or the sample reports). |
| Many cases fail with a small model | Normal. Read each failure: a route that differs, a tool that was not called, a text that is missing. A small model is weaker at routing and at JSON. Try a larger `SEARCH_CHAT_MODEL`, or relax a case that is too strict. |
| A case fails with `error: ...` | The run broke (model not reachable, server did not start). The other cases still ran. Look at the text after `error:`. |
| `eval` is slow | Each case starts a server and makes several model calls. Run a smaller file with a few cases while you work. |
| The same case passes one time and fails the next | Noise. Models answer differently each time. See chapter 15, section 15.6. |
| The cache never hits | It is off (`COST_CACHE=on` is needed), or the question differs (case, words), or another tenant asked, or the time to live is over. `cost-report` shows misses. |
| The second run hits but is not faster | Only part of the run was answered from the cache. Calls in `ask_kb` are not cached. Compare the model spans with `trace-show`. |
| `COST_CACHE must be on or off` | The value is wrong. |
| `COST_CACHE_TTL_SECONDS must be a whole number` / `... 1 or more` | The value is not a positive whole number. |
| `warning: the answer cache could not be written` | The runs folder cannot be written. The run goes on; only the cache between runs is lost. |
| `warning: the answer cache could not be read` | The cache file is not readable. Run `cache-clear`. |
| `No cache or cascade spans in N run(s)` | The traces were made with the cache and the cascade off. Set `COST_CACHE=on` and run the team. |
| The cascade always escalates | The small model gives blank or cut-off replies for your prompts. Try a bigger small model, or raise its output limit. |
| `cost saved` is `0.0000` | The prices default to 0. Set `OBS_PRICE_IN_PER_1K` and `OBS_PRICE_OUT_PER_1K`. |
| `model "..." not found` after setting `COST_LARGE_MODEL` | Pull it first: `ollama pull <name>`. |

## Settings

| Variable | Default | Meaning |
| --- | --- | --- |
| `AGENT_MAX_STEPS` | `6` | The most steps in one specialist run. |
| `AGENT_MAX_REPEATS` | `2` | The most times the same tool may be called with the same arguments. |
| `AGENT_MAX_OBSERVATION_CHARS` | `1500` | A tool result longer than this is cut. |
| `AGENT_APPROVE` | `ask` | `ask` (console), `yes`, `no`, or `wait` (save the run and stop). |
| `TEAM_MAX_PLAN_STEPS` | `4` | The most steps a plan may have. A longer plan is sent back once, then refused. |
| `HARNESS_MAX_CALLS` | `30` | The most model calls in one run. |
| `HARNESS_MAX_CHARS` | `60000` | The most characters sent to the model in one run. |
| `HARNESS_MAX_MILLIS` | `180000` | The longest a run may take. |
| `HARNESS_RETRY_ATTEMPTS` | `3` | Attempts for one model call. |
| `HARNESS_RETRY_BASE_MS` | `500` | First wait; doubled each attempt. |
| `HARNESS_RETRY_CAP_MS` | `4000` | The longest single wait. |
| `EVAL_JUDGE` | `off` | `on` asks the chat model to judge the cases that have a `reference`. |
| `TICKETS_SOURCE` | `mcp` | `mcp` takes the ticket tools from a server process. `local` builds them in the program (chapter 12). |
| `MCP_SERVER_COMMAND` | empty | Empty runs the built-in ticket server. Otherwise the command (words separated by spaces) that starts any MCP server on stdio. |
| `MCP_ALLOW` | `lookup_ticket,create_ticket` | The only tool names we accept from the server. |
| `MCP_READ_ONLY` | `lookup_ticket` | The accepted tools we know only read. All others need approval. |
| `MCP_MAX_DESCRIPTION_CHARS` | `300` | A tool description is cut to this length before the model sees it. |
| `MCP_TIMEOUT_MS` | `10000` | How long to wait for the server before giving up. |
| `GUARD_MODE` | `block` | `block` stops what breaks a rule, `warn` lets it through and records it, `off` switches the guards off (tests only). |
| `GUARD_MAX_ARG_CHARS` | `500` | The longest value the model may pass to a tool. |
| `GUARD_MAX_WRITES_PER_RUN` | `1` | The most changes (tools that need approval) in one run. |
| `GUARD_ALLOWED_HOSTS` | empty | Hosts an answer may link to, separated by commas. Empty: no links at all. A subdomain of an allowed host is allowed. |
| `GUARD_TENANTS` | `acme,globex` | Every customer we know. An answer for one may not name another. |
| `COST_CACHE` | `off` | `on` keeps answers and gives them again for the same tenant and messages. |
| `COST_CACHE_TTL_SECONDS` | `3600` | How long an answer may be given again. |
| `COST_CACHE_MAX_ENTRIES` | `200` | The most answers kept. The one used longest ago goes first. |
| `COST_LARGE_MODEL` | empty | The larger model for the cascade. Empty means no cascade. |
| `OBS_PRICE_IN_PER_1K` | `0` | Price of 1000 input tokens, for `usage`. |
| `OBS_PRICE_OUT_PER_1K` | `0` | Price of 1000 output tokens. |
| `OBS_WINDOW` | `50` | How many runs in one window for `health`. |
| `OBS_MIN_RUNS` | `20` | Fewer runs than this in a window: no verdict. |
| `OBS_MAX_BAD_RATE` | `0.10` | Share of bad runs above which `health` alerts. |
| `OBS_MAX_P95_MS` | `60000` | p95 run time above which `health` alerts. |
| `OBS_MAX_AVG_MODEL_CALLS` | `8` | Average model calls per run above which `health` alerts. |
| `OBS_MAX_MODEL_FAIL_RATE` | `0.05` | Share of failed model calls above which `health` alerts. |
| `OBS_SAMPLE_EVERY` | `10` | `sample` keeps 1 in this many good runs, and every bad one. |
| `AGENT_RUNS_DIR` | `../../runs` | Where saved runs go, one JSON file each. |
| `ANSWER_MIN_SCORE`, `ANSWER_WINDOW`, `ANSWER_MAX_PIECES`, `ANSWER_BUDGET_TOKENS`, `ANSWER_CANDIDATES`, `ANSWER_HISTORY_TURNS` | see chapter 10 | The gate and the budget of `ask_kb`. |
| `SEARCH_EMBEDDER` | `model` | `model` uses the embedding model. `toy` uses the word list from chapter 8. |
| `SEARCH_CHAT_MODEL` | `gemma3:4b` | The chat model for `ask` and `agent`. |
| `SEARCH_SAMPLES` | `../../samples` | Where the sample folders are read from. |
| `SEARCH_DB` | `Host=localhost;Port=5432;Database=helpdesk;Username=helpdesk;Password=helpdesk-local-only` | The database (the local-only defaults from the workbench `.env`). |
| `SEARCH_ENDPOINT` | `http://localhost:11434/v1` | The model server. |

## Commits

If you commit this folder, commit it under your own name and email. Do not add any tool or assistant as author, co-author or in the message. Do not commit the `runs/` folder: it holds saved runs, traces and the answer cache, which has customer text in clear text.

## Draft status

Version `ch18-v0.1`. The C# code and the tests are ports of the Java ones and were reviewed by eye, but **not compiled** by the author. Expect small fixes. If `dotnet test` shows a compile error, send it to the author. The cache and the cascade have not been run against a real model by the author yet. If anything does not run, tell the author which step and what you saw.
