# Chapter 9: Ingest Desk

**Goal:** get real documents into the search index. You read Markdown, JSON and PDF files, cut them by their structure, tag each piece with a product, and keep the index honest: new files are added, changed files are replaced, unchanged files are skipped, and deleted files disappear.

**Time:** about 100 minutes. **Book section:** chapter 9, sections 9.8 to 9.15.

## What the code does

```text
inbox/*.md   ─► MarkdownLoader (headings, front matter) ┐
inbox/*.json ─► JsonLoader (one record = one section)   ├─► Section(title, text, product) ─► Chunker ─► embed ─► replaceSource
inbox/*.pdf  ─► PdfText ─► PdfCleaner (repair text)     ┘                                                       (one transaction)

Ingest: hash(recipe + file) same as stored? ─► skip   |  different ─► embed first, then replace all pieces of that file
        file in the database but not in the inbox ─► delete its pieces
```

| File | What it really does |
| --- | --- |
| `MarkdownLoader.cs` | Splits Markdown at `#`, `##`, `###` headings. A section's title is its heading path ("Export > Timing"). Reads the optional `product:` front matter. Ignores `#` inside code blocks. |
| `JsonLoader.cs` | Reads a JSON array of FAQ records with `System.Text.Json`. One record becomes one section: the question is the title, the answer is the text. |
| `PdfText.cs` | The only class that knows about PDF files. It asks PdfPig for the text of each page, in reading order. It cannot read scanned pages. |
| `PdfCleaner.cs` | Repairs PDF text: drops headers and footers, joins words split at the end of a line, joins wrapped lines. **`DropRepeatedLines` is the lab's gap in `start/`.** |
| `Loaders.cs` | Picks the loader by file extension, hashes the file, and finds the files for a tenant (`inbox/` plus `inbox-TENANT/`). |
| `Chunker.cs` | Packs the sentences of each section into pieces of at most `SEARCH_CHUNK_CHARS`, never cuts inside a sentence, and repeats a little of each piece at the start of the next (overlap). |
| `Ingest.cs` | Compares each file's hash with the stored one: add, replace, skip or remove. Embeds before it replaces, so a failing model leaves the old pieces in place. |
| `Stores.cs`, `Sql.cs`, `PgStores.cs` | The stores. `ReplaceSourceAsync` deletes the old pieces of a file and inserts the new ones in one transaction. Search filters by tenant, and optionally by product ("general" pieces match every product). `PgStore` also keeps the saved conversation. |
| `Embedders.cs`, `Vectors.cs` | From chapter 8, unchanged. |
| `PromptBuilder.cs`, `Chat.cs` | From chapter 8, unchanged: the prompt with fenced pieces, and the chat adapter. |
| `Models.cs`, `Program.cs` | The records (`Chunk`, `Section`, `Doc`, `Piece`, `Hit`, `Turn`) and the commands `chunks`, `init`, `ingest`, `search` and `ask`. |
| `tests/` | Checks loaders, cleaning, chunking, ingest, SQL text and samples. No network, no database, no Ollama. |

The files in `samples/` are made up for the book: seven Markdown articles and `faq.json` and `security-overview.pdf` in `inbox/` (for everyone), `globex-custom-domain.md` in `inbox-globex/` (for the tenant `globex` only), and `system.txt`. The FAQ has two products, `cloud` and `onprem`, with different answers to the same question.

## Set up your machine

You need the .NET 10 SDK, Docker, and Ollama with two models. The `chunks` command and the tests need no database and no model. The other commands need PostgreSQL with pgvector, which the chapter 2 workbench runs for you. The PDF reader (PdfPig) is downloaded by NuGet.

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
   cd ch09-ingest-desk/final/IngestDesk
   ```

2. **See how a Markdown file is cut.** No database and no model are needed.

   ```bash
   dotnet run -- chunks ../../samples/inbox/export-limits.md
   ```

   Expected: five pieces. The first has the title `Export your data and its limits`. The others have titles like `Export your data and its limits > Timing`, because each `##` heading starts a section and the heading path becomes the title.

3. **See how JSON becomes pieces.**

   ```bash
   dotnet run -- chunks ../../samples/inbox/faq.json
   ```

   Expected: six pieces, one per question. The title is the question, and the product is `cloud`, `onprem` or `general` for each.

