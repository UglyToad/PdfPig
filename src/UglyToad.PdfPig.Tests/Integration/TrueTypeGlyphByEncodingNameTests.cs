namespace UglyToad.PdfPig.Tests.Integration
{
    using System;
    using System.Linq;
    using UglyToad.PdfPig.Core;
    using UglyToad.PdfPig.Fonts.TrueType;
    using UglyToad.PdfPig.Fonts.TrueType.Parser;
    using UglyToad.PdfPig.PdfFonts.Simple;
    using static UglyToad.PdfPig.Tests.Fonts.TestFontPrograms;
    using static UglyToad.PdfPig.Tests.Integration.SingleFontPdf;

    /// <summary>
    /// A non-symbolic TrueType font selects its glyph by name: character code -> glyph name via /Encoding ->
    /// Unicode via the Adobe Glyph List -> glyph via the (3, 1) cmap (PDF 32000-1 9.6.6.4). The ToUnicode
    /// map is for text extraction and can disagree with /Encoding; it must not pick the glyph.
    /// </summary>
    public class TrueTypeGlyphByEncodingNameTests
    {
        [Theory]
        // /Differences maps code 128 to the 'fi' ligature, ToUnicode gives "fi": the glyph is 'fi' (U+FB01), not 'f'.
        [InlineData(128, "/Differences [128 /fi]", "00660069", 0xFB01)]
        // WinAnsi 0x27 is 'quotesingle' (U+0027), ToUnicode says right single quote (U+2019): the glyph is 'quotesingle'.
        [InlineData(0x27, "", "2019", 0x0027)]
        public void GlyphFollowsEncodingNotToUnicode(int code, string differences, string toUnicode, int expectedUnicode)
        {
            var roboto = TrueTypeFontParser.Parse(new TrueTypeDataBytes(Roboto));
            var expectedGlyph = roboto.WindowsUnicodeCMap.CharacterCodeToGlyphIndex(expectedUnicode);
            Assert.NotEqual(0, expectedGlyph);
            Assert.True(roboto.TryGetPath(code, _ => expectedGlyph, out var expectedPath));

            string program = BitConverter.ToString(Roboto).Replace("-", string.Empty) + ">";
            string cmap = "/CIDInit /ProcSet findresource begin 12 dict begin begincmap "
                          + "/CIDSystemInfo << /Registry (Adobe) /Ordering (UCS) /Supplement 0 >> def "
                          + "/CMapName /Adobe-Identity-UCS def /CMapType 2 def "
                          + "1 begincodespacerange <00> <FF> endcodespacerange "
                          + $"1 beginbfchar <{code:X2}> <{toUnicode}> endbfchar "
                          + "endcmap CMapName currentdict /CMap defineresource pop end end";

            var pdf = BuildPdf(
                $"<< /Type /Font /Subtype /TrueType /BaseFont /Roboto-Regular /FirstChar {code} /LastChar {code} /Widths [600] "
                + $"/Encoding << /Type /Encoding /BaseEncoding /WinAnsiEncoding {differences} >> /FontDescriptor 6 0 R /ToUnicode 8 0 R >>",
                $"<{code:X2}>",
                "<< /Type /FontDescriptor /FontName /Roboto-Regular /Flags 32 /FontBBox [-737 -271 1148 1056] /ItalicAngle 0 /Ascent 928 /Descent -244 /CapHeight 711 /StemV 80 /FontFile2 7 0 R >>",
                $"<< /Filter /ASCIIHexDecode /Length {program.Length} >>\nstream\n{program}\nendstream",
                $"<< /Length {cmap.Length} >>\nstream\n{cmap}\nendstream");

            using var document = PdfDocument.Open(pdf);
            var letter = document.GetPage(1).Letters.Single();
            var font = Assert.IsType<TrueTypeSimpleFont>(letter.GetFont());

            // Text extraction still follows ToUnicode.
            Assert.Equal(string.Concat(Enumerable.Range(0, toUnicode.Length / 4)
                .Select(i => (char)Convert.ToInt32(toUnicode.Substring(i * 4, 4), 16))), letter.Value);

            Assert.True(font.TryGetPath(code, out var path));
            Assert.Equal(PdfSubpath.GetBoundingRectangle(expectedPath), PdfSubpath.GetBoundingRectangle(path));
        }
    }
}
