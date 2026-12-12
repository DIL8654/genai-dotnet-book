using Microsoft.Extensions.AI;

namespace MeaningSearch;

/// <summary>
/// Turns text into a vector. Documents and questions are embedded in two ways, because some models are
/// trained to expect a different prefix for each. Vectors from different models can never be compared.
/// </summary>
public interface IEmbedder
{
    Task<float[]> EmbedDocumentAsync(string text);
    Task<float[]> EmbedQueryAsync(string text);

    /// <summary>How many numbers each vector has. The database column must have the same size.</summary>
    int Dimension { get; }
}

/// <summary>
/// A toy that fakes meaning with a hand-made word list, so you can see the mechanics offline.
/// Words that mean about the same thing count towards the same dimension. It is NOT how a real model works:
/// a real model learns thousands of such directions from data, and needs no list.
/// </summary>
public sealed class ToyEmbedder : IEmbedder
{
    internal static readonly string[] Concepts = ["access", "billing", "export", "problem", "other"];

    private static readonly Dictionary<string, string> WordToConcept = new()
    {
        ["login"] = "access", ["log"] = "access", ["sign"] = "access", ["signin"] = "access", ["password"] = "access",
        ["authentication"] = "access", ["locked"] = "access", ["access"] = "access", ["sso"] = "access",
        ["enter"] = "access", ["membership"] = "access",
        ["invoice"] = "billing", ["invoices"] = "billing", ["billing"] = "billing", ["charged"] = "billing",
        ["refund"] = "billing", ["payment"] = "billing", ["seats"] = "billing", ["price"] = "billing",
        ["export"] = "export", ["download"] = "export", ["backup"] = "export", ["zip"] = "export",
        ["csv"] = "export", ["data"] = "export",
        ["error"] = "problem", ["fails"] = "problem", ["failing"] = "problem", ["failed"] = "problem",
        ["broken"] = "problem", ["cannot"] = "problem", ["problem"] = "problem", ["wrong"] = "problem", ["issue"] = "problem",
    };

    public int Dimension => Concepts.Length;

    public Task<float[]> EmbedDocumentAsync(string text) => Task.FromResult(Embed(text));
    public Task<float[]> EmbedQueryAsync(string text) => Task.FromResult(Embed(text));

    /// <summary>The same maths without a Task, for tests and for the lab-free parts of the code.</summary>
    public static float[] Embed(string text)
    {
        var v = new float[Concepts.Length];
        foreach (string word in System.Text.RegularExpressions.Regex.Split(text.ToLowerInvariant(), "[^a-z]+"))
        {
            if (word.Length < 3) continue;
            string concept = WordToConcept.GetValueOrDefault(word, "other");
            // Everyday words count for little. Words from the list count for a lot.
            v[Array.IndexOf(Concepts, concept)] += concept == "other" ? 0.1f : 1f;
        }
        return v;
    }
}

/// <summary>The adapter to Microsoft.Extensions.AI. It adds the prefixes that some models (such as nomic-embed-text) expect.</summary>
public sealed class GeneratorEmbedder(
    IEmbeddingGenerator<string, Embedding<float>> generator, string documentPrefix, string queryPrefix, int dimension) : IEmbedder
{
    public int Dimension => dimension;

    public Task<float[]> EmbedDocumentAsync(string text) => EmbedAsync(documentPrefix + text);
    public Task<float[]> EmbedQueryAsync(string text) => EmbedAsync(queryPrefix + text);

    private async Task<float[]> EmbedAsync(string text)
    {
        GeneratedEmbeddings<Embedding<float>> result = await generator.GenerateAsync([text]);
        return result[0].Vector.ToArray();
    }
}
