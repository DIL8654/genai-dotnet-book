# Chapter 16: Trace Desk

**Goal:** see what the team does. Every run leaves a trace: a tree of spans with times, tokens, tool names and status, and never the prompt, the answer or a tool result. Five commands read the traces and need no model and no database: `traces`, `trace-show`, `usage`, `health` and `sample`. You write the redactor that cleans every text before it is stored. The team, the harness, the tools and the evaluation do not change.

**Time:** about 120 minutes. **Book section:** chapter 16, sections 16.10 to 16.19.

## What the code does

```text
team "question"                       (also team-resume and eval)
   tracer = new Tracer(run id)
   chat = Retry( Traced( Budget( model ) ) )      each attempt is its own span
   tools = every tool of both specialists, wrapped      one span per call: name, cleaned args, result size
   run the team inside a root span ─► Trace  (question cleaned by Redactor, one line, cut to 200 chars)
   append one JSON line to <runs>/traces.jsonl         (eval: <runs>/eval-traces.jsonl)
   print:  trace: <id>  (N spans, M ms)

traces [n]         the last n runs, one line each (default 10)
trace-show <id|last>   the tree of one run (searches both files; a prefix of the id is enough)
usage              runs, bad runs, model calls, tool calls, tokens and cost per tenant
health             last N runs against the N before: bad runs, p95 time, model calls per run, model failures; ALERT lines
sample [out.jsonl] every bad run and 1 in N of the rest, as DRAFT evaluation cases (not tests yet)
```

The five readers start before the model, the database or the tool server, so they work on a laptop with nothing running.

| What a trace keeps | What it never keeps |
| --- | --- |
| run id, tenant, route, status, times | the prompt |
| per model call: tokens in and out (estimated), time, status | the answer |
| per tool call: name, cleaned arguments, size of the result | the result of a tool |
| the question, cleaned and cut | secrets, e-mail addresses, long numbers (the redactor) |

| File | What it really does |
| --- | --- |
| `Span.cs`, `Trace.cs` | **The data.** A span (id, parent, kind, name, start, end, status, small text attributes). A trace is the spans of one run, with counters worked out from them. `STOPPED` and `REFUSED` are not bad. |
| `Redactor.cs` | **The lab.** Replaces e-mail addresses, bearer tokens, labelled secrets, `sk-` keys and numbers with nine or more digits. **It is the lab's gap in `start/`.** |
| `Tracer.cs` | Keeps the stack of open spans. Cleans the question. Closes any span that was never ended, as an error. Also holds the chat wrapper, the tool wrapper and the root wrapper. |
| `TraceStore.cs` | Appends one JSON line per trace (a failed write only warns). Reads them back; a broken line is an error with the line number. `find` takes `last`, an id or a prefix. |
| `TraceRender.cs`, `TraceReports.cs`, `TraceReports.cs` | The tree text, the usage table, and the health check with its windows and alerts. |
| `Sampler.cs` | Picks the runs to review and writes them as draft lines of the evaluation file. A draft from a bad run holds only the question. |
| `OfflineCommands.cs` | The five readers, and the `obs.*` settings. A wrong id or a broken file gives one line `error: ...`. |
| `Program.cs` | Tracer wiring for `team`, `team-resume` and `eval`; the readers run first. |
| `samples/traces/traces.jsonl` | 100 **made-up** traces (50 healthy, then 50 degraded) to try the readers. They are not from a real model. |
| everything else | Chapters 7 to 15, unchanged. |

