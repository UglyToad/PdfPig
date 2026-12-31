namespace UglyToad.PdfPig.Tests.Integration;

using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;

public class RotatedHyperlinkTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(90)]
    [InlineData(180)]
    [InlineData(270)]
    public void IncludesLettersOnTheLinkBoundaryAfterPageRotation(int degrees)
    {
        using var builder = new PdfDocumentBuilder();
        var font = builder.AddStandard14Font(Standard14Font.Helvetica);
        var page = builder.AddPage(300, 400);
        page.SetRotation(new PageRotationDegrees(degrees));
        page.AddText("Link", 12, new PdfPoint(50, 100), font);
        page.AddText("X", 12, new PdfPoint(76, 100), font);
        page.AddLink("https://example.invalid/", new PdfRectangle(50, 100, 75, 113));

        using var document = PdfDocument.Open(builder.Build());
        var link = Assert.Single(document.GetPage(1).GetHyperlinks());

        Assert.Equal("Link", string.Concat(link.Letters.Select(letter => letter.Value)));
        Assert.Equal(link.Annotation.Rectangle, link.Bounds);
    }
}
