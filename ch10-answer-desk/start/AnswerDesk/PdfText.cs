using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;

namespace AnswerDesk;

/// <summary>
/// The only class that knows about PDF files. It asks PdfPig for the text of each page, in reading order.
/// It cannot read scanned pages (pictures of text): those need OCR, which is outside this book.
/// </summary>
public static class PdfText
{
    public static List<string> Pages(string file)
    {
        using PdfDocument doc = PdfDocument.Open(file);
        return doc.GetPages().Select(page => ContentOrderTextExtractor.GetText(page)).ToList();
    }
}
