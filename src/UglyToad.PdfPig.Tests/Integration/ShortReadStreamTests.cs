namespace UglyToad.PdfPig.Tests.Integration;

using IO;

/// <summary>
/// A stream may return fewer bytes from Read than requested before its end. Opening a document through such a
/// stream must give the same document as opening it from the file.
/// </summary>
public class ShortReadStreamTests
{
    [Theory]
    [InlineData("Single Page Simple - from google drive.pdf", 7)]
    [InlineData("Single Page Images - from libre office.pdf", 7)]
    [InlineData("Pig Reproduction Powerpoint.pdf", 4096)]
    [InlineData("dotnet-ai.pdf", 4096)]
    public void OpenFromStreamWithShortReadsMatchesOpenFromFile(string documentName, int maxBytesPerRead)
    {
        var path = IntegrationHelpers.GetDocumentPath(documentName);

        using var expected = PdfDocument.Open(path);
        using var stream = new ShortReadStream(File.OpenRead(path), maxBytesPerRead);
        using var actual = PdfDocument.Open(stream);

        Assert.Equal(expected.NumberOfPages, actual.NumberOfPages);

        for (var pageNumber = 1; pageNumber <= expected.NumberOfPages; pageNumber++)
        {
            var expectedPage = expected.GetPage(pageNumber);
            var actualPage = actual.GetPage(pageNumber);

            Assert.Equal(expectedPage.Text, actualPage.Text);
            Assert.Equal(expectedPage.GetImages().Count(), actualPage.GetImages().Count());
        }
    }
}