4. **See what the PDF reader and the cleaner do.**

   ```bash
   dotnet run -- chunks ../../samples/inbox/security-overview.pdf
   ```

   Expected: about three pieces for the three pages. The text starts with `1. Data protection`. The header `Fjordline Security Overview Confidential` and the footer `Page 1 of 3` are gone, and "Euro-" and "pean" are joined into "European". If you see the header in the text, `DropRepeatedLines` is not doing its job.

5. **Create the tables.**

   ```bash
   dotnet run -- init
   ```

   Expected: `Tables created for vectors of size 768.` This **drops and recreates** the `chunks` and `sources` tables. Run it again whenever you change the embedding model.

   **If it says `size 5`, stop.** Your shell still has `SEARCH_EMBEDDER=toy` set from chapter 8. Run `env | grep SEARCH_`, then `unset SEARCH_EMBEDDER` (PowerShell: `Remove-Item Env:SEARCH_EMBEDDER`), and run `init` again. With the toy, every search gives strange scores such as 1.000.

6. **Ingest the first tenant.**

   ```bash
   dotnet run -- ingest acme
   ```

   Expected: `added 9` (nine files), `updated 0`, `unchanged 0`, `removed 0`, and about 24 pieces in the database. The count can differ by one or two because PDF text is not exactly the same on every system.

7. **Run it again.**

   ```bash
   dotnet run -- ingest acme
   ```

   Expected: `added 0`, `unchanged 9`. Nothing was embedded, so it is fast. The stored hash of each file matched.

8. **Change, add and remove a file.** Create a temporary article in the shared inbox, then change it, then delete it, running `ingest acme` after each step.

   ```bash
   printf -- '---\nproduct: cloud\n---\n# Temporary\n\nThis is a test article.\n' > ../../samples/inbox/temp.md
   dotnet run -- ingest acme      # added 1
   echo "More text." >> ../../samples/inbox/temp.md
   dotnet run -- ingest acme      # updated 1, unchanged 9
   rm ../../samples/inbox/temp.md
   dotnet run -- ingest acme      # removed 1
   ```

   Expected: the report says `added`, then `updated`, then `removed` for `temp.md`, and the piece count returns to what it was in step 6. No old pieces are left behind.

9. **Ingest the second tenant.**

   ```bash
   dotnet run -- ingest globex
   ```

   Expected: `added 10`. Globex has one extra article that only it can see.

10. **Search, and filter by product.**

    ```bash
    dotnet run -- search acme "How do I reset a password?"
    dotnet run -- search acme product=onprem "How do I reset a password?"
    ```

    Expected: the first search shows pieces from `faq.json` (both the `cloud` and the `onprem` answer) and `password-reset.md`. The second shows the `onprem` answer from `faq.json` and no `cloud` pieces. Pieces with product `general` are allowed for every product.

11. **Check that tenants are kept apart.**

    ```bash
    dotnet run -- search globex "Can we use our own domain name?"
    dotnet run -- search acme "Can we use our own domain name?"
    ```

    Expected: the first lists `globex-custom-domain.md`. The second never does.

12. **Ask about something that is only in the PDF.**

    ```bash
    dotnet run -- ask acme chat-1 "How long do you keep tickets after they are closed?"
    ```

    Expected: an answer that says 24 months, with `security-overview.pdf` in the sources. Before this chapter, no article knew this.

13. **Run the tests.**

    ```bash
    cd ../../tests/IngestDesk.Tests && dotnet test
    ```

    Expected: all pass in a few seconds, without PostgreSQL or Ollama running.

14. **Do the lab.** Open `start/IngestDesk/PdfCleaner.cs`. `DropRepeatedLines` only returns its input. Write it using section 9.10 of the book, then:

    ```bash
    cd ../../tests/IngestDesk.Tests && dotnet test -p:Lab=start
    ```

    Expected: three tests fail before your change and pass after it.

## Check your work

