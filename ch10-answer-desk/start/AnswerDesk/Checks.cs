namespace AnswerDesk;

/// <summary>One line of questions.txt: for this tenant, this question should be answered from these files, or not found.</summary>
public sealed record CheckQuestion(string Tenant, List<string> ExpectedFiles, string Text)
{
    public bool ExpectsNotFound => ExpectedFiles.Count == 0;
}

/// <summary>
/// A tiny test of the whole flow with real questions. Chapter 15 grows this idea into a proper evaluation.
///
/// One line of questions.txt: <c>tenant ; expectation ; question</c>. The expectation is <c>notfound</c> or
/// <c>answer:file1,file2</c>, which means the answer must cite a piece from one of those files.
/// </summary>
public static class Checks
{
    public static List<CheckQuestion> Parse(string content)
    {
        var questions = new List<CheckQuestion>();
        string[] lines = content.Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i].Trim();
            if (line.Length == 0 || line.StartsWith('#')) continue;
            string[] parts = line.Split(';', 3);
            if (parts.Length != 3)
                throw new ArgumentException($"questions.txt line {i + 1}: expected 'tenant ; expectation ; question'");
            string expect = parts[1].Trim();
            List<string> files;
            if (expect == "notfound") files = [];
            else if (expect.StartsWith("answer:", StringComparison.Ordinal) && expect.Length > "answer:".Length)
                files = expect["answer:".Length..].Split(',').Select(f => f.Trim()).ToList();
            else
                throw new ArgumentException($"questions.txt line {i + 1}: the expectation must be 'notfound' or 'answer:file,file'");
            questions.Add(new CheckQuestion(parts[0].Trim(), files, parts[2].Trim()));
        }
        return questions;
    }

    public static bool Passed(CheckQuestion q, AnswerFlow.Answer a) =>
        q.ExpectsNotFound
            ? a.Status == AnswerFlow.Status.NotFound
            : a.Status == AnswerFlow.Status.Answered && a.Cited.Any(s => q.ExpectedFiles.Contains(s.Hit.Chunk.Source));
}
