# Chapter 2: The workbench

**Goal:** one command gives you everything the rest of the book runs on: PostgreSQL with pgvector, a local model, and a tracing, logging and metrics stack with Grafana. A `doctor` command tells you when something is missing and how to fix it.

**Time:** about 30 minutes, most of it downloading. **Book sections:** chapter 2, all of it.

This chapter has no `start/` and `final/` code. The lab is to run, read and break the workbench. The `tests/` folder checks the scripts themselves.

## What you get

```text
your machine                          Docker Compose
┌──────────────────────┐   ┌──────────────────────────────────────────────┐
│ Ollama   :11434      │   │ PostgreSQL + pgvector :5432                  │
│ (local models)       │   │ OpenTelemetry Collector :4318 ─┬─► Tempo  (traces)
│                      │   │                                ├─► Loki   (logs)
│ your .NET / Java app │   │                                └─► Prometheus (metrics)
└──────────────────────┘   │ Grafana :3000  ◄── reads all three           │
                           └──────────────────────────────────────────────┘
```

## What each file really does

| File | What it does |
| --- | --- |
| `setup.sh` | Writes `.env`, starts the Docker stack, pulls the models, runs the doctor. Safe to run again. `--install` installs missing tools with Homebrew on macOS. `--models` only pulls models. `--no-start` skips Docker. It never installs a language SDK and never deletes anything. |
| `doctor.sh` | Read-only health check. Prints `[ok]`, `[warn]` or `[fail]` per item, with the fix for every fail. Exit code 1 if anything failed. |
| `smoke/send-trace.sh` | Sends one hand-written trace and one log line to the collector, then asks Tempo and Loki for them. Proves the whole telemetry path works, with no .NET or Java involved. |
| `compose.yaml` | The six services, their ports and their data volumes. Image versions come from `.env`. |
| `.env.example` | Ports, local-only database login, image versions, and `BOOK_LANG`. Copied to `.env` by `setup.sh`. |
| `models.env` | Names of the chat and embedding models. Change them here only. |
| `config/otel-collector.yaml` | The collector's pipelines: OTLP in; traces to Tempo, logs to Loki, metrics to Prometheus. |
| `config/tempo.yaml`, `loki.yaml`, `prometheus.yaml` | Minimal single-process settings that store data on local disk. |
| `config/grafana/provisioning/` | Connects Grafana to Prometheus, Loki and Tempo at start-up, so there is nothing to click. |
| `db/init/01-extensions.sql` | Runs once when the database is created: enables pgvector and creates the `helpdesk` schema. |
| `package.json` | Short names for the commands: `npm run setup`, `doctor`, `up`, `down`, `reset`, `logs`, `smoke`, `test`. Same as running the scripts by hand. |
| `tests/` | Tests for the scripts. They use fake tools, so they need no Docker. |

## Before you start

- **macOS or Linux.** On Windows, use WSL2 (Windows Subsystem for Linux) and run everything inside it.
- The .NET 10 SDK: `dotnet --version` shows `10.x`
- Docker Desktop, or Docker Engine with the Compose plugin
- Ollama: https://ollama.com/download
- About 8 GB of free disk and 8 GB of memory

The doctor checks all of this, so you can also just start at step 1.

## Steps

1. **Run setup.**

   ```bash
   ./setup.sh
   ```

   On macOS, add `--install` to let Homebrew install missing tools. Expect Docker images (about 1.5 GB) and two models (about 3 GB) to download the first time.

2. **Read the doctor's report.** Setup ends by running it. Every line should say `[ok]`. If one says `[fail]`, run the command after `fix:` and run `./doctor.sh` again.

   Expected ending:

   ```text
   Summary: 17 ok, 0 warnings, 0 failed
   The workbench is ready.
   ```

3. **Send a test trace.**

   ```bash
   ./smoke/send-trace.sh
   ```

   Expected ending: `Telemetry works end to end.` The script prints a trace id.

4. **Look at it in Grafana.** Open http://localhost:3000. Choose *Explore*, pick **Tempo**, choose the **TraceQL** tab and paste the trace id. Then pick **Loki** and run `{service_name="workbench-smoke"}` to see the log line.

5. **Break it on purpose.** Stop one service and ask the doctor what it sees:

   ```bash
   docker compose stop loki
   ./doctor.sh        # Loki shows [fail], with the command to fix it
   docker compose start loki
   ```

6. **Check the scripts.** Needs `python3` for the second test.

   ```bash
   bash tests/test-doctor.sh
   bash tests/test-smoke.sh
   ```

## Check your work

- [ ] `./doctor.sh` ends with `The workbench is ready.`
- [ ] `./smoke/send-trace.sh` ends with `Telemetry works end to end.`
- [ ] You found the smoke-test trace and log line in Grafana
- [ ] You can say which service stores traces, which logs and which metrics

## Everyday commands

| Command | Does |
| --- | --- |
| `docker compose up -d` | Start the stack |
| `docker compose down` | Stop it, keep your data |
| `docker compose down -v` | Stop it and delete all data (start fresh) |
| `docker compose logs -f otel-collector` | Watch what the collector receives |
| `docker compose --profile ollama up -d` | Also run Ollama in Docker (Linux without a GPU) |

## Troubleshooting

| Problem | Fix |
| --- | --- |
| `port is already allocated` | Something else uses that port. Change the port in `.env`, then `docker compose up -d`. |
| Doctor says Loki or Tempo is not answering right after start | They need about 15 seconds. Wait and run `./doctor.sh` again. |
| `pgvector is not ready` after an upgrade | An old data volume skipped the init script. `docker compose down -v`, then `docker compose up -d`. This deletes the data. |
| Smoke test finds the trace but not the log | Run `docker compose logs otel-collector loki`. The collector sends logs to Loki at `http://loki:3100/otlp`. |
| Docker is slow or runs out of memory | Give Docker Desktop at least 4 GB in its settings. |
| Ollama models take forever | They are large, and downloads resume. Run `./setup.sh --models` again. |

## Draft status

Version `ch02-v0.1`. The scripts and their tests were run on Linux with fake tools. The Docker stack itself is checked by `docker compose config`; first run with real images happens at the version freeze, when image tags are also re-checked.

## Optional: send the same data to Datadog

Grafana is the default in this book. If your company uses Datadog, add a second exporter to the collector. Chapter 16 shows how.
