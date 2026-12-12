# Chapter 8: Meaning Search

**Goal:** search help articles by *meaning*, not by shared words. You turn text into vectors with an embedding model, store them in PostgreSQL with pgvector, search them for one tenant at a time, and save the conversation in the same database.

**Time:** about 90 minutes. **Book section:** chapter 8, sections 8.8 to 8.15.

## What the code does

```text
index time:   articles ─► Chunker (pieces) ─► embedding model ─► helpdesk.chunks (tenant, text, vector)

query time:   question ─► same embedding model ─► SELECT ... WHERE tenant = ? ORDER BY embedding <=> query LIMIT k
                                                         │
ask:          history (helpdesk.messages) + fenced top pieces + question ─► chat model ─► answer
                                                                                         └─► save question and answer
```

| File | What it really does |
| --- | --- |
| `Stores.cs` | The store in a list (`InMemoryVectorStore`): search only this tenant's rows, score by cosine, best first, at most `k`. **`Search` is the lab's gap in `start/`.** Also the conversation store interface and its list version. |
| `Vectors.cs` | Cosine similarity, and the text form of a vector that pgvector reads. |
| `Embedders.cs` | Text in, vector out. `GeneratorEmbedder` calls the embedding model (with the prefixes `nomic-embed-text` expects). `ToyEmbedder` fakes meaning with a small word list, so you can run everything offline. |
| `Models.cs`, `Chunker.cs` | `Chunk`, `Hit`, `Turn`, and the cutting at paragraph breaks. Every piece keeps its article's title. |
| `Indexer.cs` | Cut, embed and store the articles of one tenant. Safe to run again. |
| `Sql.cs`, `PgStores.cs` | All the SQL in one file, and `PgStore`, which stores vectors and conversations in PostgreSQL. The tenant filter is part of the search query. |
| `KeywordRank.cs` | Chapter 7's word counting, so `compare` can show it next to meaning search. |
| `PromptBuilder.cs` | Instructions, saved history, then fenced pieces and the question last (the simple form of chapter 7's packer), and the `Fence`. |
| `Samples.cs`, `Chat.cs`, `Program.cs` | The sample reader, the chat adapter, and the commands `compare`, `init`, `index`, `search` and `ask`. |
| `tests/` | Checks the maths, chunking, stores, SQL text, prompt and samples. No network, no database, no Ollama. |

The files in `samples/` are made up for the book: seven help articles in `kb/` (for everyone), one article in `kb-globex/` (for the tenant `globex` only), and the instructions in `system.txt`.

## Set up your machine

You need the .NET 10 SDK, Docker, and Ollama with two models. `compare` and the tests need no database. The `init`, `index`, `search` and `ask` commands need PostgreSQL with pgvector, which the chapter 2 workbench runs for you.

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
   cd ch08-meaning-search/final/MeaningSearch
   ```

2. **See meaning beat keywords, with no database and no model.** The toy embedder is a small word list. It lets you see the idea offline.

   ```bash
   SEARCH_EMBEDDER=toy dotnet run -- compare "Why was I charged twice?"
   ```

   Expected:

   ```text
   Question: Why was I charged twice?
   Keyword ranking (counts shared words):
     (nothing found)
   Meaning ranking (compares vectors):
     1. invoice-errors#0  Fix an incorrect invoice  (score 0.964)
     2. export-limits#1  Export your data and its limits  (score 0.255)
     3. export-limits#2  Export your data and its limits  (score 0.223)
   ```

   No article contains the word "charged", so counting words finds nothing. The toy knows that "charged" and "invoice" mean about the same thing. Try `I cannot log in to my account` too.

   On Windows PowerShell, set the variable first: `$env:SEARCH_EMBEDDER="toy"`.

3. **Do it with a real embedding model.** Ollama must be running with `nomic-embed-text`.

   ```bash
   dotnet run -- compare "Why was I charged twice?"
   ```

   Expected: the keyword ranking is empty again, and `invoice-errors#0` is first in the meaning ranking. The scores are different from the toy's, and a real model gives non-zero scores to everything. Look at how far apart the first and the last are.

4. **Create the tables.**

   ```bash
   dotnet run -- init
   ```

   Expected: `Tables created for vectors of size 768.` This **drops and recreates** the `helpdesk.chunks` table. Run it again whenever you change the embedding model.

5. **Index two tenants.**

   ```bash
   dotnet run -- index acme
   dotnet run -- index globex
   ```

   Expected: `Stored 12 pieces for acme (12 in the database).` and `Stored 13 pieces for globex (13 in the database).` Globex has one extra article that only it can see. Run `index acme` again: the count stays at 12, because pieces are replaced, not added.

6. **Search for one tenant.**

   ```bash
   dotnet run -- search acme "How do I set up SSO?"
   ```

   Expected: three lines, with `sso-setup#0` at or near the top. Each line shows the piece, its title and the similarity.

7. **Check that tenants are kept apart.**

   ```bash
   dotnet run -- search globex "Can we use our own domain name?"
   dotnet run -- search acme "Can we use our own domain name?"
   ```

   Expected: the first lists `globex-custom-domain#0`. The second never does, even though it would be the best match: acme's search does not look at globex's rows.

8. **Ask, and keep the conversation.**

   ```bash
   dotnet run -- ask acme chat-1 "How do I set up SSO?"
   dotnet run -- ask acme chat-1 "And what if the test fails?"
   ```

   Expected: an answer, then `[history turns used: 0]` for the first and `[history turns used: 2]` for the second, and a list of sources. Look at what was saved:

   ```bash
   docker compose -f ../../../ch02-workbench/compose.yaml exec postgres psql -U helpdesk -d helpdesk -c "select tenant, conversation_id, role, left(body, 50) from helpdesk.messages order by id;"
   ```

   Expected: four rows: two questions and two answers, for `acme` and `chat-1`. Only the question and the answer are saved, not the articles.

9. **Run the tests.**

   ```bash
   cd ../../tests/MeaningSearch.Tests && dotnet test
   ```

   Expected: all pass in a few seconds, without PostgreSQL or Ollama running.

10. **Do the lab.** Open `start/MeaningSearch/Stores.cs`. `Search` is a `TODO`. Write it using section 8.10 of the book, then:

   ```bash
   cd ../../tests/MeaningSearch.Tests && dotnet test -p:Lab=start
   ```

   Expected: the store tests and the sample test fail before your change and pass after it.

## Check your work

- [ ] `compare` with the toy: keyword ranking finds nothing, meaning ranking finds `invoice-errors`
- [ ] `index acme` stores 12 pieces, and running it again does not add more
- [ ] A search for `acme` never returns `globex-custom-domain`
- [ ] `ask` twice in one conversation shows `history turns used: 0`, then `2`
- [ ] `helpdesk.messages` holds your questions and the answers
- [ ] Tests pass for `start` (after your change) and for `final`
- [ ] You can say why the tenant filter is part of the SQL query, and why you must re-index after changing the embedding model

## Troubleshooting

| Problem | Fix |
| --- | --- |
| `extension "vector" is not available` or `type "vector" does not exist` | The database is not the pgvector image. Use the workbench: `docker compose up -d postgres` in `ch02-workbench`. After an upgrade you may need `docker compose down -v` first (this deletes data). |
| `expected 768 dimensions, not 5` (or the reverse) | The table was made for a different embedding size. Run `init` again with the same `SEARCH_EMBEDDER` you will use for `index`. |
| `model "nomic-embed-text" not found` | Run `ollama pull nomic-embed-text`. |
| Search returns nothing | You have not run `index <tenant>` for that tenant, or the tenant name is spelled differently. |
| Scores look strange or all similar | Check that the same model made the documents and the question. After changing the model, run `init` and `index` again. |
| `Connection refused` on `localhost:11434` | Ollama is not running. Start the Ollama app, or run `ollama serve`. |
| `dotnet test` cannot find the project | Run it from `ch08-meaning-search/tests/MeaningSearch.Tests`. |
| `../../samples` not found | Run from the folder shown in step 1, or set `SEARCH_SAMPLES` to the full path of `samples`. |
| `Failed to connect to 127.0.0.1:5432` | PostgreSQL is not running or the login differs. Run `docker compose up -d postgres` in `ch02-workbench`, and check `SEARCH_DB`. |

## Settings

| Variable | Default | Meaning |
| --- | --- | --- |
| `SEARCH_EMBEDDER` | `model` | `model` uses the embedding model. `toy` uses the word list. |
| `SEARCH_EMBED_MODEL` | `nomic-embed-text` | The embedding model. |
| `SEARCH_DIMENSIONS` | `768` | Numbers per vector. Must match the model. |
| `SEARCH_DOC_PREFIX`, `SEARCH_QUERY_PREFIX` | `search_document: `, `search_query: ` | Prefixes that `nomic-embed-text` expects. Set both to empty for models that need none. |
| `SEARCH_CHAT_MODEL` | `gemma3:4b` | The chat model for `ask`. |
| `SEARCH_CHUNK_CHARS` | `600` | The most characters in a piece, when paragraphs can be joined. |
| `SEARCH_TOP_K` | `3` | How many pieces a search returns. |
| `SEARCH_SAMPLES` | the `samples` folder | Where the articles are read from. |
| `SEARCH_DB` | `Host=localhost;Port=5432;Database=helpdesk;Username=helpdesk;Password=helpdesk-local-only` | The database (the local-only defaults from the workbench `.env`). |
| `SEARCH_ENDPOINT` | `http://localhost:11434/v1` | The model server. |

## Draft status

Version `ch08-v0.1`. The maths, chunking, in-memory stores, SQL text, prompt builder and samples were checked by reading and against the Java twin of this code. The SQL itself, the Npgsql calls, the Microsoft.Extensions.AI calls and the tests are checked when you run them against PostgreSQL and Ollama, and the .NET code was not compiled by the author before this draft. Package versions float until the version freeze.
