# Chapter 6: Cost Meter

**Goal:** count tokens on every model call, turn them into money, record each call in a ledger, and refuse a call *before* it is made if the tenant would go over its daily budget. You also get a report per tenant, and a way to re-price your local tokens as if you had used a cloud model.

**Time:** about 60 minutes. **Book section:** chapter 6, sections 6.7 to 6.14.

## What the code does

```text
ask / simulate ─► MeteredChat ─► BudgetGuard: spent today + worst case <= budget?  no ─► refuse, no model call
                      │                                                             yes
                      ▼                                                              │
                 model call ◄────────────────────────────────────────────────────────┘
                      │ token counts reported by the provider (estimate if missing)
                      ▼
                 CostCalculator + prices.json ─► Ledger ─► usage.jsonl ─► report
```

| File | What it really does |
| --- | --- |
| `CostCalculator.cs` | The money arithmetic: `Cost` from token counts and a price, `WorstCase` for the budget check, `EstimateTokens`. **`Cost` and `WorstCase` are the lab's gap in `start/`.** |
| `Models.cs`, `PriceTable.cs` | `Price`, `Usage`, `Entry`, the budget exception, and the loader for `prices.json`. A model with no price is an error. |
| `Ledger.cs` | The in-memory ledger (`SpentOn` adds one tenant's cost for one UTC day) and `LedgerFile`, which appends one JSON line per call to `usage.jsonl`. |
| `BudgetGuard.cs` | Refuses a call before it is made if spend so far plus the worst case would pass the daily budget. Takes a clock, so tests can fix the date. |
| `MeteredChat.cs` | The only way the program calls a model: check the budget, call, read the provider's token counts (estimate if missing), price it, write the ledger. |
| `Report.cs` | The per-tenant table, with an optional column that re-prices the same tokens on another model. |
| `SimulatedChatClient.cs`, `Program.cs` | A pretend model for `simulate`, and the commands `ask`, `simulate` and `report`. |
| `tests/` | Checks the arithmetic, the ledger, the guard, the metered call and the report with fakes and a fixed clock. No network, no Ollama. |

`prices.json` holds **illustrative** prices. Replace them with current values from each provider's price page before you trust a report. The local model `gemma3:4b` is priced at zero.

## Set up your machine

You need the .NET 10 SDK. Ollama and the model are needed only for the `ask` command. `simulate`, `report` and the tests need no model. Docker is not needed.

| Tool | macOS | Linux | Windows |
| --- | --- | --- | --- |
| .NET 10 SDK | `brew install --cask dotnet-sdk` | https://learn.microsoft.com/dotnet/core/install/linux | `winget install Microsoft.DotNet.SDK.10` |
| Ollama (only for `ask`) | `brew install ollama` | `curl -fsSL https://ollama.com/install.sh \| sh` | installer from https://ollama.com/download |
| Chat model (3 GB, once) | `ollama pull gemma3:4b` | same | same |

Check:

```bash
dotnet --version      # 10.x
ollama --version
ollama list           # shows gemma3:4b
```

## Steps

1. **Go to the final project.**

   ```bash
   cd ch06-cost-meter/final/CostMeter
   ```

2. **Watch a budget stop, with no model.**

   ```bash
   dotnet run -- simulate acme 40
   ```

   Expected: 33 lines of `(simulated answer)` and a token and cost line each, then
   `Budget stop for acme: spent 0.0099 today, this call could cost up to 0.00018345 USD, daily budget is 0.01 USD.`
   The simulated model always reports 800 tokens in and 300 out, so each call costs 0.0003 USD.

3. **Read the report.**

   ```bash
   dotnet run -- report
   ```

   Expected: one row, `acme`, with 33 calls, 26400 input, 9900 output and cost 0.009900.

4. **Add a second tenant.** It gets its own full budget.

   ```bash
   dotnet run -- simulate globex 5
   dotnet run -- report
   ```

   Expected: two rows, and a TOTAL row.

5. **Make one real call (needs Ollama running).**

   ```bash
   dotnet run -- ask acme "Why is my invoice wrong?"
   ```

   Expected: an answer, then a line like `[reported tokens: 38 in, 120 out, cost 0.000000 USD]`. The cost is zero because the model is local. Note: `acme` has used its budget, so use another tenant, such as `ask initech "Why is my invoice wrong?"`, or first run `rm usage.jsonl`.

   Then see what the same tokens would cost on a cloud-priced model:

   ```bash
   dotnet run -- report example-large
   ```

6. **Run the tests.**

   ```bash
   cd ../../tests/CostMeter.Tests && dotnet test
   ```

   Expected: all pass in a few seconds, without Ollama running.

7. **Do the lab.** Open `start/CostMeter/CostCalculator.cs`. `Cost` and `WorstCase` are a `TODO`. Write them using section 6.9 of the book, then:

   ```bash
   cd ../../tests/CostMeter.Tests && dotnet test -p:Lab=start
   ```

   Expected: the arithmetic tests fail before your change and pass after it.

To start over, delete the ledger with `rm usage.jsonl` in the folder where you ran the commands. Budgets also reset by themselves at midnight UTC.

## Check your work

- [ ] `simulate acme 40` stops with a budget message at call 34
- [ ] `report` shows the totals you expect: 33 calls, 0.009900
- [ ] A second tenant has its own budget
- [ ] `report example-large` shows a non-zero re-priced column after a real `ask`
- [ ] Tests pass for `start` (after your change) and for `final`
- [ ] You can say why the guard uses the worst case, and why money is not a `double`

## Troubleshooting

| Problem | Fix |
| --- | --- |
| `simulate` stops at call 1 | The ledger already holds today's spending for that tenant. Delete `usage.jsonl`, or use another tenant name. |
| `No price for model '...'` | Add the model to `prices.json`, or set `COSTMETER_MODEL` to a model that is listed. |
| `prices.json` not found | The default path is `../../prices.json`. Run from the folder shown in step 1, or set `COSTMETER_PRICES`. |
| `Connection refused` on `localhost:11434` | Ollama is not running. Start the Ollama app, or run `ollama serve`. Only `ask` needs it. |
| The cost of `ask` is 0.000000 | Correct. A local model is free. Use `report example-large` to see a cloud-priced figure. |
| The token line says `estimated` | The server did not report token counts. The estimate is about four characters per token. |
| `dotnet test` cannot find the project | Run it from `ch06-cost-meter/tests/CostMeter.Tests`. |

## Draft status

Version `ch06-v0.1`. The cost arithmetic, ledger, budget guard, metered call, report and file store were checked without the framework packages. The Spring AI or Microsoft.Extensions.AI calls, and the tests that use the framework, are checked when you run them. Package versions float until the version freeze.
