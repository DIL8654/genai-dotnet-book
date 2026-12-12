using System.ClientModel;
using Polly.Timeout;

namespace ModelGateway;

/// <summary>Decides which failures are worth trying again.</summary>
public static class TransientErrors
{
    /// <summary>
    /// Status codes that usually clear up by themselves: request timeout, too many requests,
    /// and the server-side errors 500, 502, 503 and 504.
    /// </summary>
    public static bool IsTransientStatus(int status) => status is 408 or 429 or 500 or 502 or 503 or 504;

    /// <summary>
    /// True when trying again can help. A wrong key (401), a wrong model (404) or a bad request (400)
    /// will fail the same way every time, so retrying only wastes time and money.
    /// </summary>
    public static bool IsTransient(Exception error) => error switch
    {
        TimeoutRejectedException => true,                                      // our own timeout fired
        ClientResultException e => IsTransientStatus(e.Status),                // the OpenAI client library
        HttpRequestException { StatusCode: { } code } => IsTransientStatus((int)code),
        HttpRequestException => true,                                          // no status: connection refused or reset
        IOException => true,
        TimeoutException => true,
        _ => false,                                                            // includes the caller cancelling
    };
}
