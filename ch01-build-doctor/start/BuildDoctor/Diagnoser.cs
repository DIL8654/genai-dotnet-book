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

        // TODO (lab step 3): build the messages, set the options and stream the answer.
        // See chapter 1, section 1.10, or ../final for the finished code.
        await Task.CompletedTask;
        _ = log;
        yield break;
    }
}
