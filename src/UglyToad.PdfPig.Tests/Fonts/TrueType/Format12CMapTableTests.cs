namespace UglyToad.PdfPig.Tests.Fonts.TrueType
{
    using PdfPig.Core;
    using PdfPig.Fonts.TrueType;
    using PdfPig.Fonts.TrueType.Parser;
    using PdfPig.Fonts.TrueType.Tables.CMapSubTables;

    /// <summary>
    /// Roboto-Regular-Subset-Digits-Supplementary.ttf is Roboto-Regular-Subset-Digits.ttf with a Windows Unicode full
    /// repertoire (3, 10) cmap subtable in format 12 added. It maps the digits as the (3, 1) subtable does, and U+20BB7 to
    /// the glyph of '7', so tests can write a character outside the Basic Multilingual Plane with a font of under 2 KB.
    /// </summary>
    public class Format12CMapTableTests
    {
        private const int SupplementaryCodePoint = 0x20BB7;

        private static TrueTypeFont Parse()
        {
            var bytes = TrueTypeTestHelper.GetFileBytes("Roboto-Regular-Subset-Digits-Supplementary");
            return TrueTypeFontParser.Parse(new TrueTypeDataBytes(new MemoryInputBytes(bytes)));
        }

        [Fact]
        public void ReadsTheWindowsUnicodeFullRepertoireSubtable()
        {
            var font = Parse();

            Assert.NotNull(font.WindowsUnicodeFullCMap);
            Assert.Equal(TrueTypeCMapPlatform.Windows, font.WindowsUnicodeFullCMap.PlatformId);
            Assert.Equal(10, font.WindowsUnicodeFullCMap.EncodingId);
        }

        [Fact]
        public void MapsTheBasicMultilingualPlaneAsTheWindowsUnicodeSubtableDoes()
        {
            var font = Parse();

            for (var digit = '0'; digit <= '9'; digit++)
            {
                Assert.Equal(font.WindowsUnicodeCMap.CharacterCodeToGlyphIndex(digit), font.WindowsUnicodeFullCMap.CharacterCodeToGlyphIndex(digit));
            }
        }

        [Fact]
        public void MapsACodePointOutsideTheBasicMultilingualPlane()
        {
            var font = Parse();

            var glyphIndex = font.WindowsUnicodeFullCMap.CharacterCodeToGlyphIndex(SupplementaryCodePoint);

            Assert.Equal(font.WindowsUnicodeCMap.CharacterCodeToGlyphIndex('7'), glyphIndex);
            Assert.True(font.TableRegister.CMapTable.TryGetGlyphIndex(SupplementaryCodePoint, out var cmapGlyphIndex));
            Assert.Equal(glyphIndex, cmapGlyphIndex);
        }

        [Fact]
        public void AnUnmappedCodePointHasTheMissingGlyph()
        {
            var font = Parse();

            Assert.Equal(0, font.WindowsUnicodeFullCMap.CharacterCodeToGlyphIndex(SupplementaryCodePoint + 1));
            Assert.Equal(0, font.WindowsUnicodeFullCMap.CharacterCodeToGlyphIndex('A'));
        }
    }
}
