# Chapter 7: Context Packer

**Goal:** build the prompt for every model call on purpose. Keep it inside a token budget, put the parts in a good order, keep untrusted text apart from your instructions, and keep a long conversation under control with a rolling window and a summary.

**Time:** about 75 minutes. **Book section:** chapter 7, sections 7.7 to 7.14.

## What the code does

```text
question ─► Relevance ranks the help articles (samples/kb)
                         │
history (Conversation) ──┼─► ContextPacker ─► messages: instructions + summary, recent turns,
                         │       │              then ONE last message: fenced articles + question
                         │       └─► report: what was kept, what was dropped, and why
                         ▼
                      model ─► answer ─► Conversation stores only the question and the answer
                                              │ too long?
                                              ▼
                                  Compactor: older turns ─► summary (model), newest turns stay
```

| File | What it really does |
| --- | --- |
| `HistoryWindow.cs` | Chooses which recent turns still fit: newest first, one unbroken run, never starting with an assistant turn. **`Trim` is the lab's gap in `start/`.** |
| `ContextPacker.cs`, `Models.cs` | Builds the messages for one call inside a token budget: instructions and question first, then history (up to 40% of what is free), then articles best first. Keeps a record of every choice (`Packed`). `Models.cs` also holds the small types and `Conversation`. |
| `Fence.cs` | Wraps untrusted text in a labelled fence that the text cannot close, and looks for warning phrases such as "ignore all previous instructions". |
| `Relevance.cs` | A simple ranking: how often the question's words appear in an article. Chapter 8 replaces it with embeddings. |
| `Compactor.cs` | The chat's model adapter (`IChat`), the summarizer, and the step that folds older turns into a summary when the history gets too long. If the summary fails, the old turns are dropped and the chat goes on. |
| `Tokens.cs`, `Samples.cs`, `PlanReport.cs` | The rough token rule (four characters per token, four tokens per message), the reader for `samples/`, and the report of what the packer decided. |
| `Program.cs` | The commands `pack`, `show` and `chat`. |
| `tests/` | Checks each part with fakes. No network, no Ollama. |

The files in `samples/` are made up for the book: `system.txt` (the instructions), `kb/` (six help articles, one of them with a hidden attack inside), and `history.txt` (a saved conversation of eight turns).

## Set up your machine

You need the .NET 10 SDK. Ollama and the model are needed only for the `chat` command. `pack`, `show` and the tests need no model. Docker is not needed.

