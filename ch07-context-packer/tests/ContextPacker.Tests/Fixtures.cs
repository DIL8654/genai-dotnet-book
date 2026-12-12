using System.Runtime.CompilerServices;
using PromptPacker;

namespace PromptPacker.Tests;

/// <summary>Small helpers so each test reads in one line.</summary>
internal static class Fixtures
{
    public static Turn User(string text) => new(Role.User, text);
    public static Turn Assistant(string text) => new(Role.Assistant, text);

    /// <summary>A text of exactly <paramref name="tokens"/> tokens by our estimate (four characters each).</summary>
    public static string Text(int tokens) => new('x', tokens * 4);

    /// <summary>A turn that costs exactly <paramref name="tokens"/> tokens including the per-message overhead.</summary>
    public static Turn UserOf(int tokens) => User(Text(tokens - Tokens.PerMessage));
    public static Turn AssistantOf(int tokens) => Assistant(Text(tokens - Tokens.PerMessage));

    /// <summary>The samples folder of this chapter, found from this source file, so tests run from any directory.</summary>
    public static string SamplesDir([CallerFilePath] string here = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", "..", "samples"));

    /// <summary>A model that records what it was sent and returns a fixed answer.</summary>
    public sealed class FakeChat(string reply) : IChat
    {
        public List<IReadOnlyList<Turn>> Calls { get; } = [];

        public Task<string> CompleteAsync(IReadOnlyList<Turn> messages, CancellationToken cancellationToken = default)
        {
            Calls.Add(messages);
            return Task.FromResult(reply);
        }
    }

    /// <summary>A summarizer that needs no model. It records what it was given.</summary>
    public sealed class FakeSummarizer : ISummarizer
    {
        public IReadOnlyList<Turn>? Seen { get; private set; }
        public string? Previous { get; private set; }
        public bool Fail { get; set; }

        public Task<string> SummarizeAsync(string previousSummary, IReadOnlyList<Turn> older, CancellationToken cancellationToken = default)
        {
            if (Fail) throw new InvalidOperationException("model down");
            Previous = previousSummary;
            Seen = older;
            return Task.FromResult("SUMMARY");
        }
    }
}
