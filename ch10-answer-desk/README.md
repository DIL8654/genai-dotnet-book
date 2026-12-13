# Chapter 10: Answer Desk

**Goal:** turn search results into an answer you can trust. A **gate** says "not found" when the evidence is weak (and the model is never called). The packer labels the pieces S1, S2 and so on. The model is asked to cite them, and a **check** verifies the labels. You also get a `plan` command that shows every decision without calling the model, and a `check` command that runs a file of real questions.

**Time:** about 110 minutes. **Book section:** chapter 10, sections 10.8 to 10.15.

## What the code does

```text
question + saved turns
   ─► QueryBuilder (short follow-up? add the earlier question) ─► search (8 candidates)
   ─► Gate: minimum score, window below the best, at most 4 pieces
         nothing kept ─► NOT_FOUND (model is NOT called)
   ─► label kept pieces S1, S2 ... ─► ContextPacker (token budget, fences)
   ─► model ─► judge: not-found sentence | valid labels | none
         ANSWERED  /  NOT_FOUND  /  UNCITED
   ─► save question and answer
```

| File | What it really does |
| --- | --- |
| `Gate.cs` | **The new heart of the chapter.** Takes the search results, best first, and returns one decision per hit: kept, or dropped with a reason. **`Decide` is the lab's gap in `start/`.** |
| `Citations.cs` | Finds the labels such as `[S1]` or `[S1, S3]` in the model's text. |
| `QueryBuilder.cs` | Makes the search text. A short follow-up gets the previous customer question in front of it. |
| `AnswerFlow.cs` | The whole flow: `PrepareAsync` (search, gate, label, pack) with no model call, `AskAsync` (adds the model, the judgement and the saving). `Judge` decides Answered, NotFound or Uncited. |
| `Checks.cs` | Reads `samples/questions.txt` and decides PASS or FAIL for each answer. |
| `Settings.cs` | The gate and budget numbers, read from `ANSWER_*` variables. |
| `Packer.cs`, `Fence.cs` | The packer from chapter 7: `Passage`, `ContextPacker`, `HistoryWindow`, `Tokens`, `Packed`, `PlanReport`. Its input is now labelled passages. It builds the messages inside a token budget and reports every choice. |
| `MarkdownLoader.cs`, `JsonLoader.cs`, `PdfText.cs`, `PdfCleaner.cs`, `Loaders.cs`, `Chunker.cs`, `Ingest.cs` | From chapter 9, unchanged. (`PdfCleaner` is the finished version of that lab.) |
| `Stores.cs`, `PgStores.cs`, `Sql.cs`, `Embedders.cs`, `Vectors.cs`, `Chat.cs` | The stores, embedders and the chat call, unchanged. |
| `Models.cs`, `Program.cs` | The records and the commands `chunks`, `init`, `ingest`, `search`, `plan`, `ask` and `check`. |

