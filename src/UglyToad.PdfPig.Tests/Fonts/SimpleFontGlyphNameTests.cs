namespace UglyToad.PdfPig.Tests.Fonts
{
    using PdfPig.Core;
    using PdfPig.Fonts.Encodings;
    using PdfPig.Fonts.Standard14Fonts;
    using PdfPig.PdfFonts;
    using PdfPig.PdfFonts.Simple;
    using PdfPig.Tokens;

    public class SimpleFontGlyphNameTests
    {
        [Theory]
        [InlineData(nameof(Type3Font))]
        [InlineData(nameof(Type1FontSimple))]
        [InlineData(nameof(Type1Standard14Font))]
        [InlineData(nameof(TrueTypeSimpleFont))]
        [InlineData(nameof(TrueTypeStandard14FallbackSimpleFont))]
        public void UsesTheGlyphNameOfEachCodeOnce(string type)
        {
            var encoding = new CountingEncoding();
            var font = CreateFont(type, encoding);

            ReadGlyphs();

            var calls = encoding.Calls;
            Assert.NotEqual(0, calls);

            ReadGlyphs();

            Assert.Equal(calls, encoding.Calls);

            void ReadGlyphs()
            {
                Assert.True(font.TryGetUnicode(1, out var value));
                Assert.Equal("a", value);
                Assert.False(font.TryGetUnicode(2, out _));
                Assert.True(font.TryGetUnicode(3, out _));

                font.GetBoundingBox(1);
                font.GetBoundingBox(2);
            }
        }

        private static IFont CreateFont(string type, Encoding encoding)
        {
            var name = NameToken.Create("Font");
            var widths = new[] { 500.0, 500.0 };
            var metrics = Standard14.GetAdobeFontMetrics(Standard14Font.Helvetica);
            var descriptor = new FontDescriptor(new FontDescriptor.Builder(name, FontDescriptorFlags.NonSymbolic));

            return type switch
            {
                nameof(Type3Font) => new Type3Font(name, new PdfRectangle(0, 0, 1000, 1000), TransformationMatrix.Identity,
                    encoding, 1, 2, widths, null!, null, null),
                nameof(Type1FontSimple) => new Type1FontSimple(name, 1, 2, widths, descriptor, encoding, null!, null!),
                nameof(Type1Standard14Font) => new Type1Standard14Font(metrics, encoding),
                nameof(TrueTypeSimpleFont) => new TrueTypeSimpleFont(name, descriptor, null, encoding, null, 1, widths),
                nameof(TrueTypeStandard14FallbackSimpleFont) => new TrueTypeStandard14FallbackSimpleFont(name, metrics, encoding,
                    null!, new TrueTypeStandard14FallbackSimpleFont.MetricOverrides(1, widths)),
                _ => throw new ArgumentOutOfRangeException(nameof(type))
            };
        }

        /// <summary>
        /// Code 1 has a name with a Unicode value, code 2 one without and code 3 one that <see cref="Type3Font"/> does not look up.
        /// </summary>
        private sealed class CountingEncoding : Encoding
        {
            public int Calls { get; private set; }

            public override string EncodingName => "Counting";

            public CountingEncoding()
            {
                Add(1, "a.sc");
                Add(2, "zz");
                Add(3, "c65");
            }

            public override string GetName(int code)
            {
                Calls++;
                return base.GetName(code);
            }
        }
    }
}
