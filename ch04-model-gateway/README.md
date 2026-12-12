# Chapter 4: Model Gateway

**Goal:** build the one place in your code that talks to models. It keeps conversation history (models remember nothing), streams answers, times out slow calls, retries the failures worth retrying, and switches provider by configuration only.

**Time:** about 75 minutes. **Book section:** chapter 4, sections 4.7 to 4.14.

## What the code does

```text
your code ─► Gateway ─────────────────────► provider adapter ─► Ollama / OpenAI / Claude / Gemini
             timeout per attempt              (chosen by config)
             retry with backoff + jitter      turns library errors
             streaming: retry only before     into one error type
             the first token
```

| File | What it really does |
| --- | --- |
| `Program.cs` | Reads the command and options. Builds the model client from the chosen provider, adds the gateway, keeps the conversation history, streams the reply. |
| `Providers.cs` | Reads `providers.json`. Picks a provider by name, checks it is complete, and reads its API key from an environment variable. |
| `ResilientChatClient.cs` | The gateway. Wraps any `IChatClient` with a timeout per attempt and retries with backoff and jitter, using Polly. Streaming retries only until the first token. |
| `TransientErrors.cs` | Decides which failures are worth retrying. **This is the lab's gap in `start/`.** |
| `FlakyChatClient.cs` | Fails the first N calls on purpose (`--chaos=N`), so you can watch the retries. |
| `providers.json` | One entry per provider: endpoint, model, and the name of the environment variable that holds the key. |
| `tests/` | Checks which errors are retried, when retrying stops, and how provider settings are validated. Uses a scripted fake model, so there is no network and no waiting. |

## Set up your machine

You need the .NET 10 SDK, Ollama and the chat model. Cloud providers are optional.

| Tool | macOS | Linux | Windows |
| --- | --- | --- | --- |
| the .NET 10 SDK | `brew install --cask dotnet-sdk` | download from https://dotnet.microsoft.com/download | download from https://dotnet.microsoft.com/download |
| Ollama | `brew install ollama` | `curl -fsSL https://ollama.com/install.sh \| sh` | installer from https://ollama.com/download |
| Chat model (3 GB, once) | `ollama pull gemma3:4b` | same | same |

Check:

```bash
dotnet --version        # 10.x
ollama --version
ollama list            # shows gemma3:4b
```

**Optional: a cloud provider.** Create an API key in the provider's console, and put it in an environment variable in your terminal only. Never put a key in a file that you commit.

```bash
export ANTHROPIC_API_KEY=<your key>    # for claude
export OPENAI_API_KEY=<your key>       # for openai
export GEMINI_API_KEY=<your key>       # for gemini
```

Cloud calls cost money and send your text to another company. Everything in this chapter works with Ollama alone.

## Steps

1. **See the providers.**

   ```bash
   cd final/ModelGateway
   dotnet run -- providers
   ```

   Expected: four lines (ollama, openai, claude, gemini), with `*` next to the default.

2. **Ask a question.**

   ```bash
   dotnet run -- ask Why is my invoice wrong?
   ```

   Expected: the line `[ollama: gemma3:4b]`, then an answer that appears a few words at a time.

3. **Watch the retries.** Make the first two calls fail on purpose:

   ```bash
   dotnet run -- ask --chaos=2 Why is my invoice wrong?
   ```

   Expected: two lines like `[retry 1 in 500 ms after HttpRequestException: 503 Service Unavailable (chaos)]`, then the answer. The waits grow and have a random part. Now try `--chaos=5`: it gives up after 3 retries and shows the error.

4. **Have a conversation.**

   ```bash
   dotnet run -- chat
   ```

   Ask three questions in a row. After each answer, the line `[next call sends N messages, N characters]` grows. That is what "stateless" means. Type `exit` to stop.

5. **Switch provider by configuration (optional, needs a key).**

   ```bash
   dotnet run -- ask --provider=claude Why is my invoice wrong?
   ```

   Nothing in the code changes. Only the entry in `providers.json` does.

6. **Run the tests.**

   ```bash
   cd ../../tests/ModelGateway.Tests
   dotnet test
   ```

   Expected: all pass in a few seconds, without Ollama running.

7. **Do the lab.** Open `start/ModelGateway/TransientErrors.cs`. `IsTransient` is a `TODO`. Write it using section 4.8 of the book, then:

   ```bash
   dotnet test -p:Lab=start
   ```

   Expected: the retry tests fail before your change and pass after it.

## Check your work

- [ ] `ask` streams an answer from the local model
- [ ] With `--chaos=2` you see two retry lines on screen, then the answer
- [ ] With `--chaos=5` it gives up and shows the error
- [ ] In `chat`, the "next call sends N messages" line grows each turn
- [ ] Tests pass for `start` (after your change) and `final`
- [ ] You can say why a 400 error is not retried but a 503 is

## Troubleshooting

| Problem | Fix |
| --- | --- |
| `Connection refused` on `localhost:11434` | Ollama is not running. Start the Ollama app, or run `ollama serve`. This is a transient error, so the gateway retries it first and then reports it. |
| First answer takes a long time | The model is loading into memory. The first-token timeout is 60 seconds; raise it if your laptop is slow. |
| `no model yet` / `No model is set` | A provider still has the placeholder `<set a current model name>`. Set a real model name from the provider's documentation. |
| `needs an API key` | Export the key variable named in the message, in the same terminal. |
| `401` or `404` from a cloud provider | Wrong key or model name. The gateway does not retry these, on purpose. |
| The `ask` command prints nothing and exits | Put the question after `ask`, for example `ask Why is my invoice wrong?`. |

## Draft status

Version `ch04-v0.1`. The error-classification, provider-check and report logic was checked without the framework packages; the retry and streaming code and the provider calls are checked when you run it. Package versions float until the version freeze.
