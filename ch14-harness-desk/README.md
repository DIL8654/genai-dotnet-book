# Chapter 14: Harness Desk

**Goal:** wrap the team of chapter 12 (with the MCP tools of chapter 13) in a harness: a **run budget**, a **retry** layer for model calls, and a **saved plan** that carries on after an approval. You write the retry rules. The agents, the router, the planner and the tools do not change.

**Time:** about 120 minutes. **Book section:** chapter 14, sections 14.10 to 14.17.

## What the code does

```text
the chat the program builds for every run
   RetryingChat ─► BudgetedChat ─► real model
   BudgetedChat.charge: before each call check time, calls, characters. Over a limit: refuse, count nothing.
   RetryingChat: on failure ask RetryPolicy (the lab)
        transient? (status 0, 408, 429, 500-599) and attempts left ─► wait delayMillis(attempt), call again
        not transient, or a budget stop ─► throw at once
        every retry is a real call, so the budget counts it

team acme "..."
   same team as chapter 13, now with a budget
   budget hit in the router, planner or writer ─► status OVER_BUDGET
   budget hit inside a specialist ─► that step is STOPPED (STOPPED_BUDGET), run saved
   plan made ─► state saved; each finished step ─► state saved again
   a step waits for approval ─► prints: To continue the plan: team-resume ID yes (or no)

team-resume RUN_ID yes|no
   load the state ─► resume the first unfinished step's own run ─► run the remaining steps ─► writer
   finished steps are never run again. A finished plan is refused.
```

| Part | Default | Setting |
| --- | --- | --- |
| Most model calls in one run | 30 | `HARNESS_MAX_CALLS` |
| Most characters sent in one run | 60000 | `HARNESS_MAX_CHARS` |
| Longest run | 180000 ms | `HARNESS_MAX_MILLIS` |
| Attempts per model call | 3 | `HARNESS_RETRY_ATTEMPTS` |
| First wait, then doubled | 500 ms | `HARNESS_RETRY_BASE_MS` |
| Longest wait | 4000 ms | `HARNESS_RETRY_CAP_MS` |

**Known limit.** The `ask_kb` tool uses chapter 10's answer flow. Its own model calls are not counted by this budget (the chapter's lab asks you to fix that).

| File | What it really does |
| --- | --- |
| `Budget.cs` | **The budget.** `RunBudget` counts calls, characters and time for one run; `Charge` refuses a call that would go over, before it is made. `BudgetedChat` applies it. |
| `Retry.cs` | **Retry.** `ModelCallException`, `RetryPolicy` and `RetryingChat`. The layer retries only what the policy calls transient, waits as `DelayMillis` says, never retries a budget stop. **`IsTransient` and `DelayMillis` are the lab's gap in `start/`.** |
| `TeamState.cs` | **Saved plan.** `TeamState`, `InMemoryTeamStates`, `FileTeamStates` (`<runId>.team.json`). |
| `Team.cs`, `TeamResult.cs`, `AgentLoop.cs`, `RunRecords.cs` | Chapter 12 and 11, extended: the team saves its state after each finished step, `ResumeAsync` carries on, and a budget stop is a named status (`OverBudget`, `StoppedBudget`). |
| `McpClient.cs`, `McpServer.cs`, `ToolAdmission.cs` and friends | Chapter 13, unchanged. |
| `Program.cs` | The chat is built as retry over budget over the real model. New command `team-resume`. New `HARNESS_*` settings. |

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
   cd ch14-harness-desk/final/AgentDesk
   ```

2. **Create the tables and fill the index.** Skip this if chapter 10's index is there. It is safe to run again.

   ```bash
   dotnet run -- init
   dotnet run -- ingest acme
   dotnet run -- ingest globex
   ```

   Expected: `Tables created for vectors of size 768.`, then `added 9` for acme and `added 10` for globex. **If `init` says `size 5`, stop.** The toy embedder is on. Run `unset SEARCH_EMBEDDER` (PowerShell: `Remove-Item Env:SEARCH_EMBEDDER`) and try again.

3. **Run the team as before. It now has a budget.**

   ```bash
   dotnet run -- team acme "What is the status of T-1001 and what does its error mean?"
   ```

   Expected: as in chapter 13 (route, plan, specialists, the writer's answer). Nothing looks different, because the limits are wide.

4. **Make the budget too small.**

   ```bash
   HARNESS_MAX_CALLS=2 dotnet run -- team acme "What is the status of T-1001 and what does its error mean?"
   ```

   PowerShell: `$env:HARNESS_MAX_CALLS="2"; dotnet run -- team acme "What is the status of T-1001 and what does its error mean?"`

   Expected: the run stops with a text such as `I stopped because the run made more than 2 model calls`, or a specialist reports `STOPPED_BUDGET` with a saved run. The status is named, not a crash. Unset it afterwards: `unset HARNESS_MAX_CALLS   # PowerShell: Remove-Item Env:HARNESS_MAX_CALLS`.

