namespace AgentDesk;

/// <summary>A run used more than its budget. The message says which limit it hit, in words a customer-facing text can use.</summary>
public sealed class BudgetExceededException(string reason) : Exception(reason);

/// <summary>
/// What ONE run may spend: model calls, characters sent to the model, and time. The agent loop has a step limit, but a
/// team makes many loops, and one question can quietly cost ten times what you expect. A budget is the limit for the whole
/// run, not for one part of it. <see cref="Charge"/> is called before every model call. If the call would go over a limit,
/// it throws and the call is not made.
/// </summary>
public sealed class RunBudget
{
    private readonly int _maxCalls;
    private readonly long _maxChars;
    private readonly long _maxMillis;
    private readonly Func<long> _clock;
    private readonly long _startedAt;
    private readonly object _lock = new();
    private int _calls;
    private long _chars;

    /// <param name="clock">Milliseconds, from any starting point. Tests give a fake one.</param>
    public RunBudget(int maxCalls, long maxChars, long maxMillis, Func<long>? clock = null)
    {
        _maxCalls = maxCalls;
        _maxChars = maxChars;
        _maxMillis = maxMillis;
        _clock = clock ?? (() => Environment.TickCount64);
        _startedAt = _clock();
    }

    public int Calls { get { lock (_lock) return _calls; } }

    public long Chars { get { lock (_lock) return _chars; } }

    /// <summary>Records one model call with these messages, or throws <see cref="BudgetExceededException"/> and records nothing.</summary>
    public void Charge(IReadOnlyList<Turn> messages)
    {
        lock (_lock)
        {
            if (_clock() - _startedAt > _maxMillis)
                throw new BudgetExceededException($"the run took longer than {_maxMillis} ms");
            if (_calls + 1 > _maxCalls)
                throw new BudgetExceededException($"the run made more than {_maxCalls} model calls");
            long size = messages.Sum(t => (long)t.Text.Length);
            if (_chars + size > _maxChars)
                throw new BudgetExceededException($"the run sent more than {_maxChars} characters to the model");
            _calls++;
            _chars += size;
        }
    }
}

/// <summary>A chat model that checks the run's budget before every call. Wrap the real model once per run.</summary>
public sealed class BudgetedChat(IChat inner, RunBudget budget) : IChat
{
    public Task<string> CompleteAsync(IReadOnlyList<Turn> messages)
    {
        budget.Charge(messages);
        return inner.CompleteAsync(messages);
    }
}
