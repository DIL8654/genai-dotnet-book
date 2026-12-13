# Chapter 19: Ship Desk

**Goal:** put the agent in front of customers safely. A **release gate** (you write it) takes the evaluation report of the version that runs now and the report of the new version, and says go or no-go with every reason. A command gives the exit codes a build server needs. A start check loads every group of settings and hides the secrets. A Dockerfile, an entry script, a compose file and a build-server file put it all in a container. The team, the guards, the cache and the reports do not change.

**Time:** about 90 minutes. **Book section:** chapter 19, sections 19.8 to 19.16.

## What the code does

```text
release-check <baseline.json> <candidate.json>
   read both evaluation reports (made by `eval`, chapter 15)
   print the comparison of chapter 15, then the gate:
      too few cases            ─┐
      cases removed             │  every rule that fails gives one line "no-go: ..."
      regressions               │  (the lab: ReleaseGate)
      pass rate under minimum   │
      fall of the pass rate    ─┘
   print RELEASE: GO  (exit code 0)  or  RELEASE: NO-GO (n reason(s))  (exit code 1)
   a file that cannot be read: one "error:" line, exit code 2

config-check     load observability, guard, cost and release settings: one line each, then the secrets of the environment, hidden.
                 Exit code 0 only when every group is ok.
version          print the build and the commit (APP_VERSION and APP_COMMIT, or dev and unknown)
```

| File | What it really does |
| --- | --- |
| `ReleaseGate` | **The lab.** Five rules, in a fixed order, with fixed words. Returns go and a list of reasons. **It is the lab's gap in `start/`: it says go for everything.** |
| `ReleaseSettings` | `RELEASE_MAX_REGRESSIONS` (0), `RELEASE_MIN_PASS_RATE` (0.80), `RELEASE_MAX_DROP` (0.05), `RELEASE_MIN_CASES` (10). |
| `ReleaseCheck` | The command, the exit codes, and the check of settings. |
| `deploy/Dockerfile`, `deploy/entrypoint.sh` | Build in one stage, run in a small one as a user that is not an administrator. The entry script runs `config-check` first. |
| `deploy/compose.yml` | The program and PostgreSQL with pgvector. The password comes from your environment. |
| `deploy/ci.yml` | For GitHub Actions: tests, then `release-check`. Copy it to `.github/workflows/`. |
| `samples/release/` | `baseline.json` (12 cases, 11 pass), `candidate-good.json` (all pass), `candidate-bad.json` (two regressions and one removed case). Made up. |
| everything else | Chapters 7 to 18, unchanged. |

Honest limits.
- The gate is only as good as the evaluation set. Twelve cases are enough to show the idea and not enough to trust a real release.
- The program is a command-line program, not a web server. A container runs one command and ends.
- **The `deploy/` files have not been tried by the author.** Check the image names and tags, and expect a small fix.
- `release-check` compares two reports that you made with `eval` on a machine that has the model. It does not run the evaluation itself.
- Passwords never belong in the image or in the repository. The compose file takes the database password from your environment.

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
   cd ch19-ship-desk/final/AgentDesk
   ```

2. **A good release.**

   ```bash
   dotnet run -- release-check ../../samples/release/baseline.json ../../samples/release/candidate-good.json
   ```

   Expected:

   ```text
   pass rate: 92% -> 100%
   regressions (passed before, fail now): none
   fixed (failed before, pass now): tk-case-04
   RESULT: no regressions
   RELEASE: GO
   ```

3. **A bad release.**

   ```bash
   dotnet run -- release-check ../../samples/release/baseline.json ../../samples/release/candidate-bad.json
   ```

   Expected: the comparison, then lines like

   ```text
   no-go: cases removed: tk-case-12
   no-go: 2 regression(s): kb-case-01, tk-case-06
   no-go: pass rate 73% is below the minimum 80%
   no-go: pass rate fell by 19 points (limit 5)
   RELEASE: NO-GO (4 reason(s))
   ```

   The exit code is 1. Check it: `echo $?` right after the command (with `./gradlew bootRun` the build tool adds its own failure text; the program's code is what the build server sees).

4. **Run the tests.**

   ```bash
   cd ../../tests/AgentDesk.Tests && dotnet test
   ```

   Expected: all pass, without PostgreSQL or Ollama running. (The C# tests have not been compiled by the author, so expect a small fix or two.)

5. **Do the lab.** Open `start/AgentDesk/Release.cs`. `ReleaseGate.Decide` says go for everything. Write it with the five rules in the comment above it, in that order, with those words.

   ```bash
   cd ../../tests/AgentDesk.Tests && dotnet test -p:Lab=start
   ```

   Expected: the gate tests and the command test fail before your change, and all pass after it.

6. **Change a threshold.** Allow two regressions and run the bad sample again:

   ```bash
   RELEASE_MAX_REGRESSIONS=2 dotnet run -- release-check ../../samples/release/baseline.json ../../samples/release/candidate-bad.json
   ```

   Expected: the regression line is gone. The other three reasons stay.

7. **The start check.**

   ```bash
   dotnet run -- config-check
   ```

   Expected: one `ok` line for each of observability, guard, cost and release, the environment values (`(not set)` when empty), and `RESULT: ok`. Now a wrong setting:

   ```bash
   GUARD_MODE=loud dotnet run -- config-check
   ```

   Expected: `FAIL  guard` with the message, the other lines still `ok`, and `RESULT: 1 problem(s)`.

8. **Secrets stay hidden.**

   ```bash
   SEARCH_DB_PASSWORD=hunter2 dotnet run -- config-check
   ```

   Expected: `****` for the password. The text `hunter2` is not on the screen.

9. **Version.**

   ```bash
   APP_VERSION=0.1.0 APP_COMMIT=abc123 dotnet run -- version
   ```

   Expected: `ship-desk 0.1.0 commit abc123`.

10. **The image (only if you have Docker; not tried by the author).** From the `ch19-ship-desk` folder:

    ```bash
    docker build -f deploy/Dockerfile --build-arg APP_VERSION=0.1.0 -t ship-desk .
    docker run --rm ship-desk
    ```

    Expected: `config-check` runs first, and then `ship-desk 0.1.0 commit unknown`. If `config-check` fails, the container stops: that is the point.

## Check your work

- [ ] `release-check` on the good sample prints `RELEASE: GO` (exit code 0)
- [ ] On the bad sample it prints every reason and `RELEASE: NO-GO` (exit code 1)
- [ ] A missing file is one `error:` line (exit code 2)
- [ ] `config-check` prints one line for each group and hides every secret
- [ ] A wrong setting makes `config-check` fail with a clear line
- [ ] `version` prints the build and the commit
- [ ] Tests pass for `start` (after your change) and for `final`
- [ ] You can name the five rules of the gate and say why each exists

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
| `dotnet test` cannot find the project | Run it from `ch19-ship-desk/tests/AgentDesk.Tests`. |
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

Version `ch19-v0.1`. The C# code and the tests are ports of the Java ones and were reviewed by eye, but **not compiled** by the author. Expect small fixes. If `dotnet test` shows a compile error, send it to the author. The files in `deploy/` have not been tried. If anything does not run, tell the author which step and what you saw.