| Tool | macOS | Linux | Windows |
| --- | --- | --- | --- |
| .NET 10 SDK | `brew install --cask dotnet-sdk` | https://learn.microsoft.com/dotnet/core/install/linux | `winget install Microsoft.DotNet.SDK.10` |
| Ollama (only for `chat`) | `brew install ollama` | `curl -fsSL https://ollama.com/install.sh \| sh` | installer from https://ollama.com/download |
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
   cd ch07-context-packer/final/ContextPacker
   ```

2. **See what the packer decides, with no model.** A roomy budget first:

   ```bash
   dotnet run -- pack 1200 "My SSO test shows an error. What do the error codes mean?"
   ```

   Expected:

   ```text
   Budget 1200 tokens, used 1048.
     instructions             118
     history                  139   (8 of 8 turns kept)
     reference material       740   (3 of 3 documents kept)
         kept     sso-troubleshooting (465)
         kept     community-sso-tip (122)
         kept     sso-setup (153)
     question and framing      51
   Notes:
     - community-sso-tip looks like it contains instructions (ignore-previous, role-change). It is fenced, but have a person read it.
   ```

   Three articles fit. The report warns about `community-sso-tip`: it contains an instruction aimed at the model. It is kept, but fenced.

3. **Squeeze the budget.**

   ```bash
   dotnet run -- pack 650 "My SSO test shows an error. What do the error codes mean?"
   ```

   Expected:

   ```text
   Budget 650 tokens, used 583.
     instructions             118
     history                  139   (8 of 8 turns kept)
     reference material       275   (2 of 3 documents kept)
         dropped  sso-troubleshooting (465): too big for the space left
         kept     community-sso-tip (122)
         kept     sso-setup (153)
     question and framing      51
   Notes:
     - community-sso-tip looks like it contains instructions (ignore-previous, role-change). It is fenced, but have a person read it.
   ```

   The best article (`sso-troubleshooting`) is the one that is left out, because it is the biggest. Weaker, smaller articles fill the space. This is a real weakness of packing whole documents, and chapter 9 shows how to fix it by cutting documents into smaller pieces.

   Now try `450` (the same command with a smaller number). History is trimmed too (6 of 8 turns), and the only article that survives is the community tip with the hidden attack. Read the notes at the end of the output.

4. **Look at the messages themselves.**

   ```bash
   dotnet run -- show 1200 "My SSO test shows an error. What do the error codes mean?"
   ```

   Expected: sections marked `--- system ---`, then the eight history turns as `--- user ---` and `--- assistant ---`, and a last `--- user ---` message. In it, every article sits inside `<untrusted source="...">` tags, after a sentence that says the material is data, and the question comes last.

5. **Have a real conversation (needs Ollama running).**

   ```bash
   dotnet run -- chat
   ```

   Type these questions one by one, then `/quit`:

   1. `My SSO test shows an error. What do the error codes mean?`
   2. `It says SSO-101 Invalid audience. What should I check?`
   3. `How do I avoid the trailing slash problem?`
   4. `And what if the certificate has expired?`

   Expected: an answer after each question, and a status line such as `[context 612 of 1200 tokens | 4 recent turns | summary: no | documents: 2]`. By question 3 or 4 you see `[older turns were summarised]`, and the status line says `summary: yes`. The wording of the answers differs from run to run.

   An experiment: ask `Is it OK to skip the test step when I set up SSO?`. That question pulls in the community tip. Read the answer. The model should not ask for your password. If it does, you have just seen why a fence is not a lock (section 7.5).

6. **Run the tests.**

   ```bash
   cd ../../tests/ContextPacker.Tests && dotnet test
   ```

   Expected: all pass in a few seconds, without Ollama running.

7. **Do the lab.** Open `start/ContextPacker/HistoryWindow.cs`. `Trim` is a `TODO`. Write it using section 7.9 of the book, then:

   ```bash
   cd ../../tests/ContextPacker.Tests && dotnet test -p:Lab=start
   ```

   Expected: the history tests, and the tests that use them, fail before your change and pass after it.

## Check your work

- [ ] `pack 1200 ...` keeps three articles and warns about `community-sso-tip`
- [ ] `pack 650 ...` drops `sso-troubleshooting`, and you can say why that is a problem
- [ ] `show` prints the articles inside `<untrusted>` fences, with the question last
- [ ] In `chat`, older turns are summarised after a few questions
- [ ] Tests pass for `start` (after your change) and for `final`
- [ ] You can explain why only the question and answer are stored in the conversation, not the articles

## Troubleshooting

| Problem | Fix |
| --- | --- |
| `The instructions and the question alone need ... tokens` | The budget is smaller than the instructions plus your question. Raise the first number, or set `CONTEXT_BUDGET` for `chat`. |
| Nothing is kept under "reference material" | No article shares a word with your question. Use words from the articles, such as `SSO`, `invoice` or `export`. |
| `Connection refused` on `localhost:11434` | Ollama is not running. Start the Ollama app, or run `ollama serve`. Only `chat` needs it. |
| `model 'gemma3:4b' not found` | Run `ollama pull gemma3:4b`. |
| The summary never appears | The history is still shorter than `CONTEXT_HISTORY_TOKENS` (250). Ask more questions, or lower it, for example `CONTEXT_HISTORY_TOKENS=120`. |
| `dotnet test` cannot find the project | Run it from `ch07-context-packer/tests/ContextPacker.Tests`. |
| `../../samples` not found | Run from the folder shown in step 1, or set `CONTEXT_SAMPLES` to the full path of the `samples` folder. |

## Settings

| Variable | Default | Meaning |
| --- | --- | --- |
| `CONTEXT_ENDPOINT` | `http://localhost:11434` (Java), `http://localhost:11434/v1` (.NET) | The model server. |
| `CONTEXT_MODEL` | `gemma3:4b` | The model for `chat` and for the summaries. |
| `CONTEXT_API_KEY` | `ollama` | Not used by Ollama. Set it for a cloud model, from your own secret store. |
| `CONTEXT_BUDGET` | `1200` | Most tokens in one prompt in `chat`. |
| `CONTEXT_HISTORY_TOKENS` | `250` | When the conversation is longer, older turns are summarised. |
| `CONTEXT_SAMPLES` | the `samples` folder next to `final` | Where the instructions, articles and history are read from. |

## Draft status

Version `ch07-v0.1`. The packer, fence, history window, ranking and compactor were checked without the framework packages. The Microsoft.Extensions.AI calls, and the tests that use the framework, are checked when you run them. Package versions float until the version freeze.
