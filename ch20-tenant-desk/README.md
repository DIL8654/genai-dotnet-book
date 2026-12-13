# Chapter 20: Tenant Desk

**Goal:** let many customers share one system fairly. A **token bucket** (you write it) limits how fast one tenant may start runs: a burst is fine, the average is held. A **gate** asks before every `team` run: first the tenant's **daily token budget** (added up from the traces on disk), then its **rate**. A refusal is a short trace with the status `LIMITED` and exit code 3. A new command, `tenant-bill`, shows for one day who used what. With the settings untouched there is no daily limit and the rate is generous (30 a minute, burst 5), so the team behaves as in chapter 19.

**Time:** about 90 minutes. **Book section:** chapter 20, sections 20.10 to 20.17.

## What the code does

```text
team <tenant> <question>      (and team-resume)
   gate.check(tenant):
      1. daily budget:  tokens of this tenant today (model spans in traces.jsonl)  >=  its limit ?  -> limited (budget)
      2. rate:          this tenant's token bucket has no token ?                  -> limited (rate), says how long to wait
   limited: print "limited: <message>", write a trace with status LIMITED, exit code 3. No model, database or tool is touched.
   allowed: run as in chapter 19.

tenant-bill [YYYY-MM-DD]      one line for each tenant for one day: runs, limited, tokens, share, limit, cost
```

| File | What it really does |
| --- | --- |
| `TokenBucket` | **The lab.** Holds up to a capacity of tokens, refills at a rate, takes one for each request. Starts full, never passes its capacity, ignores a clock that goes back. The clock is given by the caller. **It is the lab's gap in `start/`: `tryTake` says yes to everything.** |
| `TenantLimits` | `TENANT_RATE_PER_MINUTE` (30), `TENANT_BURST` (5), `TENANT_DAILY_TOKENS` (0 = no limit), `TENANT_DAILY_TOKENS_OVERRIDES` (`acme=200000,globex=50000`), `TENANT_ZONE` (UTC). |
| `TenantGate` | One bucket for each tenant (in memory) and the daily budget (from the traces). One tenant never changes the answer for another. |
| `TenantBill` | The table of `tenant-bill`. Runs that the limits stopped are counted apart. |
| `samples/traces-tenant/traces.jsonl` | 60 made-up runs of three tenants (`acme`, `globex`, `initech`) on 2026-12-11, plus 5 `LIMITED` runs. |
| everything else | Chapters 7 to 19, unchanged. |

