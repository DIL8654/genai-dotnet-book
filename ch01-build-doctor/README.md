# Chapter 1: Build Doctor

**Goal:** build a small command-line tool that reads a failing build log and explains the cause and a likely fix, using a model that runs on your laptop.

**Time:** about 45 minutes. **Book section:** chapter 1, sections 1.4 to 1.6.

## What the code does

```text
failing build log ─► LogTrimmer ─► SecretMasker ─► Prompts ─► IChatClient ─► answer, streamed
                    keep last 200   hide tokens     instructions   local model
                    lines           and passwords   + the log      via Ollama
```

| File | What it really does |
| --- | --- |
| `Program.cs` | Reads the log file named on the command line, creates the model client, prints the answer as it streams in. |
| `ModelSettings.cs` | Reads the endpoint, model name and key from environment variables. Defaults point at Ollama on `localhost`, so nothing leaves your machine. |
| `LogTrimmer.cs` | Keeps only the last 200 lines, because errors are near the end and a model can read only so much. Adds a note saying how many lines were removed. |
| `SecretMasker.cs` | Replaces passwords, tokens, bearer headers, GitHub tokens and AWS key ids with `***` before anything is sent. |
| `Prompts.cs` | The instructions (system prompt) and the user message. The log sits between `<build-log>` markers so it is treated as data. |
| `Diagnoser.cs` | Ties it together: trim, mask, build the messages, call the model with temperature 0.2 and a 600-token cap, and stream the reply. |
| `tests/` | Checks trimming, masking and the model call, using `FakeChatClient` instead of a real model. Free, fast, same result every time. |

## Set up your machine

You need three tools: the .NET 10 SDK, Ollama (runs the AI model on your laptop) and one model.

| Tool | macOS | Linux | Windows |
| --- | --- | --- | --- |
| the .NET 10 SDK | `brew install --cask dotnet-sdk` | download from https://dotnet.microsoft.com/download | download from https://dotnet.microsoft.com/download |
| Ollama | `brew install ollama` | `curl -fsSL https://ollama.com/install.sh \| sh` | installer from https://ollama.com/download |
| Model (3 GB, once) | `ollama pull gemma3:4b` | same | same |

Check each one:

```bash
dotnet --version   # `dotnet --version` shows `10.x`
ollama --version             # prints a version
ollama list                  # shows gemma3:4b
```

If Ollama is not running, start the Ollama app, or run `ollama serve` in a second terminal.
No account, API key or credit card is needed for this chapter.

Chapter 2 sets up the full workbench with one script. For this chapter, these three are enough.

## Steps

1. **Run the finished version first**, so you know what "done" looks like:

   ```bash
   cd final/BuildDoctor
   dotnet run -- ../../samples/failing-build.log
   ```

   Expected: three sections, `Cause`, `Fix` and `Confidence`, printed a few words at a time. The model should name the missing package `Helpdesk.Contracts`. The wording changes between runs; the shape should not.

2. **Look at what was sent.** Open `samples/failing-build.log`. Line 3 holds a token. Run the tests and see that it never reaches the model:

   ```bash
   cd ../../tests/BuildDoctor.Tests
   dotnet test
   ```

   Expected: all tests pass.

3. **Build it yourself.** Open `start/BuildDoctor/Diagnoser.cs`. Steps 2 to 4 are a `TODO`. Write them using section 1.6 of the book, then check your work:

   ```bash
   dotnet test -p:Lab=start
   ```

   Expected: the two `DiagnoserTests` fail before your change and pass after it.

4. **Try your own log.** Break one of your own builds on purpose, save the output and run Build Doctor on it.

## Check your work

- [ ] `dotnet test` and `dotnet test -p:Lab=start` both pass
- [ ] Build Doctor explains the sample log and names the missing package
- [ ] You can point to the line in the code where secrets are removed

## Troubleshooting

| Problem | Fix |
| --- | --- |
| `Connection refused` on `localhost:11434` | Ollama is not running. Start the Ollama app, or run `ollama serve`. |
| `model "gemma3:4b" not found` | Run `ollama pull gemma3:4b`, or set `BUILD_DOCTOR_MODEL` to a model you have (`ollama list`). |
| The answer is slow | The first call loads the model into memory. Later calls are faster. |

## Use a different model (optional)

Any OpenAI-compatible endpoint works. Set three environment variables, for example for OpenAI:

```bash
export BUILD_DOCTOR_ENDPOINT=https://api.openai.com/v1
export BUILD_DOCTOR_MODEL=<a current model name>
export BUILD_DOCTOR_API_KEY=<your key>
```

A cloud model receives your (masked) log. Check that your organisation allows that before you send real build output. Chapter 4 covers providers properly.

## Draft status

Version `ch01-v0.1`. Package versions use floating ranges (`10.*`) until the version freeze, when they are pinned.
