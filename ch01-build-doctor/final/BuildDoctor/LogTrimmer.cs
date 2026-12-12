namespace BuildDoctor;

/// <summary>
/// Keeps only the end of a log. Build errors are almost always near the end,
/// and a model can only read a limited amount of text (its context window).
/// </summary>
public static class LogTrimmer
{
    public static string KeepLast(string log, int maxLines)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxLines);

        string[] lines = log.ReplaceLineEndings("\n").TrimEnd('\n').Split('\n');
        if (lines.Length <= maxLines)
        {
            return string.Join('\n', lines);
        }

        int dropped = lines.Length - maxLines;
        // Tell the model that text is missing, so it does not assume it saw everything.
        return $"[... {dropped} earlier lines removed ...]\n" + string.Join('\n', lines[^maxLines..]);
    }
}
