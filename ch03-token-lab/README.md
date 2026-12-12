# Chapter 3: Token Lab

**Goal:** see what a model sees. Build a small command-line tool that shows how text is split into tokens, finds which help-desk tickets mean the same as a question, and compares your token estimate with the number a model reports.

**Time:** about 60 minutes. **Book section:** chapter 3, sections 3.9 to 3.13.

## What the code does

```text
tokens   text or file ─► tokenizer ─► pieces, count, characters per token       (no model, runs offline)
similar  file + query ─► embedding model ─► vectors ─► cosine similarity ─► top 5 lines
usage    text ─► tokenizer estimate  +  chat model's own count ─► side by side
```

| File | What it really does |
| --- | --- |
| `Program.cs` | Reads the command, calls the right piece, prints the result. Creates the model client the same way chapter 1 did, plus an embedding generator. |
| `ModelSettings.cs` | Endpoint, chat model, embedding model and key from environment variables. Defaults point at Ollama on `localhost`. |
| `Tokens.cs` | Splits text into tokens with `Microsoft.ML.Tokenizers`, using an OpenAI-style tokenizer (`o200k_base`). Runs offline. |
| `TokenReport.cs` | Formats pieces with `\|` between them, the summary line and the estimate-versus-reported line. |
| `Similarity.cs` | `Cosine` (the angle between two vectors) and `Rank` (best matches first). Plain maths, no model. **This is the lab's gap in `start/`.** |
| `samples/tickets.txt` | 12 help-desk messages. Several say the same thing in different words, for the `similar` command. |
| `samples/languages.txt` | The same idea in English, Norwegian, code, JSON and emoji, to compare token counts. |
| `tests/` | Checks the maths and the report text. No model and no network needed. |

## Set up your machine

You need the .NET 10 SDK, Ollama (runs AI models on your laptop) and two models.

| Tool | macOS | Linux | Windows |
| --- | --- | --- | --- |
| the .NET 10 SDK | `brew install --cask dotnet-sdk` | download from https://dotnet.microsoft.com/download | download from https://dotnet.microsoft.com/download |
| Ollama | `brew install ollama` | `curl -fsSL https://ollama.com/install.sh \| sh` | installer from https://ollama.com/download |
| Chat model (3 GB, once) | `ollama pull gemma3:4b` | same | same |
| Embedding model (270 MB, once) | `ollama pull nomic-embed-text` | same | same |

The embedding model is a different kind of model. It does not chat. It turns text into a list of numbers. Chapter 2's `./setup.sh --models` pulls both if you already ran it.

Check:

```bash
dotnet --version        # 10.x
ollama --version
ollama list            # shows gemma3:4b and nomic-embed-text
```

If Ollama is not running, start the Ollama app, or run `ollama serve` in a second terminal. No account, API key or credit card is needed.

## Steps

1. **Count tokens (no model needed).**

   ```bash
   cd final/TokenLab
   dotnet run -- tokens ../../samples/languages.txt
   ```

   Expected: each line shown split by `|`, then a summary such as `14 tokens, 52 characters, 3.7 characters per token`. Compare the English line with the Norwegian one, and with the code and JSON.

2. **Find tickets by meaning.**

   ```bash
   dotnet run -- similar ../../samples/tickets.txt I cannot log in
   ```

   Expected: five lines with scores between 0 and 1. The password and sign-in tickets should be on top, even though they share few words with the query. Try `Why is my bill wrong?` and `The app keeps crashing`.

3. **Compare with the model's own count.**

   ```bash
   dotnet run -- usage "Why is my invoice wrong?"
   ```

   Expected: a line like `estimate 7, model reported 21: off by 14 (67%)`. The model counts hidden chat-template tokens too.

4. **Run the tests.**

   ```bash
   cd ../../tests/TokenLab.Tests
   dotnet test
   ```

   Expected: all pass, without Ollama running.

5. **Do the lab.** Open `start/TokenLab/Similarity.cs`. `Cosine` is a `TODO`. Write it using section 3.11 of the book, then:

   ```bash
   dotnet test -p:Lab=start
   ```

   Expected: the cosine tests fail before your change and pass after it.

## Check your work

- [ ] `tokens` shows Norwegian and code using more tokens per character than English
- [ ] `similar` puts the password and sign-in tickets above the invoice tickets
- [ ] `usage` prints an estimate and a model count that are close but not equal
- [ ] Tests pass for `start` (after your change) and `final`
- [ ] You can say why the estimate and the model's count differ

## Troubleshooting

| Problem | Fix |
| --- | --- |
| `Connection refused` on `localhost:11434` | Ollama is not running. Start the Ollama app, or run `ollama serve`. |
| `model "nomic-embed-text" not found` | `ollama pull nomic-embed-text` |
| `similar` fails but `tokens` works | `tokens` needs no model. Check that Ollama is running and the embedding model is pulled. |
| `usage` shows a big gap | Expected. Ollama adds hidden chat-template tokens, and gemma splits text differently from the OpenAI-style tokenizer used here. |
| First call is slow | The model loads into memory on first use. Later calls are faster. |
| `dotnet` cannot find `Microsoft.ML.Tokenizers.Data.O200kBase` | Run `dotnet restore` with internet access. The tokenizer needs its data package. |

## Use a different model (optional)

Any OpenAI-compatible endpoint works. Set the endpoint, chat model, embedding model and key:

```bash
export TOKEN_LAB_ENDPOINT=<endpoint>
export TOKEN_LAB_MODEL=<a chat model name>
export TOKEN_LAB_EMBED_MODEL=<an embedding model name>
export TOKEN_LAB_API_KEY=<your key>
```

A cloud model receives your text. Check that your organisation allows that. Vectors from different embedding models cannot be compared.

## Draft status

Version `ch03-v0.1`. The tests' logic was checked without the framework packages; the package-specific code (tokenizer, embedding and usage calls) is checked when you run it. Package versions float until the version freeze.
