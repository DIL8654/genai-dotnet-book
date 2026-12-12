using System.Text.Json;

namespace ModelGateway;

/// <summary>One place a model can live: where, which model, and which environment variable holds its key.</summary>
public sealed record Provider(string Name, string Endpoint, string Model, string? ApiKeyEnv)
{
    /// <summary>Fails early, with a message that says what to change, instead of a confusing error from the network.</summary>
    public void Validate()
    {
        if (Model.TrimStart().StartsWith('<'))
            throw new InvalidOperationException(
                $"Provider '{Name}' has no model yet. Open providers.json and set a real model name.");
        if (!Uri.TryCreate(Endpoint, UriKind.Absolute, out _))
            throw new InvalidOperationException($"Provider '{Name}' has an invalid endpoint: {Endpoint}");
    }

    /// <summary>The key, read from the environment. Keys never live in the file. Local models need none.</summary>
    public string ApiKey(Func<string, string?> environment)
    {
        if (ApiKeyEnv is null) return "ollama"; // Ollama ignores the key, but the client library requires one.
        string? key = environment(ApiKeyEnv);
        if (string.IsNullOrWhiteSpace(key))
            throw new InvalidOperationException(
                $"Provider '{Name}' needs an API key. Set the environment variable {ApiKeyEnv}.");
        return key;
    }
}

/// <summary>The contents of providers.json.</summary>
public sealed record ProviderFile(string Default, IReadOnlyList<Provider> Providers)
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    public static ProviderFile Parse(string json) =>
        JsonSerializer.Deserialize<ProviderFile>(json, Json)
        ?? throw new InvalidOperationException("providers.json is empty.");

    public static ProviderFile Load(string path) => Parse(File.ReadAllText(path));

    /// <summary>The provider with this name, or the default one when no name is given.</summary>
    public Provider Select(string? name)
    {
        name ??= Default;
        return Providers.FirstOrDefault(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException(
                $"Unknown provider '{name}'. Choose one of: {string.Join(", ", Providers.Select(p => p.Name))}.");
    }
}
