namespace UglyToad.PdfPig.Tests.Fonts.Simple
{
    using PdfPig.Core;
    using PdfPig.Fonts.Encodings;
    using PdfPig.PdfFonts.Cmap;
    using PdfPig.PdfFonts.Simple;
    using PdfPig.Tokens;

    public class Type3FontUnicodeTests
    {
        private static Type3Font Create(Encoding? encoding, CMap? toUnicode = null)
        {
            return new Type3Font(NameToken.Type3,
                new PdfRectangle(0, 0, 1000, 1000),
                TransformationMatrix.FromValues(0.001, 0, 0, 0.001, 0, 0),
                encoding!, 0, 255, new double[256], toUnicode!, null, null);
        }

        private static DifferenceBasedEncoding Differences(params (int, string)[] differences)
        {
            return new DifferenceBasedEncoding(StandardEncoding.Instance, differences);
        }

        private static CMap BuildToUnicode(int code, string value)
        {
            var builder = new CharacterMapBuilder();
            builder.AddBaseFontCharacter(new[] { (byte)code }, value);
            return builder.Build();
        }

        [Fact]
        public void ToUnicodeTakesPrecedenceOverGlyphName()
        {
            var font = Create(Differences((1, "a")), BuildToUnicode(1, "Z"));

            Assert.True(font.TryGetUnicode(1, out var value));
            Assert.Equal("Z", value);
        }

        [Fact]
        public void ToUnicodeMissingCodeFallsBackToGlyphName()
        {
            var font = Create(Differences((1, "a")), BuildToUnicode(2, "Z"));

            Assert.True(font.TryGetUnicode(1, out var value));
            Assert.Equal("a", value);
        }

        [Fact]
        public void ToUnicodeSupplementaryPlane()
        {
            var font = Create(Differences((1, "c1")), BuildToUnicode(1, "\U0001F600"));

            Assert.True(font.TryGetUnicode(1, out var value));
            Assert.Equal("\U0001F600", value);
        }

        [Fact]
        public void StandardGlyphNamesResolveViaAdobeGlyphList()
        {
            var font = Create(Differences((1, "A"), (2, "uni0042"), (3, "u1F600"), (4, "f_i"), (5, "a.alt")));

            Assert.True(font.TryGetUnicode(1, out var a));
            Assert.Equal("A", a);

            Assert.True(font.TryGetUnicode(2, out var b));
            Assert.Equal("B", b);

            Assert.True(font.TryGetUnicode(3, out var emoji));
            Assert.Equal("\U0001F600", emoji);

            Assert.True(font.TryGetUnicode(4, out var fi));
            Assert.Equal("fi", fi);

            Assert.True(font.TryGetUnicode(5, out var alt));
            Assert.Equal("a", alt);
        }

        [Theory]
        [InlineData("c1")]
        [InlineData("c10")]
        [InlineData("c65")]
        [InlineData("C65")]
        [InlineData("c65.alt")]
        [InlineData("c65_c66")]
        [InlineData("a_c66")]
        public void CNumberNamesUseTheCharacterCode(string glyphName)
        {
            // The number in a cNNN name says nothing about the character, the code (77, 'M') is used.
            var font = Create(Differences((77, glyphName)));

            Assert.True(font.TryGetUnicode(77, out var value));
            Assert.Equal("M", value);
        }

        [Fact]
        public void CNumberNamesNumberedInOrderOfFirstUseUseTheCharacterCode()
        {
            // Codes are ASCII ('M', 'w'), names are numbered in order of first use.
            var font = Create(Differences((77, "c15"), (119, "c1")));

            Assert.True(font.TryGetUnicode(77, out var m));
            Assert.Equal("M", m);

            Assert.True(font.TryGetUnicode(119, out var w));
            Assert.Equal("w", w);
        }

        [Fact]
        public void HexadecimalCNumberNamesUseTheCharacterCode()
        {
            // /C43 is the code 0x43 in hexadecimal, not the decimal code point 43 ('+').
            var font = Create(Differences((0x43, "C43"), (0x6F, "C6F")));

            Assert.True(font.TryGetUnicode(0x43, out var c));
            Assert.Equal("C", c);

            Assert.True(font.TryGetUnicode(0x6F, out var o));
            Assert.Equal("o", o);
        }

        [Fact]
        public void NoEncodingAndNoToUnicodeIsUnresolved()
        {
            var font = Create(null);

            Assert.False(font.TryGetUnicode(65, out var value));
            Assert.Null(value);
        }

        [Fact]
        public void NoEncodingUsesToUnicode()
        {
            var font = Create(null, BuildToUnicode(65, "x"));

            Assert.True(font.TryGetUnicode(65, out var value));
            Assert.Equal("x", value);
        }

        [Theory]
        [InlineData(".notdef")]
        [InlineData("")]
        [InlineData("unknownglyph")]
        [InlineData("uniZZZZ")]
        [InlineData("uniD800")]
        [InlineData("u110000")]
        [InlineData("user")]
        // Underscore names whose components are all unknown give an empty string, which is unresolved.
        [InlineData("df_14_")]
        [InlineData("Century_Expanded33")]
        public void InvalidOrUnsupportedGlyphNamesAreUnresolved(string glyphName)
        {
            var font = Create(Differences((1, glyphName)));

            Assert.False(font.TryGetUnicode(1, out var value));
            Assert.Null(value);
        }

        [Fact]
        public void CodeOutsideEncodingDifferencesIsHandledWithoutThrowing()
        {
            var font = Create(Differences((1, "a")));

            Assert.False(font.TryGetUnicode(300, out var value));
            Assert.Null(value);
        }
    }
}
