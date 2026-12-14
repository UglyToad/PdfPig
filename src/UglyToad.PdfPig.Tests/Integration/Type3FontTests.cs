namespace UglyToad.PdfPig.Tests.Integration
{
    using System.Linq;
    using static UglyToad.PdfPig.Tests.Integration.SingleFontPdf;

    public class Type3FontTests
    {
        private static string GetFilename()
        {
            return IntegrationHelpers.GetDocumentPath("type3-font-zero-height.pdf");
        }

        [Fact]
        public void HasLetterWidthsAndHeights()
        {
            using (var document = PdfDocument.Open(GetFilename()))
            {
                var page = document.GetPage(1);

                Assert.Contains(page.Letters, x => x.BoundingBox.Width != 0);
                Assert.Contains(page.Letters, x => x.BoundingBox.Height != 0);
            }
        }

        /// <summary>
        /// issue9655_reduced.pdf from the pdf.js test suite: a Type 3 font without ToUnicode whose glyph names
        /// are the character codes in hexadecimal (/C50 for 'P'). Reading them as decimal code points gave
        /// "2HoFAHJO1nIKH=n?A".
        /// </summary>
        [Fact]
        public void HexadecimalCNumberGlyphNamesWithoutToUnicodeGiveTheCharacterCodes()
        {
            using var document = PdfDocument.Open(IntegrationHelpers.GetDocumentPath("issue9655_reduced.pdf"));

            Assert.Equal("PropertyInsurance", document.GetPage(1).Text);
        }

        /// <summary>
        /// A Type 3 font without ToUnicode whose glyph names are numbered in order of first use (/c10, /c11, ...)
        /// while the character codes are ASCII: the text is the character codes, not the numbers in the names.
        /// </summary>
        [Fact]
        public void CNumberGlyphNamesWithoutToUnicodeGiveTheCharacterCodes()
        {
            // One empty glyph, 500 units wide, shared by all names.
            const string glyph = "<< /Length 20 >>\nstream\n500 0 0 0 500 700 d1\nendstream";
            var widths = string.Join(" ", Enumerable.Repeat("500", 'o' - 'H' + 1));

            var pdf = BuildPdf(
                "<< /Type /Font /Subtype /Type3 /FontBBox [0 0 500 700] /FontMatrix [0.001 0 0 0.001 0 0] "
                + $"/FirstChar 72 /LastChar 111 /Widths [{widths}] "
                + "/Encoding << /Type /Encoding /Differences [72 /c10 101 /c11 108 /c12 111 /c13] >> "
                + "/CharProcs << /c10 6 0 R /c11 6 0 R /c12 6 0 R /c13 6 0 R >> /Resources << >> >>",
                "(Hello)",
                glyph);

            using var document = PdfDocument.Open(pdf);
            var text = string.Concat(document.GetPage(1).Letters.Select(l => l.Value));

            Assert.Equal("Hello", text);
        }
    }
}