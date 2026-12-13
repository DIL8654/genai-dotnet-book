# Hands-On AI Engineering with .NET: companion code

Free code for the book *Hands-On AI Engineering with .NET: Learn generative AI by building a real multi-tenant agent, from first prompt to production*.

Each chapter has its own folder. Start with the chapter's `README.md`.

| Chapter | Folder | What you build | Status |
| --- | --- | --- | --- |
| 1 | [`ch01-build-doctor`](ch01-build-doctor/) | A CLI that explains a failing build log with a local model | draft v0.1 |
| 2 | [`ch02-workbench`](ch02-workbench/) | Setup and doctor scripts, Postgres + pgvector, Ollama, Grafana stack | draft v0.1 |
| 3 | [`ch03-token-lab`](ch03-token-lab/) | A tool that counts tokens and finds tickets by meaning, with local models | draft v0.1 |
| 4 | [`ch04-model-gateway`](ch04-model-gateway/) | A gateway with streaming, timeouts, retries and provider switching by config | draft v0.1 |
| 5 | [`ch05-triage-desk`](ch05-triage-desk/) | Typed output with validation and repair, and a tool loop with an allow-list and a step limit | draft v0.1 |
| 6 | [`ch06-cost-meter`](ch06-cost-meter/) | Token usage priced per call, a ledger, per-tenant reports and a daily budget guard | draft v0.1 |
| 7 | [`ch07-context-packer`](ch07-context-packer/) | A prompt packer: token budget, order, fenced untrusted text, a history window and a summary | draft v0.1 |
| 8 | [`ch08-meaning-search`](ch08-meaning-search/) | Embeddings and pgvector: chunking, tenant-filtered vector search, a saved conversation in PostgreSQL | draft v0.1 |
| 9 | [`ch09-ingest-desk`](ch09-ingest-desk/) | Ingestion: Markdown, JSON and PDF loaders, structure-aware chunking, product metadata, and an index that stays in step with the files | draft v0.1 |
| 10 | [`ch10-answer-desk`](ch10-answer-desk/) | The answer flow: a gate that says "not found", labelled sources, checked citations, a `plan` command and a question-file `check` | draft v0.1 |
| 11 | [`ch11-agent-desk`](ch11-agent-desk/) | An agent: a tool loop with step and repeat limits, approval for changes, saved runs that can wait and resume | draft v0.1 |
| 12 | [`ch12-team-desk`](ch12-team-desk/) | A team of agents: a router, a plan that is data and is checked, specialists with their own tools, and a writer | draft v0.1 |
| 13 | [`ch13-mcp-desk`](ch13-mcp-desk/) | The ticket tools move into an MCP server process; a minimal client; admission rules for tools from outside | draft v0.1 |
| 14 | [`ch14-harness-desk`](ch14-harness-desk/) | A run budget, retries with backoff, and a saved plan that resumes after an approval | draft v0.1 |
| 15 | [`ch15-eval-desk`](ch15-eval-desk/) | A set of cases with checks, a report for every run, and a comparison of two runs | draft v0.1 |
| 16 | [`ch16-trace-desk`](ch16-trace-desk/) | A trace for every run, a redactor, and offline reports on usage, health and sampling | draft v0.1 |
| 17 | [`ch17-guard-desk`](ch17-guard-desk/) | Four guards around the model, a scanner you write, and a red-team file | draft v0.1 |
| 18 | [`ch18-cost-desk`](ch18-cost-desk/) | An answer cache, a small-then-large model cascade, and a cost and time report | draft v0.1 |
| 19 | [`ch19-ship-desk`](ch19-ship-desk/) | A release gate you write, a start check, and the files to run it in a container | draft v0.1 |
| 20 | [`ch20-tenant-desk`](ch20-tenant-desk/) | A token bucket you write, a daily budget for each tenant, and a bill | draft v0.1 |
| 21 | [`ch21-launch-desk`](ch21-launch-desk/) | The whole product: a tour, a launch checklist and its verdict | draft v0.1 |

Every chapter folder has the same shape:

```text
chNN-name/
  README.md   step-by-step guide: goal, steps, expected output, troubleshooting
  start/      where you begin the lab
  final/      the finished solution
  tests/      tests that prove it works (dotnet test)
  samples/    input files for the lab
```

Licence: code MIT, sample data CC BY 4.0.
