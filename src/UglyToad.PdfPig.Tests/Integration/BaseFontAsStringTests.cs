namespace UglyToad.PdfPig.Tests.Integration
{
    using System.Linq;
    using PdfPig.Content;
    using static UglyToad.PdfPig.Tests.Integration.SingleFontPdf;

    /// <summary>
    /// Fonts whose /BaseFont is a string rather than a name, as in the document of
    /// https://github.com/mozilla/pdf.js/issues/1350.
    /// </summary>
    public class BaseFontAsStringTests
    {
        private const string Widths = "/FirstChar 65 /LastChar 65 /Widths [600] /Encoding /WinAnsiEncoding";

        [Theory]
        [InlineData("/ABCDEF+Custom")]
        [InlineData("(ABCDEF+Custom)")]
        [InlineData("<4142434445462B437573746F6D>")]
        [InlineData("<FEFF004100420043004400450046002B0043007500730074006F006D>")]
        public void ReadsTextAndFontName(string baseFont)
        {
            foreach (var subtype in new[] { "TrueType", "Type1", "MMType1" })
            {
                AssertCustom(ReadLetter($"/Subtype /{subtype} /BaseFont {baseFont} {Widths} /FontDescriptor 6 0 R"));
                AssertCustom(ReadLetter($"/Subtype /{subtype} /BaseFont 7 0 R {Widths} /FontDescriptor 6 0 R", baseFont));
            }
        }

        [Theory]
        [InlineData("(ABCDEF+Custom)")]
        [InlineData("<4142434445462B437573746F6D>")]
        public void ReadsACompositeFont(string baseFont)
        {
            AssertCustom(ReadLetter(
                $"/Subtype /Type0 /BaseFont {baseFont} /Encoding /Identity-H /DescendantFonts [7 0 R]",
                $"<< /Type /Font /Subtype /CIDFontType2 /BaseFont {baseFont} /CIDSystemInfo << /Registry (Adobe) /Ordering (Identity) /Supplement 0 >> /DW 600 /FontDescriptor 6 0 R >>",
                "<0041>"));
        }

        /// <summary>
        /// The name also decides which Standard 14 metrics are used, with and without widths and a descriptor.
        /// </summary>
        [Theory]
        [InlineData("TrueType", "")]
        [InlineData("TrueType", Widths)]
        [InlineData("Type1", "")]
        [InlineData("Type1", Widths)]
        [InlineData("Type1", Widths + " /FontDescriptor 6 0 R")]
        public void ReadsAStandard14FontAsWithAName(string subtype, string entries)
        {
            var expected = ReadLetter($"/Subtype /{subtype} /BaseFont /Helvetica-Bold {entries}");

            foreach (var baseFont in new[] { "(Helvetica-Bold)", "<48656C7665746963612D426F6C64>" })
            {
                var actual = ReadLetter($"/Subtype /{subtype} /BaseFont {baseFont} {entries}");

                Assert.Equal("Helvetica-Bold", actual.FontName);
                Assert.Equal(expected.Value, actual.Value);
                Assert.Equal(expected.Width, actual.Width);
                Assert.Equal(expected.BoundingBox, actual.BoundingBox);
            }
        }

        [Theory]
        [InlineData("")]
        [InlineData("/BaseFont 7 0 R")]
        public void UsesTheDescriptorNameWhenTheBaseFontIsMissingOrNull(string baseFont)
        {
            Assert.Equal("Other", ReadLetter($"/Subtype /TrueType {baseFont} {Widths} /FontDescriptor 6 0 R").FontName);
        }

        private static void AssertCustom(Letter letter)
        {
            Assert.Equal("ABCDEF+Custom", letter.FontName);
            Assert.Equal(7.2, letter.Width, 3);
        }

        private static Letter ReadLetter(string fontEntries, string extraObject = "null", string text = "(A)")
        {
            const string descriptor =
                "<< /Type /FontDescriptor /FontName /Other /Flags 32 /FontBBox [0 -200 1000 800] /ItalicAngle 0 /Ascent 800 /Descent -200 /CapHeight 700 /StemV 80 >>";

            using var document = PdfDocument.Open(BuildPdf($"<< /Type /Font {fontEntries} >>", text, descriptor, extraObject));
            var letter = document.GetPage(1).Letters.Single();
            Assert.Equal("A", letter.Value);
            return letter;
        }
    }
}