Honest limits.
- The rate bucket lives **in memory**. Every command is a new process, so the bucket is forgotten between commands, and several copies of a service would each have their own. It shows its worth in one long-running process. The code and the tests are the same for a service; only the place of the counts changes (a shared store).
- The daily budget is read from the trace file. Two runs started at the same moment may both pass, and a run is counted only when it has ended.
- Tokens are estimates (four letters a token), so the budget and the cost are too.
- The gate has been tested with fake traces. It has not been run against a real model by the author.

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
   cd ch20-tenant-desk/final/AgentDesk
   ```

2. **The bill for the sample day. No model, no database.**

   ```bash
   AGENT_RUNS_DIR=../../samples/traces-tenant OBS_PRICE_IN_PER_1K=0.5 OBS_PRICE_OUT_PER_1K=1.5 TENANT_DAILY_TOKENS=6000 TENANT_DAILY_TOKENS_OVERRIDES=acme=20000 dotnet run -- tenant-bill 2026-12-11
   ```

   Expected:

   ```text
   tenant      runs  limited    tokens  share      limit      cost
   acme          36        0     67545    64%      20000   40.7405
   globex        12        3     20579    19%       6000   12.2115
   initech       12        2     17589    17%       6000   10.5795
   TOTAL         60        5    105713   100%              63.5315
   ```

   Look at the `limit` column and at `limited`. `acme` has a bigger limit by the override, and `globex` and `initech` have the general one. Without the two price variables the cost is `0.0000`.

3. **Another day.** Ask for a day with no runs:

   ```bash
   AGENT_RUNS_DIR=../../samples/traces-tenant TENANT_DAILY_TOKENS_OVERRIDES=acme=20000 dotnet run -- tenant-bill 2026-12-12
   ```

   Expected: only the `acme` line (it has a limit, so it shows) with `0` runs, and a `TOTAL` line.

4. **Run the tests.**

   ```bash
   cd ../../tests/AgentDesk.Tests && dotnet test
   ```

   Expected: all pass, without PostgreSQL or Ollama running. (The C# tests have not been compiled by the author, so expect a small fix or two.)

5. **Do the lab.** Open `start/AgentDesk/Tenant.cs`. `refill` does nothing and `tryTake` says yes to everything. Write `TokenBucket.Refill` and `TokenBucket.TryTake` with the four rules in the comment above them.

   ```bash
   cd ../../tests/AgentDesk.Tests && dotnet test -p:Lab=start
   ```

   Expected: the bucket tests and the gate tests that use the bucket fail before your change, and all pass after it.

6. **A real limit.** Start the database and Ollama (see above) and prepare the knowledge base if you have not (`init`, `ingest acme`, `ingest globex`; the same as chapter 15). Run once, normally:

   ```bash
   dotnet run -- team acme What is the retention period of the Fjordline logs?
   ```

   Then run it again with a tiny daily budget:

   ```bash
   TENANT_DAILY_TOKENS=1 dotnet run -- team acme What is the retention period of the Fjordline logs?
   ```

   Expected: `limited: tenant acme has used <N> of its 1 tokens today. Try again tomorrow, or ask for a bigger budget.` The exit code is 3. No model call is made.

7. **The other tenant still runs.** With the same `TENANT_DAILY_TOKENS=1`, run the question for `globex`. Expected: it runs, because `globex` has used no tokens today.

8. **See the refusal.** Run `dotnet run -- tenant-bill` (today) and then `dotnet run -- traces`. Expected: `acme` shows one `limited`, and a trace with the status `LIMITED` is in the list. `dotnet run -- health` does not count it as a bad run.

## Check your work

- [ ] `tenant-bill` on the sample traces prints one line for each tenant and a total
- [ ] A tenant over its daily budget is refused with a clear message and exit code 3
- [ ] The refusal is a `LIMITED` trace, and the bill counts it apart
- [ ] Another tenant is not affected by the refusal
- [ ] Tests pass for `start` (after your change) and for `final`
- [ ] You can say the difference between a rate limit and a quota, and where the counts of each live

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
| `dotnet test` cannot find the project | Run it from `ch20-tenant-desk/tests/AgentDesk.Tests`. |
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
| `RELEASE: NO-GO` for a candidate that looks fine | Read each `no-go:` line. A removed case is its own reason: the candidate file has fewer cases than the baseline. Make both reports from the same case file. |
| `error: this is not an evaluation report` | The file is not made by `eval`. Check the path and that it has a `results` list. |
| `config-check` says `FAIL  release ... from 0 to 1` | `RELEASE_MIN_PASS_RATE` and `RELEASE_MAX_DROP` are fractions: `0.8`, not `80`. |
| `./gradlew bootRun` prints build failure text after `NO-GO` | That is the build tool reporting the exit code of the program. The release decision is the `RELEASE:` line above it. |
| The container stops at once | `config-check` failed inside it. Run `docker run --rm ship-desk config-check` to read the lines. |
| `docker build` cannot find an image or a tag | The tag names in `deploy/Dockerfile` may have changed. Check the registry and change them. |
| The password in `compose.yml` is empty | Set `SEARCH_DB_PASSWORD` in your shell, or in a `.env` file that you do not commit. |
| `limited: tenant ... has used N of its M tokens today` | The daily budget is used up. Raise `TENANT_DAILY_TOKENS` (or the override), or wait for the next day of `TENANT_ZONE`. |
| `limited: tenant ... is sending too fast` | The bucket has no token. Wait the seconds that it says, or raise `TENANT_RATE_PER_MINUTE` and `TENANT_BURST`. |
| Every run is limited at once with no daily limit set | `TENANT_BURST` or `TENANT_RATE_PER_MINUTE` is very small. |
| `tenant-bill` shows nothing for a day I know has runs | The day is cut in `TENANT_ZONE` (default UTC). A run at 23:30 UTC is the next day in Oslo. |
| `tenant-bill takes a day like 2026-12-11` | Write the day as year-month-day. |
| `TENANT_DAILY_TOKENS_OVERRIDES must look like acme=200000,globex=50000` | Use `name=number`, separated by commas, with no other text. |
| `TENANT_ZONE must be a time zone` | Use a name like `Europe/Oslo` or `UTC`. |
| The rate limit never triggers | Each command is a new process and the bucket is in memory. See the honest limits above. |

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
| `TENANT_RATE_PER_MINUTE` | `30` | Average requests a minute that one tenant may start. |
| `TENANT_BURST` | `5` | How many at once, after being quiet (the bucket capacity). |
| `TENANT_DAILY_TOKENS` | `0` | Tokens a tenant may use in a day. `0` means no limit. |
| `TENANT_DAILY_TOKENS_OVERRIDES` | empty | Other daily limits for some tenants: `acme=200000,globex=50000`. |
| `TENANT_ZONE` | `UTC` | The time zone that says where a day starts. |
| `RELEASE_MAX_REGRESSIONS` | `0` | Cases that passed before and fail now: more than this is a no-go. |
| `RELEASE_MIN_PASS_RATE` | `0.80` | The lowest pass rate of the new version (0 to 1). |
| `RELEASE_MAX_DROP` | `0.05` | The biggest fall of the pass rate against the old version (0 to 1). |
| `RELEASE_MIN_CASES` | `10` | Fewer cases than this prove too little. |
| `APP_VERSION`, `APP_COMMIT` | `dev`, `unknown` | Set by the image build. Printed by `version`. |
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

If you commit this folder, commit it under your own name and email. Do not add any tool or assistant as author, co-author or in the message. Do not commit the `runs/` folder (saved runs, traces and the answer cache) or any file with a password.

## Draft status

Version `ch20-v0.1`. The C# code and the tests are ports of the Java ones and were reviewed by eye, but **not compiled** by the author. Expect small fixes. If `dotnet test` shows a compile error, send it to the author. The gate has not been run against a real model by the author yet. If anything does not run, tell the author which step and what you saw.
