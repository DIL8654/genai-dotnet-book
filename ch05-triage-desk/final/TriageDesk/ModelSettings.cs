namespace TriageDesk;

/// <summary>
/// Where the models live and which ones to use. Defaults point at Ollama on your laptop.
/// Two models: any chat model for typed output, and one that supports tools for the tool loop.
/// </summary>
public sealed record ModelSettings(Uri Endpoint, string Model, string ToolModel, string ApiKey, int MaxSteps)
{
    public static ModelSettings FromEnvironment() => new(
        Endpoint: new Uri(Env("TRIAGE_ENDPOINT", "http://localhost:11434/v1")),
        Model: Env("TRIAGE_MODEL", "gemma3:4b"),
        // gemma3 does not support tools. llama3.2 does.
        ToolModel: Env("TRIAGE_TOOL_MODEL", "llama3.2:3b"),
        ApiKey: Env("TRIAGE_API_KEY", "ollama"),
        // The most tool steps one reply may take before we stop it.
        MaxSteps: int.Parse(Env("TRIAGE_MAX_STEPS", "5")));

    private static string Env(string name, string fallback) =>
        Environment.GetEnvironmentVariable(name) is { Length: > 0 } value ? value : fallback;
}
