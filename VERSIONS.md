# Versions used in this repository (frozen)

Every NuGet package is pinned to the exact version that the chapters were tested with. Update one package at a time,
then run the tests of every chapter you care about.

| Package | Version |
| --- | --- |
| Microsoft.Extensions.AI | 10.11.1 |
| Microsoft.Extensions.AI.OpenAI | 10.11.1 |
| Microsoft.ML.Tokenizers | 3.0.0 |
| Microsoft.ML.Tokenizers.Data.O200kBase | 3.0.0 |
| Microsoft.NET.Test.Sdk | 17.14.2 |
| Npgsql | 9.0.5 |
| PdfPig | 0.1.16 |
| Polly.Core | 8.9.1 |
| xunit.runner.visualstudio | 3.1.5 |
| xunit.v3 | 3.2.2 |

More than one version in a row means that some chapters use an older version. Run the script again to see why.

## Toolchain

- .NET SDK 10 (`net10.0`), C# 14. Container images `mcr.microsoft.com/dotnet/sdk:10.0` and `mcr.microsoft.com/dotnet/runtime:10.0`.
- PostgreSQL with pgvector: image `pgvector/pgvector:pg17`.
- Ollama models: `gemma3:4b` (chat) and `nomic-embed-text` (embeddings).

## Floating on purpose

- The container image tags above follow a major version (`10.0`, `pg17`). For a reproducible release, pin the digest with `docker buildx imagetools inspect <image>` and write it as `image@sha256:...`.
- The Ollama model names have no version. Record the digest that `ollama show <model>` prints when you run the evaluation for a release.
