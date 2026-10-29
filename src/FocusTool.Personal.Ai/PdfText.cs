using System.Text;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;

namespace FocusTool.Personal.Ai;

/// <summary>What could be read out of one PDF.</summary>
/// <param name="Text">The text, a line per printed line, or empty.</param>
/// <param name="LooksScanned">Almost no text: most likely a scan or a photo of the page.</param>
/// <param name="Unreadable">The file would not open as a PDF at all.</param>
/// <param name="Truncated">Longer than is worth sending, so only the start is in <paramref name="Text"/>.</param>
public sealed record PdfTextResult(string Name, string Text, bool LooksScanned, bool Unreadable, bool Truncated);

/// <summary>
/// Pulls the text out of a PDF for a provider that cannot read PDFs itself (Groq).
/// </summary>
/// <remarks>
/// Most timetables are tables, and a table read as one long run of words loses which
/// time belongs to which class. So words are put back into printed lines by their
/// height on the page, left to right, and a wide gap between two words is kept as a
/// column break (" | ") rather than a space. That is usually enough for the model to
/// read a row as "Monday | 09:00 | COMP1001 Lecture | Room 2.14".
///
/// Runs on this machine: nothing is uploaded to read it. A scanned page has no text to
/// pull out, and reading images needs a provider that reads the PDF itself.
/// </remarks>
public static class PdfText
{
    /// <summary>Fewer letters than this in the whole file, and it is taken to be a scan.</summary>
    public const int ScannedBelowLetters = 20;

    /// <summary>Per file. Free tiers have small token limits, and a timetable fits easily.</summary>
    public const int MaxCharacters = 30_000;

    public static PdfTextResult Extract(IntakeAttachment attachment)
    {
        ArgumentNullException.ThrowIfNull(attachment);

        var text = new StringBuilder();
        try
        {
            using var document = PdfDocument.Open(attachment.Content);
            foreach (var page in document.GetPages())
            {
                if (document.NumberOfPages > 1) text.Append("[page ").Append(page.Number).Append("]\n");
                AppendLines(page, text);
                if (text.Length > MaxCharacters) break;
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // PdfPig throws its own types for damaged or encrypted files; any of them
            // means the same thing here.
            return new PdfTextResult(attachment.Name, "", LooksScanned: false, Unreadable: true, Truncated: false);
        }

        var all = text.ToString().Trim();
        var letters = all.Count(char.IsLetterOrDigit);
        var truncated = all.Length > MaxCharacters;
        if (truncated) all = all[..MaxCharacters];

        return new PdfTextResult(attachment.Name, all, letters < ScannedBelowLetters, Unreadable: false, truncated);
    }

    private static void AppendLines(Page page, StringBuilder text)
    {
        var words = page.GetWords()
            .Where(w => !string.IsNullOrWhiteSpace(w.Text))
            .OrderByDescending(w => w.BoundingBox.Bottom)
            .ToList();

        var lines = new List<List<Word>>();
        foreach (var word in words)
        {
            var line = lines.LastOrDefault();
            var tolerance = Math.Max(2.0, word.BoundingBox.Height * 0.5);

            if (line is not null && Math.Abs(line[0].BoundingBox.Bottom - word.BoundingBox.Bottom) <= tolerance)
            {
                line.Add(word);
            }
            else
            {
                lines.Add([word]);
            }
        }

        foreach (var line in lines)
        {
            line.Sort((a, b) => a.BoundingBox.Left.CompareTo(b.BoundingBox.Left));

            for (var i = 0; i < line.Count; i++)
            {
                if (i > 0)
                {
                    var previous = line[i - 1];
                    var gap = line[i].BoundingBox.Left - previous.BoundingBox.Right;
                    var charWidth = previous.BoundingBox.Width / Math.Max(1, previous.Text.Length);
                    text.Append(gap > charWidth * 3 ? " | " : " ");
                }

                text.Append(line[i].Text);
            }

            text.Append('\n');
        }
    }
}
