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
        public void CNumberNamesWithAsciiCodesAreNotUnicode(string glyphName)
        {
            // Code 77 is not part of a sequential index, so the number in the name has no meaning.
            var font = Create(Differences((77, glyphName)));

            Assert.False(font.TryGetUnicode(77, out var value));
            Assert.Null(value);
        }

        [Fact]
        public void CNumberNamesNumberedInOrderOfFirstUseAreNotUnicode()
        {
            // Codes are ASCII ('M', 'w'), names are a subset index. The character code fallback applies.
            var font = Create(Differences((77, "c15"), (119, "c1")));

            Assert.False(font.TryGetUnicode(77, out var m));
            Assert.Null(m);

            Assert.False(font.TryGetUnicode(119, out var w));
            Assert.Null(w);
        }

        [Fact]
        public void CNumberNamesWithSequentialCodesAreCharacterCodes()
        {
            // Codes are a subset index (1, 2, 3), names carry the character ("Pub").
            var font = Create(Differences((1, "c80"), (2, "c117"), (3, "c98")));

            Assert.True(font.TryGetUnicode(1, out var p));
            Assert.Equal("P", p);

            Assert.True(font.TryGetUnicode(2, out var u));
            Assert.Equal("u", u);

            Assert.True(font.TryGetUnicode(3, out var b));
            Assert.Equal("b", b);
        }

        [Fact]
        public void CNumberNamesWithSequentialCodesFromZeroAreCharacterCodes()
        {
            var font = Create(Differences((0, "c72"), (1, "c105")));

            Assert.True(font.TryGetUnicode(0, out var h));
            Assert.Equal("H", h);

            Assert.True(font.TryGetUnicode(1, out var i));
            Assert.Equal("i", i);
        }

        [Fact]
        public void CNumberNamesWithSuffixOrLigatureStayInSequentialRun()
        {
            // c98.sc and c102_c105 are cNNN names after AGL normalisation, so codes 1..5 are still a run.
            var font = Create(Differences((1, "c80"), (2, "c117"), (3, "c98.sc"), (4, "c108"), (5, "c102_c105")));

            Assert.True(font.TryGetUnicode(1, out var p));
            Assert.Equal("P", p);

            Assert.True(font.TryGetUnicode(3, out var b));
            Assert.Equal("b", b);

            Assert.True(font.TryGetUnicode(4, out var l));
            Assert.Equal("l", l);

            Assert.True(font.TryGetUnicode(5, out var fi));
            Assert.Equal("fi", fi);
        }

        [Fact]
        public void SingleCNumberNameIsNotASequentialRun()
        {
            var font = Create(Differences((1, "c65"), (2, "B")));

            Assert.False(font.TryGetUnicode(1, out var value));
            Assert.Null(value);

            Assert.True(font.TryGetUnicode(2, out var b));
            Assert.Equal("B", b);
        }

        [Theory]
        [InlineData("c0")]
        [InlineData("c00")]
        [InlineData("c000")]
        [InlineData("c31")]
        public void CNumberNamesForControlCharactersAreNotUnicode(string glyphName)
        {
            var font = Create(Differences((0, glyphName), (1, "c72")));

            Assert.False(font.TryGetUnicode(0, out var value));
            Assert.Null(value);

            Assert.True(font.TryGetUnicode(1, out var h));
            Assert.Equal("H", h);
        }

        [Fact]
        public void CNumberNamesWithGapsInCodesAreNotUnicode()
        {
            var font = Create(Differences((1, "c80"), (2, "c117"), (4, "c98")));

            Assert.False(font.TryGetUnicode(1, out var value));
            Assert.Null(value);
        }

        [Fact]
        public void CNumberNameEqualToCodeIsLeftToCharacterCodeFallback()
        {
            // Name and code agree, the character code fallback gives the same character.
            var font = Create(Differences((65, "c65"), (66, "c66")));

            Assert.False(font.TryGetUnicode(65, out var value));
            Assert.Null(value);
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

        [Fact]
        public void CNumberNamesDocumentTextIsExtracted()
        {
            var bytes = Type3CNumberNamesDocument.Build();

            WriteFile(Type3CNumberNamesDocument.FileName, bytes);

            using (var document = PdfDocument.Open(bytes))
            {
                var page = document.GetPage(1);

                foreach (var fontName in new[] { Type3CNumberNamesDocument.IndexNamesFontName, Type3CNumberNamesDocument.IndexCodesFontName })
                {
                    var text = string.Concat(page.Letters.Where(l => l.FontName == fontName).Select(l => l.Value));

                    Assert.Equal(Type3CNumberNamesDocument.SampleText, text);
                }
            }
        }

        private static void WriteFile(string name, byte[] bytes)
        {
            try
            {
                if (!Directory.Exists("Type3"))
                {
                    Directory.CreateDirectory("Type3");
                }

                File.WriteAllBytes(Path.Combine("Type3", name), bytes);
            }
            catch
            {
                // ignored.
            }
        }
    }
}
