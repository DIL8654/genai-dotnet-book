using System.Runtime.CompilerServices;
using Microsoft.Extensions.AI;

namespace BuildDoctor;

/// <summary>
/// Turns a raw build log into an explanation, streamed piece by piece.
/// Depends only on IChatClient, so tests can pass a fake and the app can
/// pass any real provider.
/// </summary>
public sealed class Diagnoser(IChatClient chat, int maxLines = 200)
{
    public async IAsyncEnumerable<string> ExplainAsync(
        string rawLog, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        // 1. Prepare the data: keep the end of the log, then hide secrets.
        string log = SecretMasker.Hide(LogTrimmer.KeepLast(rawLog, maxLines));

        // 2. Build the request: instructions plus one user message.
        List<ChatMessage> messages =
        [
            new(ChatRole.System, Prompts.Instructions),
            new(ChatRole.User, Prompts.ForLog(log)),
        ];

        // 3. Settings: low temperature for steady answers, and a cap on length (and cost).
        var options = new ChatOptions { Temperature = 0.2f, MaxOutputTokens = 600 };

        // 4. Stream the answer as it is generated.
        await foreach (ChatResponseUpdate update in
                       chat.GetStreamingResponseAsync(messages, options, cancellationToken))
        {
            if (!string.IsNullOrEmpty(update.Text))
            {
                yield return update.Text;
            }
        }
    }
}
