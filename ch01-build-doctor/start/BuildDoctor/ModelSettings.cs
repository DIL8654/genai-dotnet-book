namespace BuildDoctor;

/// <summary>
/// Where the model lives and which one to use.
/// Defaults point at Ollama on your laptop, so nothing leaves your machine.
/// Override with environment variables to use another OpenAI-compatible endpoint.
/// </summary>
public sealed record ModelSettings(Uri Endpoint, string Model, string ApiKey)
{
    public static ModelSettings FromEnvironment() => new(
        // Ollama serves an OpenAI-compatible API under /v1.
        Endpoint: new Uri(Env("BUILD_DOCTOR_ENDPOINT", "http://localhost:11434/v1")),
        Model: Env("BUILD_DOCTOR_MODEL", "gemma3:4b"),
        // Ollama ignores the key, but the client library requires one.
        ApiKey: Env("BUILD_DOCTOR_API_KEY", "ollama"));

    private static string Env(string name, string fallback) =>
        Environment.GetEnvironmentVariable(name) is { Length: > 0 } value ? value : fallback;
}
