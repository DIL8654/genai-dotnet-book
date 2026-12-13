# Chapter 21: Launch Desk

**Goal:** join the whole product and check that it is ready. Two new read-only commands: `tour` prints every command of the book with what it needs, and `launch-check` reads the settings, checks seven rules of thumb and ends with one verdict (`NOT READY`, `READY WITH GAPS` or `READY`). **You write the verdict.** Everything from chapters 1 to 20 is unchanged and still works.

**Time:** about 90 minutes. **Book section:** chapter 21, sections 21.9 to 21.14.

## What the code does

```text
tour           prints a table: chapter, command, what it needs (nothing, database, model, both), what it shows
launch-check   reads settings -> 7 items -> one line each -> VERDICT
               must   : guard blocks | tenants listed | release gate strict
               should : enough eval cases | daily budget | answer cache | prices known
               a setting that cannot be read -> one failed "settings load" item with its error message
               exit code 1 only when the verdict is NOT READY
```

| File | What it really does |
| --- | --- |
| `LaunchItem` / `LaunchCheck` (Java), `Launch.cs` (.NET) | The items, the verdict and the report text. **The verdict is the lab's gap in `start/`: it says `READY` for everything.** |
| `Tour` | A fixed table of the commands. It does not run anything. |
| the hook in the main program | `tour` and `launch-check` are handled before the database or model are touched. |
| everything else | Chapters 7 to 20, unchanged. Ch20's `TokenBucket` is solved in `start/`. |

Honest limits.
- The launch check reads **settings only**. It cannot know about backups, on-call, or whether the evaluation cases are good. The human list at the end of this README covers those.
- Seven items is a starting list. Add your own (lab step 7).
- The `.NET` code is a port that the author has not compiled.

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
   cd ch21-launch-desk/final/AgentDesk
   ```

2. **The tour. No model, no database.**

   ```bash
   dotnet run -- tour
   ```

   Expected: a header and 13 lines, from `7 chunks nothing a document cut into pieces` to `21 launch-check nothing the production checklist`.

3. **The launch check with the settings untouched.**

   ```bash
   dotnet run -- launch-check
   ```

   Expected:

   ```text
   ok    must   guard blocks
   ok    must   tenants listed
   ok    must   release gate strict
   ok    should enough eval cases
   gap   should daily budget         set TENANT_DAILY_TOKENS or TENANT_DAILY_TOKENS_OVERRIDES
   gap   should answer cache         set COST_CACHE=on
   gap   should prices known         set OBS_PRICE_IN_PER_1K and OBS_PRICE_OUT_PER_1K
   VERDICT: READY WITH GAPS: 3 to improve
   ```

   The exit code is 0.

4. **Close the gaps.**

   ```bash
   TENANT_DAILY_TOKENS=100000 COST_CACHE=on OBS_PRICE_IN_PER_1K=0.5 OBS_PRICE_OUT_PER_1K=1.5 dotnet run -- launch-check
   ```

   Expected: seven `ok` lines and `VERDICT: READY`.

5. **Break a must.**

   ```bash
   GUARD_MODE=warn RELEASE_MAX_REGRESSIONS=2 dotnet run -- launch-check
   ```

   Expected: `FAIL  must   guard blocks` and `FAIL  must   release gate strict` with advice, and `VERDICT: NOT READY: 2 must-fix`. The exit code is 1 (`echo $?` on macOS and Linux).

6. **Break a setting.**

   ```bash
   GUARD_MODE=loud dotnet run -- launch-check
   ```

   Expected: one line, `FAIL  must   settings load` with the message that says the guard mode must be block, warn or off, and `VERDICT: NOT READY: 1 must-fix`.

7. **Run the tests.**

   ```bash
   cd ../../tests/AgentDesk.Tests && dotnet test
   ```

   Expected: all pass, without PostgreSQL or Ollama running.

8. **Do the lab.** Open `start/AgentDesk/Launch.cs`. `verdict` says ready for everything. Write `LaunchCheck.Verdict` with the four rules in the comment above it.

   ```bash
   cd ../../tests/AgentDesk.Tests && dotnet test -p:Lab=start
   ```

   Expected: the verdict tests fail before your change, and all pass after it.

## The walkthrough: the whole product, in order

Run these from `final/`. Steps marked **(offline)** need nothing. Steps marked **(live)** need PostgreSQL and Ollama (see the setup above) and are the same commands as in the earlier chapters.

1. **(live)** `init`, then `ingest acme` and `ingest globex`: the knowledge base (chapters 7 to 9).
2. **(live)** `search acme What is the retention period of the Fjordline logs?`: the closest pieces (chapter 8).
3. **(live)** `ask acme demo What is the retention period of the Fjordline logs?`: a grounded answer with sources (chapter 10).
4. **(live)** `team acme Our logs seem to be missing. What should we check?`: the plan, the specialists, the tools (chapters 11 to 14).
5. **(offline)** `dotnet run -- trace-show last`: every step of that run, from the trace (chapter 16). Without a live run, use the sample traces.
6. **(offline)** `dotnet run -- tenant-bill 2026-12-11` with `AGENT_RUNS_DIR=../../samples/traces-tenant`: who used what (chapter 20).
7. **(offline)** `dotnet run -- release-check ../../samples/release/baseline.json ../../samples/release/candidate-good.json`: go or no-go (chapter 19).
8. **(offline)** `dotnet run -- launch-check`: the verdict (this chapter).

## The human launch list

The program cannot check these. Do them by hand, and write down who did each one and when.

- [ ] Backups of the database exist, and a restore was tried once.
- [ ] Someone is on call, and knows where the runbook is.
- [ ] The runbook has a page for: model down, database down, a tenant limited by mistake, a wrong answer reported by a customer.
- [ ] A rollback was tried once when nothing was on fire.
- [ ] The evaluation cases include at least ten real questions from real users.
- [ ] The provider's retirement dates for your model are in a calendar.
- [ ] The first launch step is shadow mode: the system answers, a person reads, nothing is sent.

## Check your work

- [ ] `tour` prints 13 lines
- [ ] `launch-check` prints seven items and `READY WITH GAPS: 3 to improve` with the settings untouched
- [ ] A warning guard or a loose release gate gives `NOT READY` and exit code 1
- [ ] A bad setting gives one failed item with its own message
- [ ] Tests pass for `start` (after your change) and for `final`
- [ ] You walked one question through the layers and read its trace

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
| `dotnet test` cannot find the project | Run it from `ch21-launch-desk/tests/AgentDesk.Tests`. |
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
| `VERDICT: NOT READY: N must-fix` | A must item failed. Read the `FAIL` lines: each one says which setting to change. |
| `VERDICT: READY WITH GAPS` | Only should items failed. Fine on a laptop. Close them before real customers. |
| `FAIL  must   settings load` | A setting has a wrong value. The message names it. |
| `launch-check` says `READY` but something is broken | It reads settings only. Use the human list above. |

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

Version `ch21-v0.1`. The C# code and the tests are ports of the Java ones and were reviewed by eye, but **not compiled** by the author. Expect small fixes. If `dotnet test` shows a compile error, send it to the author. If anything does not run, tell the author which step and what you saw.
