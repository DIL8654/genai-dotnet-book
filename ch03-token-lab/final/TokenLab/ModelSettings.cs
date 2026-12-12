namespace TokenLab;

/// <summary>
/// Where the models live. Defaults point at Ollama on your laptop, so nothing leaves your machine.
/// </summary>
public sealed record ModelSettings(Uri Endpoint, string ChatModel, string EmbeddingModel, string ApiKey)
{
    public static ModelSettings FromEnvironment() => new(
        Endpoint: new Uri(Env("TOKEN_LAB_ENDPOINT", "http://localhost:11434/v1")),
        ChatModel: Env("TOKEN_LAB_MODEL", "gemma3:4b"),
        // A separate model turns text into vectors. It cannot chat, and chat models cannot embed.
        EmbeddingModel: Env("TOKEN_LAB_EMBED_MODEL", "nomic-embed-text"),
        ApiKey: Env("TOKEN_LAB_API_KEY", "ollama"));

    private static string Env(string name, string fallback) =>
        Environment.GetEnvironmentVariable(name) is { Length: > 0 } value ? value : fallback;
}
