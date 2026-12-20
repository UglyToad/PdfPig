namespace UglyToad.PdfPig.Tests.Fonts.TrueType
{
    using System.Collections.Generic;
    using PdfPig.Fonts.TrueType.Tables.CMapSubTables;
    using PdfPig.PdfFonts.Parser.Handlers;

    public class MacRomanGlyphNameTests
    {
        // Mac Roman 0x91 = edieresis (U+00EB).
        private const int Code = 0x91;
        private const int Glyph = 57;

        private sealed class FakeSubTable : ICMapSubTable
        {
            private readonly Dictionary<int, int> map;

            public FakeSubTable(TrueTypeCMapPlatform platform, ushort encoding, Dictionary<int, int> map)
            {
                PlatformId = platform;
                EncodingId = encoding;
                this.map = map;
            }

            public TrueTypeCMapPlatform PlatformId { get; }

            public ushort EncodingId { get; }

            public int CharacterCodeToGlyphIndex(int characterCode)
                => map.TryGetValue(characterCode, out var g) ? g : 0;
        }

        private static FakeSubTable Mac(int code, int glyph)
            => new FakeSubTable(TrueTypeCMapPlatform.Macintosh, 0, new Dictionary<int, int> { [code] = glyph });

        [Fact]
        public void OnlyMacRomanSubTableGivesName()
        {
            var mac = Mac(Code, Glyph);
            Assert.Equal("edieresis", TrueTypeFontHandler.GetMacRomanGlyphName(Code, Glyph, mac, [mac]));
        }

        [Fact]
        public void AgreeingUnicodeSubTableGivesName()
        {
            var mac = Mac(Code, Glyph);
            var win = new FakeSubTable(TrueTypeCMapPlatform.Windows, 1, new Dictionary<int, int> { [0xEB] = Glyph });
            Assert.Equal("edieresis", TrueTypeFontHandler.GetMacRomanGlyphName(Code, Glyph, mac, [mac, win]));
        }

        [Fact]
        public void DisagreeingUnicodeSubTableGivesNull()
        {
            var mac = Mac(Code, Glyph);
            var win = new FakeSubTable(TrueTypeCMapPlatform.Windows, 1, new Dictionary<int, int> { [0xEB] = 12 });
            Assert.Null(TrueTypeFontHandler.GetMacRomanGlyphName(Code, Glyph, mac, [mac, win]));
        }

        [Fact]
        public void DisagreeingUnicodePlatformSubTableGivesNull()
        {
            var mac = Mac(Code, Glyph);
            var uni = new FakeSubTable(TrueTypeCMapPlatform.Unicode, 3, new Dictionary<int, int> { [0xEB] = 12 });
            Assert.Null(TrueTypeFontHandler.GetMacRomanGlyphName(Code, Glyph, mac, [uni, mac]));
        }

        [Fact]
        public void AgreeingSymbolSubTableGivesName()
        {
            var mac = Mac(Code, Glyph);
            var sym = new FakeSubTable(TrueTypeCMapPlatform.Windows, 0, new Dictionary<int, int> { [0xF000 + Code] = Glyph });
            Assert.Equal("edieresis", TrueTypeFontHandler.GetMacRomanGlyphName(Code, Glyph, mac, [mac, sym]));
        }

        [Theory]
        [InlineData(0)]
        [InlineData(0xF000)]
        [InlineData(0xF100)]
        [InlineData(0xF200)]
        public void DisagreeingSymbolSubTableGivesNull(int high)
        {
            var mac = Mac(Code, Glyph);
            var sym = new FakeSubTable(TrueTypeCMapPlatform.Windows, 0, new Dictionary<int, int> { [high + Code] = 12 });
            Assert.Null(TrueTypeFontHandler.GetMacRomanGlyphName(Code, Glyph, mac, [mac, sym]));
        }

        [Fact]
        public void DisagreeingUcs4SubTableGivesNull()
        {
            var mac = Mac(Code, Glyph);
            var win = new FakeSubTable(TrueTypeCMapPlatform.Windows, 10, new Dictionary<int, int> { [0xEB] = 12 });
            Assert.Null(TrueTypeFontHandler.GetMacRomanGlyphName(Code, Glyph, mac, [mac, win]));
        }

        [Fact]
        public void UsesMacOsRomanNames()
        {
            // Mac OS Roman (Table 115) has the Euro sign at 0xDB and names such as notequal at 0xAD,
            // which the older Mac Roman encoding lacks.
            var mac = new FakeSubTable(TrueTypeCMapPlatform.Macintosh, 0, new Dictionary<int, int> { [0xDB] = Glyph, [0xAD] = 12 });
            Assert.Equal("Euro", TrueTypeFontHandler.GetMacRomanGlyphName(0xDB, Glyph, mac, [mac]));
            Assert.Equal("notequal", TrueTypeFontHandler.GetMacRomanGlyphName(0xAD, 12, mac, [mac]));
        }

        [Fact]
        public void ResolvedGlyphDiffersFromMacGlyphGivesNull()
        {
            var mac = Mac(Code, Glyph);
            Assert.Null(TrueTypeFontHandler.GetMacRomanGlyphName(Code, 12, mac, [mac]));
        }

        [Fact]
        public void SecondMacRomanSubTableDisagreeingGivesNull()
        {
            var mac = Mac(Code, Glyph);
            var mac2 = Mac(Code, 12);
            Assert.Null(TrueTypeFontHandler.GetMacRomanGlyphName(Code, Glyph, mac, [mac, mac2]));
        }

        [Fact]
        public void NoMacRomanSubTableGivesNull()
        {
            var win = new FakeSubTable(TrueTypeCMapPlatform.Windows, 1, new Dictionary<int, int> { [0xEB] = Glyph });
            Assert.Null(TrueTypeFontHandler.GetMacRomanGlyphName(Code, Glyph, null, [win]));
        }

        [Fact]
        public void UnmappedMacCodeGivesNull()
        {
            var mac = Mac(0x41, Glyph);
            Assert.Null(TrueTypeFontHandler.GetMacRomanGlyphName(Code, 0, mac, [mac]));
        }
    }
}
