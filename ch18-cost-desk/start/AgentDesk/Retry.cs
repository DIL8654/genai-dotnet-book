using System.Net.Http;
using System.Net.Sockets;
using System.Reflection;

namespace AgentDesk;

/// <summary>A failed model call, with the HTTP status when there was one (0 when there was no answer at all, such as a refused connection).</summary>
public sealed class ModelCallException(int status, string message, Exception? inner = null) : Exception(message, inner)
{
    public int Status { get; } = status;
}

/// <summary>
/// When to try a model call again, and how long to wait. THE LAB of this chapter.
///
/// A failed call is one of two kinds. Some failures go away if you wait: the server is busy or restarting, or the network
/// dropped. Others will fail again however often you ask: a wrong key, a wrong model name, a request that is too large.
/// Retrying the second kind only wastes time and money. Write the two rules.
///
/// IsTransient(status): the status of the failed call (0 means no answer at all: the connection failed or timed out).
///   true for:  0, 408 (timeout), 429 (too many requests), and every status from 500 to 599
///   false for every other status (400, 401, 403, 404, 422 ...) and for -1 (we could not tell what happened)
///
/// DelayMillis(attempt): how long to wait after the attempt that just failed. attempt 1 is the first call.
///   the wait doubles each time: BaseMillis after attempt 1, 2 * BaseMillis after attempt 2, 4 * BaseMillis after attempt 3 ...
///   and it never goes above CapMillis (for any attempt, however large)
///   attempt below 1: 0
/// </summary>
/// <param name="MaxAttempts">The most calls for one request, the first call included.</param>
public sealed record RetryPolicy(int MaxAttempts, long BaseMillis, long CapMillis)
{
    public static bool IsTransient(int status) =>
        status == 0 || status == 408 || status == 429 || (status >= 500 && status <= 599);

    public long DelayMillis(int attempt)
    {
        if (attempt < 1) return 0;
        long delay = BaseMillis;
        for (int i = 1; i < attempt; i++)
        {
            if (delay >= CapMillis) break;
            delay *= 2;
        }
        return Math.Min(delay, CapMillis);
    }
}

/// <summary>
/// A chat model that tries again when a call fails for a reason that can go away. It never retries a failure that will
/// repeat, and it never retries a budget stop. Put it OUTSIDE the budget, so that every retry is counted as a real call.
/// </summary>
public sealed class RetryingChat(IChat inner, RetryPolicy policy, Func<long, Task>? sleeper = null) : IChat
{
    private readonly Func<long, Task> _sleep = sleeper ?? (ms => Task.Delay((int)ms));

    public async Task<string> CompleteAsync(IReadOnlyList<Turn> messages)
    {
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                return await inner.CompleteAsync(messages);
            }
            catch (BudgetExceededException)
            {
                throw;
            }
            catch (Exception e) when (e is not OperationCanceledException || e is TaskCanceledException)
            {
                if (attempt >= policy.MaxAttempts || !RetryPolicy.IsTransient(StatusOf(e))) throw;
                await _sleep(policy.DelayMillis(attempt));
            }
        }
    }

    /// <summary>
    /// The HTTP status behind a failure: a <see cref="ModelCallException"/> says it, so does an <see cref="HttpRequestException"/>
    /// that has one. A network error or a timeout has no status (0). Other exceptions are asked for a status by the usual
    /// property names, and if there is none we cannot tell (-1), which is not retried.
    /// </summary>
    public static int StatusOf(Exception e)
    {
        Exception? t = e;
        for (int depth = 0; t is not null && depth < 8; depth++, t = t.InnerException)
        {
            if (t is ModelCallException m) return m.Status;
            if (t is HttpRequestException h) return h.StatusCode is { } code ? (int)code : 0;
            if (t is IOException or SocketException or TimeoutException or TaskCanceledException) return 0;
            foreach (string name in new[] { "Status", "StatusCode" })
            {
                PropertyInfo? p = t.GetType().GetProperty(name);
                if (p?.GetValue(t) is { } value && (value is int || value.GetType().IsEnum)) return Convert.ToInt32(value);
            }
        }
        return -1;
    }
}
