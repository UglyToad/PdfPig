namespace UglyToad.PdfPig.Tests.Integration
{
    using System.Linq;
    using System.Text;

    /// <summary>
    /// A symbolic TrueType subset without /Encoding, /ToUnicode and glyph names (post format 3), with a
    /// (1,0) Macintosh Roman and a (3,0) symbol cmap, as written by some PDF producers. Code 0x91 is
    /// 'edieresis' in Mac Roman; both subtables map it to the same glyph, so the text is "financiële".
    /// The font is a subset of Roboto-Regular.
    /// </summary>
    public class TrueTypeMacRomanCMapTests
    {
        [Fact]
        public void NamesCodesViaMacRomanCMapWhenFontHasNoGlyphNames()
        {
            var path = IntegrationHelpers.GetDocumentPath("truetype-macroman-cmap-no-glyph-names.pdf");

            using var document = PdfDocument.Open(path);
            var page = document.GetPage(1);

            Assert.Equal("financiële", string.Concat(page.Letters.Select(l => l.Value)));
        }

        [Fact]
        public void DoesNotUseMacRomanCMapForNonsymbolicFont()
        {
            // The same document with the Symbolic flag cleared (/Flags 32, Nonsymbolic). Readers don't use Mac Roman
            // for nonsymbolic fonts, so the code keeps its previous meaning.
            var path = IntegrationHelpers.GetDocumentPath("truetype-macroman-cmap-no-glyph-names.pdf");
            var bytes = File.ReadAllBytes(path);
            var flags = Encoding.ASCII.GetBytes("/Flags 4 ");
            var index = bytes.AsSpan().IndexOf(flags);
            Assert.True(index > 0);
            Encoding.ASCII.GetBytes("/Flags 32").CopyTo(bytes, index);

            using var document = PdfDocument.Open(bytes);
            var page = document.GetPage(1);

            Assert.Equal("financi\u0091le", string.Concat(page.Letters.Select(l => l.Value)));
        }
    }
}
