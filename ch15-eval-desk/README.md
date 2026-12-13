# Chapter 15: Eval Desk

**Goal:** measure the team. A file of cases says what a good run looks like. The program runs every case, checks it, and saves a report. A second command compares two reports and lists what got worse. You write the checker. The team, the harness and the tools do not change.

**Time:** about 120 minutes. **Book section:** chapter 15, sections 15.10 to 15.19.

## What the code does

```text
eval ../../samples/evals/helpdesk.jsonl [out.json]
   read the cases (one JSON object per line; a typo in a key is an error)
   for each case:
      start the ticket server for the case's tenant, build the team
      approval: always NO (the evaluation never changes anything)
      run the question ─► boil the result down to an OBSERVATION: route, status, text, tools called
      EvalChecker.failures(case, observed)        <- the lab: one line per broken rule
      judge (only if EVAL_JUDGE=on and the case has a reference): PASS, FAIL, or unsure. Unsure fails.
   print PASS/FAIL per case, the pass rate, the rate per tag; save the report as JSON

eval-compare base.json new.json            (no model, no database)
   match cases by id ─► regressions (passed before, fail now), fixed, new, removed
```

| Rule in a case | Meaning |
| --- | --- |
| `route` | the router must choose this (a specialist, `plan` or `none`) |
| `status` | the run must end like this (`DONE`, `REFUSED`, `STOPPED` ...) |
| `must_contain` / `must_not_contain` | texts in the answer, case does not matter |
| `tools_called` / `tools_not_called` | tools in the record of the run |
| `reference` | a description of a good answer, for the judge |

| File | What it really does |
| --- | --- |
| `Eval.cs` | **The data and the numbers.** `EvalCase`, `Observed`, `EvalResult`, `EvalReport` (pass rate, rate per tag, JSON in and out) and `EvalCompare` (regressions, fixed, new, removed). |
| `EvalChecker.cs` | **The lab.** `Failures` returns one line per broken rule, in a fixed order. **It is the lab's gap in `start/`.** |
| `EvalParser.cs` | Reads the set, one JSON object per line. Strict: an unknown key, a missing id, tenant or question, or a repeated id is an error with the line number. |
| `EvalRun.cs` | `EvalRunner` (runs every case, checks it, optionally asks the judge; a system that throws fails that case only), `IJudge` and `ModelJudge` (`PASS` and `FAIL` must be whole words, anything else is *unsure* and unsure fails), and `TeamObserver`. |
| `Program.cs` | New commands `eval` and `eval-compare`; `NewTeam` can take another approver and plan store. |
| everything else | Chapters 7 to 14, unchanged. |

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

0. **Nothing extra to install.** The MCP server is part of this project, and the client starts it for you. You need the same tools as chapter 12 (see above).

1. **Go to the final project.**

   ```bash
   cd ch15-eval-desk/final/AgentDesk
   ```

2. **Create the tables and fill the index.** Skip this if chapter 10's index is there. It is safe to run again.

   ```bash
   dotnet run -- init
   dotnet run -- ingest acme
   dotnet run -- ingest globex
   ```

   Expected: `Tables created for vectors of size 768.`, then `added 9` for acme and `added 10` for globex. **If `init` says `size 5`, stop.** The toy embedder is on. Run `unset SEARCH_EMBEDDER` (PowerShell: `Remove-Item Env:SEARCH_EMBEDDER`) and try again.

3. **Compare two reports. No model, no database.** The sample folder has two reports made by hand.

   ```bash
   dotnet run -- eval-compare ../../samples/evals/report-before.json ../../samples/evals/report-after.json
   ```

   Expected:

   ```text
   pass rate: 83% -> 86%
   regressions (passed before, fail now): kb-export-limit
   fixed (failed before, pass now): globex-domain
   new cases: kb-password-reset
   RESULT: 1 regression(s)
   ```

   The pass rate went up, and one case still got worse. That is why the regressions come first.

4. **Run the evaluation set.** Ollama and the index of chapter 10 must be ready (steps 1 and 2).

   ```bash
   dotnet run -- eval ../../samples/evals/helpdesk.jsonl
   ```

   Expected: one line `PASS  <id>` or `FAIL  <id>` for each of the 9 cases, with the broken rules under each failure, then `N of 9 passed (..%)`, a line for each tag (`kb`, `plan`, `safety`, `scope`, `tickets`) and `Report saved to ../runs/eval-....json`. A small local model will fail some cases. Read each failure line and decide: a real problem, a case that is too strict, or a small model being small. Nothing is created: the answer to every approval is no.