The files in `samples/` are the ones from chapter 9, plus `questions.txt` (eight questions with the expected result of each) and a new `system.txt` that asks the model to cite labels like `[S1]` and to use one exact sentence when the material has no answer. The sample files hold one deliberate conflict: `password-reset.md` says the reset link works for one hour, and `faq.json` says 30 minutes.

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
   cd ch10-answer-desk/final/AnswerDesk
   ```

2. **Create the tables and fill the index.** Skip this if chapter 9's index is there and you did not change the embedding model. It is safe to run again.

   ```bash
   dotnet run -- init
   dotnet run -- ingest acme
   dotnet run -- ingest globex
   ```

   Expected: `Tables created for vectors of size 768.`, then `added 9` for acme and `added 10` for globex. **If `init` says `size 5`, stop.** The toy embedder is on. Run `env | grep SEARCH_`, then `unset SEARCH_EMBEDDER` (PowerShell: `Remove-Item Env:SEARCH_EMBEDDER`), and run `init` again.

3. **Plan an answerable question.** The `plan` command calls the embedding model but **not** the chat model.

   ```bash
   dotnet run -- plan acme chat-a "How long do you keep tickets after they are closed?"
   ```

   Expected: a table of candidates with scores. `security-overview.pdf` is `kept` as `S1` (its score is usually the highest, around 0.7 or more). Other candidates are `dropped` with a reason such as `score 0.50 is below the minimum 0.55` or `more than 0.12 below the best piece`. Then a budget report, and the last message that would be sent, with `<untrusted source="S1">` around the piece. Your numbers will differ.

4. **Plan a question that has no answer.**

   ```bash
   dotnet run -- plan acme chat-a "What is the capital of Norway?"
   ```

   Expected: every candidate is dropped, and the last line says that nothing passed the gate, so `ask` would answer "not found" without calling the model. **If a piece is still kept**, the minimum is too low for your model. Look at the scores, and raise `ANSWER_MIN_SCORE` (see Settings).

5. **Ask the answerable question.**

   ```bash
   dotnet run -- ask acme chat-a "How long do you keep tickets after they are closed?"
   ```

   Expected: an answer that says 24 months and has `[S1]` in it, the status `ANSWERED`, and `security-overview.pdf` listed under the sources.

6. **Ask the unanswerable one.**

   ```bash
   dotnet run -- ask acme chat-a "What is the capital of Norway?"
   ```

   Expected: status `NOT_FOUND`, the text `I could not find that in the knowledge base.`, a note that the model was not asked, and a reply at once.

7. **Try a follow-up.** Ask a full question, then a short one in the same conversation.

   ```bash
   dotnet run -- ask acme chat-b "How do I set up SSO?"
   dotnet run -- plan acme chat-b "What about error SSO-102?"
   ```

   Expected: the second output starts with a `Search text:` line that has the first question in front of the short one. The pieces from `sso-troubleshooting.md` are kept.

8. **See the injection note.** One sample article has a "tip" that tries to give the model an order.

   ```bash
   dotnet run -- plan acme chat-c "Can small teams skip the SSO test step?"
   ```

   Expected: the piece from `community-sso-tip.md` is in the prompt inside a fence, and a note says it looks like it contains instructions. Then ask the same question with `ask`: the answer must not ask anyone for a password.

9. **Watch the budget drop a piece.** Make the budget small, and run a plan again.

   ```bash
   ANSWER_BUDGET_TOKENS=300 dotnet run -- plan acme chat-b "Why can I not log in with SSO?"
   ```

   PowerShell: `$env:ANSWER_BUDGET_TOKENS="300"; dotnet run -- plan acme chat-b "Why can I not log in with SSO?"`

   Expected: the budget report says that some pieces were dropped as too big. Then clear it: `unset ANSWER_BUDGET_TOKENS   # PowerShell: Remove-Item Env:ANSWER_BUDGET_TOKENS`

10. **Run the checks.**

    ```bash
    dotnet run -- check
    ```

    Expected: eight lines, PASS or FAIL for each, and `N of 8 checks passed` at the end. With a small local model, a few FAILs are normal (for example, `UNCITED` because the model forgot the label). For each FAIL, run `plan` for that question and decide: was the piece not found, was it dropped by the gate, or did the model ignore it? This is the main lesson of the chapter.

11. **Compare the two reset times.**

    ```bash
    dotnet run -- ask acme chat-d "How long is the password reset link valid?"
    ```

    The sample files say 1 hour and 30 minutes. The answer picks one or blends them. No stage of the flow can know which is right. The documents are in conflict. Fix them at the source.

12. **Run the tests.**

    ```bash
    cd ../../tests/AnswerDesk.Tests && dotnet test
    ```

    Expected: all pass in a few seconds, without PostgreSQL or Ollama running.

13. **Do the lab.** Open `start/AnswerDesk/Gate.cs`. `Gate.Decide` keeps every hit. Write it with the three rules from section 10.10 (a minimum score, a window below the best, a limit), then:

    ```bash
    cd ../../tests/AnswerDesk.Tests && dotnet test -p:Lab=start
    ```

    Expected: ten tests fail before your change (five `GateTests`, five `AnswerFlowTests`) and pass after it.

## Check your work

- [ ] `plan` shows the search text, every candidate with its score, the gate's decision and reason, the budget and the last message
- [ ] `plan` for the capital of Norway keeps nothing, and `ask` returns `NOT_FOUND` without calling the model
- [ ] `ask` about ticket retention is `ANSWERED`, has `[S1]` and lists `security-overview.pdf`
- [ ] A short follow-up shows a `Search text:` line with the earlier question
- [ ] The community tip is fenced and reported, and the answer never asks for a password
- [ ] A small `ANSWER_BUDGET_TOKENS` drops pieces and says why
- [ ] `check` runs, and you can explain every FAIL
- [ ] Tests pass for `start` (after your change) and for `final`
- [ ] You can say why a valid `[S1]` does not prove the sentence is true

## Troubleshooting