Known limit: the model calls inside the `ask_kb` tool are not traced as their own spans. Their time shows inside the `ask_kb` tool span, and their tokens are not counted.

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
   cd ch16-trace-desk/final/AgentDesk
   ```

2. **Try the readers on the sample traces. No model, no database.** Point the program at the sample folder.

   ```bash
   export AGENT_RUNS_DIR=../../samples/traces
   ```

   PowerShell: `$env:AGENT_RUNS_DIR="../../samples/traces"`

   Then:

   ```bash
   dotnet run -- usage
   ```

   Expected: a table with `acme` (70 runs), `globex` (30 runs) and a `TOTAL` of 100 runs.

   ```bash
   dotnet run -- health
   ```

   Expected: a table with the window before and now. Bad runs 0% then 12%, p95 time 11223 then 92355 ms, model calls per run 3.3 then 4.1, model failures 1% then 10%. Then three lines starting with `ALERT`: bad runs, slow runs, model call failures. Read it as a story: the model got slow, calls began to fail, retries hid it at first.

   ```bash
   dotnet run -- traces 3
   dotnet run -- trace-show last
   ```

   Expected: three lines (id, tenant, status, time), then a tree: a root span with model and tool spans under it, each with time, status and tokens or arguments.

   ```bash
   dotnet run -- sample
   ```

   Expected: `16 draft(s) written to ../samples/traces/sampled.jsonl (6 bad runs, 10 others).` Open the file. The first lines are comments: *these are not tests yet*. Delete `sampled.jsonl` afterwards if you do not want to keep it.

3. **Make real traces.** Unset the variable (`unset AGENT_RUNS_DIR`; PowerShell `Remove-Item Env:AGENT_RUNS_DIR`). Start the database and Ollama (see above), create the tables and the index if you have not (`init`, `ingest acme`, `ingest globex`; the same as chapter 15). Then:

   ```bash
   dotnet run -- team acme "What is the retention period of the Fjordline logs?"
   ```

   Expected: the answer as before, and one more line: `trace: <id>  (N spans, M ms)   see it:  trace-show <id>`. The file `../runs/traces.jsonl` now has one new line.

4. **Read it.** Use the id that was printed:

   ```bash
   dotnet run -- trace-show <id>
   ```

   Expected: the tree of this run. Look at which spans take the time, and at the tool arguments.

5. **See the redactor work.** Ask a question that holds an address and a secret, for example `... my e-mail is jane@example.com and my token: abc123def456`. Then search the file:

   ```bash
   grep -c "jane@example.com" ../runs/traces.jsonl
   ```

   Expected: `0`. (With the lab not done, in `start/`, the address is there. That is the lab.)

6. **Evaluation traces.** Run `eval ../samples/evals/helpdesk.jsonl`. Each case writes a trace to `../runs/eval-traces.jsonl`. Pick a case id and run `trace-show eval-<caseId>` (a prefix is enough) to see why a case failed. The health and usage numbers do not include these.

7. **See a clean error.** `dotnet run -- trace-show nope` should print one line `error: ...` with the newest ids, not a stack trace.

8. **Run the tests.**

   ```bash
   cd ../../tests/AgentDesk.Tests && dotnet test
   ```

   Expected: all pass in a few seconds, without PostgreSQL or Ollama running.

9. **Do the lab.** Open `start/AgentDesk/Redactor.cs`. `Redactor.Redact` returns its input unchanged, so nothing is cleaned. Write it with the five rules in the comment above it, in order (section 16.12 explains the edge cases: a comma after a secret stays; `T-1001`, `SSO-102` and `2026-12-13` stay; nine digits, not eight).

   ```bash
   cd ../../tests/AgentDesk.Tests && dotnet test -p:Lab=start
   ```

   Expected: 13 tests fail before your change (9 `RedactorTests`, 3 `TracerTests`, 1 `TracedToolTests`), and all pass after it.

## Check your work

- [ ] `usage`, `health`, `traces`, `trace-show` and `sample` work on the sample file with nothing else running
- [ ] `health` prints three alerts on the sample file
- [ ] `team` writes one trace line and prints its id
- [ ] `trace-show` prints the tree with times, tokens and tool arguments
- [ ] An e-mail address in a question is not in `traces.jsonl`
- [ ] A wrong id gives one error line
- [ ] Tests pass for `start` (after your change) and for `final`
- [ ] You can say what a trace keeps, what it never keeps, and who may read the file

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
| `dotnet test` cannot find the project | Run it from `ch16-trace-desk/tests/AgentDesk.Tests`. |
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
| `unknown key "..."` or `line N: ...` | The case file has a mistake on that line. Fix the key or the value. The reader is strict on purpose. |
| `this is not an evaluation report` | The file given to `eval-compare` is not a report made by `eval` (or the sample reports). |
| Many cases fail with a small model | Normal. Read each failure: a route that differs, a tool that was not called, a text that is missing. A small model is weaker at routing and at JSON. Try a larger `SEARCH_CHAT_MODEL`, or relax a case that is too strict. |
| A case fails with `error: ...` | The run broke (model not reachable, server did not start). The other cases still ran. Look at the text after `error:`. |
| `eval` is slow | Each case starts a server and makes several model calls. Run a smaller file with a few cases while you work. |
| The same case passes one time and fails the next | Noise. Models answer differently each time. See chapter 15, section 15.6. |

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

If you commit this folder, commit it under your own name and email. Do not add any tool or assistant as author, co-author or in the message. Do not commit the `runs/` folder: it holds saved runs and traces. Traces are cleaned, but treat the file as private anyway.

## Draft status

Version `ch16-v0.1`. The C# code and the tests are ports of the Java ones and were reviewed by eye, but **not compiled** by the author. Expect small fixes. If `dotnet test` shows a compile error, send it to the author. The tracing has not been run against a real model by the author yet. The sample traces are made up. If anything does not run, tell the author which step and what you saw.
