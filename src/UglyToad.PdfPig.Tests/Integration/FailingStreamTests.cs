namespace UglyToad.PdfPig.Tests.Integration;

using IO;
using PdfPig.Writer;

/// <summary>
/// An exception thrown by the input stream, such as a network-backed stream whose connection resets, is not
/// malformed content: with or without lenient parsing it must reach the caller, neither swallowed nor replaced
/// by another exception. Otherwise the caller gets an incomplete document, or cannot tell that retrying may work.
/// </summary>
public class FailingStreamTests
{
    // Each document reaches handlers for malformed content that the others do not.
    [Theory]
    [InlineData("Single Page Simple - from inkscape.pdf")] // TrueType fonts with ToUnicode CMaps
    [InlineData("PDFBOX-1869-4-1.pdf")] // patterns
    [InlineData("FontMatrix-raw.pdf")] // cross-reference stream, CID font
    [InlineData("GHOSTSCRIPT-692564-0.pdf")] // Type 1 font
    public void ExceptionThrownByTheStreamReachesTheCaller(string documentName)
    {
        var bytes = File.ReadAllBytes(IntegrationHelpers.GetDocumentPath(documentName));

        // With every recovery option on, then off.
        foreach (var lenient in new[] { true, false })
        {
            var options = new ParsingOptions { UseLenientParsing = lenient, SkipMissingFonts = lenient };

            // Fail on read 1, 8, 15... in turn, until the document is copied without reaching the failing read.
            var failingRead = 1;
            for (; ; failingRead += 7)
            {
                var stream = new FailingStream(new MemoryStream(bytes), failingRead);

                var caught = Record.Exception(() => CopyAllPages(stream, options));

                if (stream.Exception is null)
                {
                    Assert.Null(caught);
                    break;
                }

                Assert.True(ReferenceEquals(stream.Exception, caught),
                    $"With lenient parsing {(lenient ? "on" : "off")}, the stream threw on read {failingRead}, but the caller got " +
                    (caught is null ? "no exception." : $"{caught.GetType().Name}: {caught.Message}"));
            }

            Assert.True(failingRead > 1, "The copy did not read the stream.");
        }
    }

    private static void CopyAllPages(Stream stream, ParsingOptions options)
    {
        using var document = PdfDocument.Open(stream, options);
        using var builder = new PdfDocumentBuilder(new MemoryStream(), disposeStream: true);

        for (var pageNumber = 1; pageNumber <= document.NumberOfPages; pageNumber++)
        {
            builder.AddPage(document, pageNumber);
        }
    }
}