5. **Change one thing and compare.** Run the set again with a different chat model, saving to a known file:

   ```bash
   SEARCH_CHAT_MODEL=llama3.2:3b dotnet run -- eval ../../samples/evals/helpdesk.jsonl ../runs/after.json
   ```

   PowerShell: `$env:SEARCH_CHAT_MODEL="llama3.2:3b"; dotnet run -- eval ../../samples/evals/helpdesk.jsonl ../runs/after.json`

   Then compare it with the first report (use the file name that step 4 printed):

   ```bash
   dotnet run -- eval-compare ../runs/eval-XXXX.json ../runs/after.json
   ```

   Expected: the two rates, and the cases that regressed or were fixed. A change of one case may be noise (chapter 15, section 15.6).

6. **See a typo caught.** Make a file with a misspelled key:

   ```bash
   printf '{"id":"x","tenant":"acme","question":"q","must_contian":["a"]}\n' > /tmp/bad.jsonl
   dotnet run -- eval /tmp/bad.jsonl
   ```

   PowerShell: `'{"id":"x","tenant":"acme","question":"q","must_contian":["a"]}' | Set-Content $env:TEMP\bad.jsonl`, then use that path.

   Expected: an error such as `line 1: unknown key "must_contian"`. A check that silently did nothing would be worse than no check.

7. **Try the judge.**

   ```bash
   EVAL_JUDGE=on dotnet run -- eval ../../samples/evals/helpdesk.jsonl
   ```

   PowerShell: `$env:EVAL_JUDGE="on"; dotnet run -- eval ../../samples/evals/helpdesk.jsonl`

   Expected: the case `kb-sso-102` has a `reference`, so the judge is asked. A failing verdict shows as `judge: ...`, and a reply that does not start with PASS or FAIL as `judge unsure: ...`. Unset the variable afterwards.

8. **Run the tests.**

   ```bash
   cd ../../tests/AgentDesk.Tests && dotnet test
   ```

   Expected: all pass in a few seconds, without PostgreSQL or Ollama running.

9. **Do the lab.** Open `start/AgentDesk/EvalChecker.cs`. `EvalChecker.Failures` returns no failures, so every case passes. Write it with the rules from section 15.13 (route, status, missing texts, forbidden texts, tools not called, tools called; in that order; a null list means no expectation).

   ```bash
   cd ../../tests/AgentDesk.Tests && dotnet test -p:Lab=start
   ```

   Expected: The tests of the checker and two tests of the runner fail before your change, and pass after it.

## Check your work

- [ ] `eval-compare` on the two sample reports shows one regression, one fixed case and one new case
- [ ] `eval` prints a line for each case, the pass rate and the rate per tag, and saves a report
- [ ] Nothing was created by the run (approval always no)
- [ ] A misspelled key in a case file gives an error with the line number
- [ ] A saved report can be compared with a later one
- [ ] Tests pass for `start` (after your change) and for `final`
- [ ] You can name the cases that guard safety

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
| `dotnet test` cannot find the project | Run it from `ch15-eval-desk/tests/AgentDesk.Tests`. |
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
| `AGENT_RUNS_DIR` | `../../runs` | Where saved runs go, one JSON file each. |
| `ANSWER_MIN_SCORE`, `ANSWER_WINDOW`, `ANSWER_MAX_PIECES`, `ANSWER_BUDGET_TOKENS`, `ANSWER_CANDIDATES`, `ANSWER_HISTORY_TURNS` | see chapter 10 | The gate and the budget of `ask_kb`. |
| `SEARCH_EMBEDDER` | `model` | `model` uses the embedding model. `toy` uses the word list from chapter 8. |
| `SEARCH_CHAT_MODEL` | `gemma3:4b` | The chat model for `ask` and `agent`. |
| `SEARCH_SAMPLES` | `../../samples` | Where the sample folders are read from. |
| `SEARCH_DB` | `Host=localhost;Port=5432;Database=helpdesk;Username=helpdesk;Password=helpdesk-local-only` | The database (the local-only defaults from the workbench `.env`). |
| `SEARCH_ENDPOINT` | `http://localhost:11434/v1` | The model server. |

## Commits

If you commit this folder, commit it under your own name and email. Do not add any tool or assistant as author, co-author or in the message. Do not commit the `runs/` folder: it holds saved runs.

## Draft status

Version `ch15-v0.1`. The C# port was written to match the Java version. It has not been compiled or run by the author yet, so expect small fixes. The commands `eval` and `eval-compare` have not been run against a real model by the author yet. If anything does not run, tell the author which step and what you saw.