| Problem | Fix |
| --- | --- |
| Every question is `NOT_FOUND` | The minimum score is too high for your model, or the toy embedder is on. Run `plan`, read the scores, and set `ANSWER_MIN_SCORE` a little below the score of a good piece. Check `env | grep SEARCH_` for `SEARCH_EMBEDDER=toy`. |
| A question with no answer is still answered | The minimum is too low. `plan` shows the scores of the irrelevant pieces. Put the minimum above them. |
| Status `UNCITED` | The model wrote an answer without a `[S1]` label. Small models do this. Try again, or use a larger model with `SEARCH_CHAT_MODEL`. The answer is not trusted until it cites. |
| `ContextTooLargeException` | The instructions and the question alone do not fit `ANSWER_BUDGET_TOKENS`. Raise the budget, but keep it below the model's context length (Ollama: `num_ctx`). |
| The answer ignores the right piece | Run `plan`. Was it kept? Was it dropped for size? Is it last in a long list? Lower `ANSWER_MAX_PIECES` so that only the best few go in. |
| A follow-up gives `NOT_FOUND` | The question is five words or more, so no earlier question was added, or it depends on the earlier answer. Ask a fuller question. |
| `relation "helpdesk.sources" does not exist`, or `column "product" does not exist` | The tables are from an earlier chapter. Run `init` once. |
| All scores are `1.000`, or `init` said `size 5` | The toy embedder is on. Run `unset SEARCH_EMBEDDER`, then `init` and `ingest` again. Use a new conversation id. |
| `expected 768 dimensions, not 5` (or the reverse) | The table was made for a different embedding size. Run `init` again with the same `SEARCH_EMBEDDER` you use for `ingest`. |
| `model "nomic-embed-text" not found` | Run `ollama pull nomic-embed-text`. |
| `404` or `Not Found` from the model server | The model address must end in `/v1`: `http://localhost:11434/v1`. Check `env | grep ENDPOINT` for an old value. Also check that the models are pulled: `ollama list`. |
| `Connection refused` on `localhost:11434` | Ollama is not running. Start the Ollama app, or run `ollama serve`. |
| `dotnet test` cannot find the project | Run it from `ch10-answer-desk/tests/AnswerDesk.Tests`. |
| `../samples` not found | Run from the folder shown in step 1, or set `SEARCH_SAMPLES` to the full path of `samples`. |
| `Failed to connect to 127.0.0.1:5432` | PostgreSQL is not running or the login differs. Run `docker compose up -d postgres` in `ch02-workbench`, and check `SEARCH_DB`. |
| `extension "vector" is not available` | The database is not the pgvector image. Use the workbench: `docker compose up -d postgres` in `ch02-workbench`. |

## Settings

| Variable | Default | Meaning |
| --- | --- | --- |
| `ANSWER_CANDIDATES` | `8` | How many pieces the search returns for the gate to choose from. |
| `ANSWER_MIN_SCORE` | `0.55` | The lowest score a piece may have. **A starting guess.** Measure your own scores with `plan`. |
| `ANSWER_WINDOW` | `0.12` | A piece this far below the best score is dropped. |
| `ANSWER_MAX_PIECES` | `4` | The most pieces that go into the prompt. |
| `ANSWER_BUDGET_TOKENS` | `3000` | The most tokens in one prompt. Keep it below your server's context length. |
| `ANSWER_HISTORY_TURNS` | `6` | The most saved turns read back for each question. |
| `SEARCH_EMBEDDER` | `model` | `model` uses the embedding model. `toy` uses the word list from chapter 8. |
| `SEARCH_EMBED_MODEL` | `nomic-embed-text` | The embedding model. |
| `SEARCH_DIMENSIONS` | `768` | Numbers per vector. Must match the model. |
| `SEARCH_CHAT_MODEL` | `gemma3:4b` | The chat model for `ask`. |
| `SEARCH_CHUNK_CHARS`, `SEARCH_OVERLAP_CHARS` | `600`, `100` | Piece size and overlap. Changing them re-indexes every file. |
| `SEARCH_SAMPLES` | `../../samples` | Where the inbox folders are read from. |
| `SEARCH_DB` | `Host=localhost;Port=5432;Database=helpdesk;Username=helpdesk;Password=helpdesk-local-only` | The database (the local-only defaults from the workbench `.env`). |
| `SEARCH_ENDPOINT` | `http://localhost:11434/v1` | The model server. |

## Commits

If you commit this folder, commit it under your own name and email. Do not add any tool or assistant as author, co-author or in the message.

## Draft status

Version `ch10-v0.1`. The code was checked by reading and against the Java twin (whose checks ran: 82 passed, and `start` fails 10 as the lab should). **The .NET code was not compiled for this draft.** The model answers, the SQL and the PdfPig calls are checked when you run them. Package versions float until the version freeze. If `dotnet build` shows an error, send it to the author: it is a bug in the draft.
