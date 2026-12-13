using System.Text;

namespace AnswerDesk;

/// <summary>What happened to each source.</summary>
public sealed record IngestReport(List<string> Added, List<string> Updated, List<string> Unchanged, List<string> Removed);

/// <summary>
/// Brings the index in line with a set of documents: new files are added, changed files are replaced,
/// unchanged files are skipped, and files that are gone are removed. Running it twice changes nothing.
/// </summary>
public static class Ingest
{
    /// <param name="recipe">
    /// A text that names everything except the document that changes the result: the embedding model, the piece
    /// size, the overlap. If the recipe changes, every document is indexed again.
    /// </param>
    public static async Task<IngestReport> RunAsync(string tenant, IReadOnlyList<Doc> docs, string recipe, int maxChars,
        int overlapChars, IEmbedder embedder, IVectorStore store)
    {
        var report = new IngestReport([], [], [], []);
        var present = new HashSet<string>();

        foreach (Doc doc in docs)
        {
            present.Add(doc.Source);
            string hash = Loaders.Sha256(Encoding.UTF8.GetBytes(recipe + "|" + doc.ContentHash));
            string? old = await store.HashOfAsync(tenant, doc.Source);
            if (old == hash)
            {
                report.Unchanged.Add(doc.Source);
                continue;
            }
            // Embed first, replace after. If the model fails here, the old pieces are still in place.
            var pieces = new List<Piece>();
            foreach (Chunk c in Chunker.Split(doc.Source, doc.Sections, maxChars, overlapChars))
                pieces.Add(new Piece(c, await embedder.EmbedDocumentAsync(c.EmbeddingInput)));
            await store.ReplaceSourceAsync(tenant, doc.Source, hash, pieces);
            (old is null ? report.Added : report.Updated).Add(doc.Source);
        }

        foreach (string source in await store.SourcesAsync(tenant))
        {
            if (present.Contains(source)) continue;
            await store.DeleteSourceAsync(tenant, source);
            report.Removed.Add(source);
        }
        return report;
    }
}