- [ ] `chunks` shows heading paths for Markdown, one piece per record for JSON, and clean text for the PDF
- [ ] `ingest acme` adds 9 files, and running it again skips all 9
- [ ] A changed file is `updated` and an old piece never survives; a deleted file is `removed`
- [ ] `search acme product=onprem ...` returns no `cloud` pieces
- [ ] A search for `acme` never returns `globex-custom-domain.md`
- [ ] `ask` about ticket retention finds `security-overview.pdf`
- [ ] Tests pass for `start` (after your change) and for `final`
- [ ] You can say why the hash includes the chunk size and the model, and why we embed before we replace

## Troubleshooting

| Problem | Fix |
| --- | --- |
| `extension "vector" is not available` or `type "vector" does not exist` | The database is not the pgvector image. Use the workbench: `docker compose up -d postgres` in `ch02-workbench`. |
| `relation "helpdesk.sources" does not exist` | You ran chapter 8's `init` earlier. Run this chapter's `init` once. |
| `column "product" does not exist` | Same cause: the `chunks` table is from chapter 8. Run `init` again. |
| `Bad JSON at position ...` | The JSON file is not valid, or it is not an array of records with `question` and `answer`. The message names the file and the record. |
| The PDF text is empty | The PDF is a scan (a picture of text). It needs OCR, which this chapter does not do. |
| The PDF text has the header in it | The header changes from page to page (for example, a chapter name). `DropRepeatedLines` only removes lines that repeat on at least half of the pages. |
| All scores are `1.000`, or results make no sense, or `init` said `size 5` | The toy embedder is on. Run `env | grep SEARCH_`, then `unset SEARCH_EMBEDDER`, then `init` and `ingest` again. Use a new conversation id for `ask`. |
| `expected 768 dimensions, not 5` (or the reverse) | The table was made for a different embedding size. Run `init` again with the same `SEARCH_EMBEDDER` you will use for `ingest`. |
| `model "nomic-embed-text" not found` | Run `ollama pull nomic-embed-text`. |
| `Connection refused` on `localhost:11434` | Ollama is not running. Start the Ollama app, or run `ollama serve`. |
| `dotnet test` cannot find the project | Run it from `ch09-ingest-desk/tests/IngestDesk.Tests`. |
| `../samples` not found | Run from the folder shown in step 1, or set `SEARCH_SAMPLES` to the full path of `samples`. |
| `Failed to connect to 127.0.0.1:5432` | PostgreSQL is not running or the login differs. Run `docker compose up -d postgres` in `ch02-workbench`, and check `SEARCH_DB`. |

## Settings

| Variable | Default | Meaning |
| --- | --- | --- |
| `SEARCH_EMBEDDER` | `model` | `model` uses the embedding model. `toy` uses the word list from chapter 8. |
| `SEARCH_EMBED_MODEL` | `nomic-embed-text` | The embedding model. |
| `SEARCH_DIMENSIONS` | `768` | Numbers per vector. Must match the model. |
| `SEARCH_DOC_PREFIX`, `SEARCH_QUERY_PREFIX` | `search_document: `, `search_query: ` | Prefixes that `nomic-embed-text` expects. |
| `SEARCH_CHAT_MODEL` | `gemma3:4b` | The chat model for `ask`. |
| `SEARCH_CHUNK_CHARS` | `600` | The most characters in a piece. A single sentence longer than this stays whole. |
| `SEARCH_OVERLAP_CHARS` | `100` | How much of the end of a piece is repeated at the start of the next one. Changing this or the chunk size re-indexes every file. |
| `SEARCH_TOP_K` | `3` | How many pieces a search returns. |
| `SEARCH_SAMPLES` | `../samples` | Where the inbox folders are read from. |
| `SEARCH_DB` | `Host=localhost;Port=5432;Database=helpdesk;Username=helpdesk;Password=helpdesk-local-only` | The database (the local-only defaults from the workbench `.env`). |
| `SEARCH_ENDPOINT` | `http://localhost:11434/v1` | The model server. |

## Draft status

Version `ch09-v0.1`. The loaders, the PDF cleaner, the chunker, the ingest logic, the in-memory store, the SQL text and the samples were checked by reading and against the Java twin of this code (whose checks ran: 43 passed, and `start` fails 3 as the lab should). The .NET code was not compiled for this draft. The PDF reader (PdfPig), the SQL itself, the transaction and the model calls are checked when you run them. Package versions float until the version freeze. If `dotnet build` shows an error, send it to the author: it is a bug in the draft.
