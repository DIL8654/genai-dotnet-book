using Microsoft.ML.Tokenizers;

namespace TokenLab;

/// <summary>
/// Splits text into tokens the way an OpenAI-family tokenizer (o200k_base) does.
/// Other models split differently, so treat the result as an estimate, not as a bill.
/// </summary>
public static class Tokens
{
    private static readonly Tokenizer Tokenizer = TiktokenTokenizer.CreateForModel("gpt-4o");

    /// <summary>The text of each token, in order.</summary>
    public static IReadOnlyList<string> Pieces(string text)
    {
        IReadOnlyList<int> ids = Tokenizer.EncodeToIds(text);
        // Decode one id at a time. A token that holds part of an emoji shows as a replacement character.
        return ids.Select(id => Tokenizer.Decode(new[] { id }) ?? "").ToList();
    }
}