5. **See retries.** Stop Ollama (quit the app, or stop `ollama serve`), then run:

   ```bash
   HARNESS_RETRY_BASE_MS=200 dotnet run -- team acme "What is the status of T-1001 and what does its error mean?"
   ```

   PowerShell: `$env:HARNESS_RETRY_BASE_MS="200"; dotnet run -- team acme "What is the status of T-1001 and what does its error mean?"`

   Expected: a few tries with short waits, then a clear text that the model could not be reached. Start Ollama again. Unset the variable afterwards.

6. **Stop a plan at an approval.**

   ```bash
   AGENT_APPROVE=wait dotnet run -- team acme "Please open a ticket: SSO login keeps failing, then explain error SSO-102"
   ```

   PowerShell: `$env:AGENT_APPROVE="wait"; dotnet run -- team acme "Please open a ticket: SSO login keeps failing, then explain error SSO-102"`

   Expected: the plan stops at `create_ticket` and prints `To continue the plan: team-resume RUN-... yes (or no)`. Look in the `runs` folder: there is a run file for the step and a `RUN-....team.json` file with the plan. A small model may plan differently. Try again if the plan has no ticket step.

7. **Carry on after yes.** Use the run id from step 6.

   ```bash
   dotnet run -- team-resume RUN-1 yes
   ```

   Expected: the ticket is made (`Created T-5000: ...`), the remaining steps run, the writer answers. Steps that were finished are not run again.

8. **Carry on after no.** Do step 6 again with a new run, then:

   ```bash
   dotnet run -- team-resume RUN-2 no
   ```

   Expected: no ticket is made, the answer says so, and the plan still finishes.

9. **Resume a finished plan.** Run the same `team-resume` again.

   Expected: a clear message such as `every step of this plan is finished`. An unknown id gives `no saved team run with id ...`.

10. **Run the tests.**

    ```bash
    cd ../../tests/AgentDesk.Tests && dotnet test
    ```

    Expected: all pass in a few seconds, without PostgreSQL or Ollama running.

11. **Do the lab.** Open `start/AgentDesk/Retry.cs`. `RetryPolicy.IsTransient` and `RetryPolicy.DelayMillis` are stubs: nothing is retried and nothing waits. Write them with the rules from section 14.13: status 0, 408, 429 and 500 to 599 are transient, all others are not (and -1 never); the wait is the base time doubled for each attempt, never over the cap, no overflow for a huge attempt number, and 0 below attempt 1.

    ```bash
    cd ../../tests/AgentDesk.Tests && dotnet test -p:Lab=start
    ```

    Expected: 15 tests fail before your change (the retry policy and the retry layer) and pass after it.

## Check your work

- [ ] `team` runs with the budget and the first line is as in chapter 13
- [ ] A tiny `HARNESS_MAX_CALLS` ends the run with a named status, and the run is saved
- [ ] A stopped Ollama gives a few retries, then a clear text
- [ ] A plan stopped at an approval writes a `.team.json` file
- [ ] `team-resume ... yes` makes the ticket and finishes the plan; `no` finishes without it
- [ ] A second resume of a finished plan is refused
- [ ] Tests pass for `start` (after your change) and for `final`
- [ ] You can say the worst case of one run in calls, characters and time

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
| `dotnet test` cannot find the project | Run it from `ch14-harness-desk/tests/AgentDesk.Tests`. |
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

Version `ch14-v0.1`. Run on .NET 10: `final` passes all 299 tests, and `start` fails 15 as the lab should (5 status cases and 4 other `RetryPolicyTests`, and 6 `RetryingChatTests`). The real commands (`team`, `team-resume`) have not been run end to end by the author yet. The status codes in `StatusOf` are a best guess for each provider library: check them for yours. If anything does not run, tell the author which step and what you saw.
