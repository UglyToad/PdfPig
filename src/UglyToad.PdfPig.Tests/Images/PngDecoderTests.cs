namespace UglyToad.PdfPig.Tests.Images
{
    using UglyToad.PdfPig.Core;
    using UglyToad.PdfPig.Images.Png;
    using UglyToad.PdfPig.Writer;

    public class PngDecoderTests
    {
        public static IEnumerable<object[]> AllColorTypesAndBitDepths()
        {
            foreach (var bitDepth in new byte[] { 1, 2, 4, 8, 16 })
            {
                yield return [TestPngEncoder.Gray, bitDepth];
            }

            foreach (var bitDepth in new byte[] { 1, 2, 4, 8 })
            {
                yield return [TestPngEncoder.Palette, bitDepth];
            }

            foreach (var colorType in new[] { TestPngEncoder.Rgb, TestPngEncoder.GrayAlpha, TestPngEncoder.Rgba })
            {
                foreach (var bitDepth in new byte[] { 8, 16 })
                {
                    yield return [colorType, bitDepth];
                }
            }
        }

        public static IEnumerable<object[]> EightAndSixteenBitColorTypes()
        {
            foreach (var colorType in new[] { TestPngEncoder.Gray, TestPngEncoder.Rgb, TestPngEncoder.GrayAlpha, TestPngEncoder.Rgba })
            {
                foreach (var bitDepth in new byte[] { 8, 16 })
                {
                    yield return [colorType, bitDepth];
                }
            }
        }

        private static readonly (int width, int height)[] Sizes =
        [
            (1, 1),
            (10, 3),
            (13, 11),
            (3, 17),
            (17, 3),
            (8, 8),
            (33, 9)
        ];

        [Theory]
        [InlineData(1, 8)]
        [InlineData(1, 10)]
        [InlineData(1, 13)]
        [InlineData(2, 8)]
        [InlineData(2, 10)]
        [InlineData(2, 13)]
        [InlineData(4, 8)]
        [InlineData(4, 10)]
        [InlineData(4, 13)]
        [InlineData(8, 10)]
        [InlineData(16, 10)]
        public void GrayscaleSamplesAreScaledToEightBits(byte bitDepth, int width)
        {
            const int height = 5;
            var samples = CreateSamples(width, height, 1, bitDepth, seed: width * bitDepth);

            var png = Png.Open(TestPngEncoder.Encode(width, height, bitDepth, TestPngEncoder.Gray, samples, interlaced: false));

            AssertPixelsMatchSource(png, TestPngEncoder.Gray, bitDepth, samples, palette: null, trns: null);
        }

        [Fact]
        public void LargeOneBitGrayscaleDoesNotReadPastTheData()
        {
            const int width = 1001;
            const int height = 300;
            var samples = CreateSamples(width, height, 1, 1, seed: 1);

            var png = Png.Open(TestPngEncoder.Encode(width, height, 1, TestPngEncoder.Gray, samples, interlaced: false));

            AssertPixelsMatchSource(png, TestPngEncoder.Gray, 1, samples, palette: null, trns: null);
        }

        [Theory]
        [InlineData(1, 10)]
        [InlineData(1, 3)]
        [InlineData(1, 16)]
        [InlineData(2, 10)]
        [InlineData(2, 3)]
        [InlineData(2, 16)]
        [InlineData(4, 10)]
        [InlineData(4, 3)]
        [InlineData(4, 16)]
        [InlineData(8, 10)]
        public void PaletteRowsStartAtTheRightByte(byte bitDepth, int width)
        {
            const int height = 4;
            var samples = CreateSamples(width, height, 1, bitDepth, seed: width + bitDepth);
            var palette = CreatePalette(1 << bitDepth);

            var png = Png.Open(TestPngEncoder.Encode(width, height, bitDepth, TestPngEncoder.Palette, samples, interlaced: false, plte: palette));

            AssertPixelsMatchSource(png, TestPngEncoder.Palette, bitDepth, samples, palette, trns: null);
        }

        [Fact]
        public void PaletteWithTransparencyGivesAlpha()
        {
            const int width = 10;
            const int height = 3;
            var samples = CreateSamples(width, height, 1, 2, seed: 3);
            var palette = CreatePalette(4);
            var trns = new byte[] { 0, 128 };

            var png = Png.Open(TestPngEncoder.Encode(width, height, 2, TestPngEncoder.Palette, samples, interlaced: true, plte: palette, trns: trns));

            Assert.True(png.HasAlphaChannel);
            AssertPixelsMatchSource(png, TestPngEncoder.Palette, 2, samples, palette, trns);
        }

        [Theory]
        [MemberData(nameof(AllColorTypesAndBitDepths))]
        public void InterlacedImageGivesTheSamePixelsAsNonInterlaced(byte colorType, byte bitDepth)
        {
            foreach (var (width, height) in Sizes)
            {
                var spp = TestPngEncoder.SamplesPerPixel(colorType);
                var samples = CreateSamples(width, height, spp, bitDepth, seed: width * 31 + height);
                var palette = colorType == TestPngEncoder.Palette ? CreatePalette(1 << bitDepth) : null;

                var plain = Png.Open(TestPngEncoder.Encode(width, height, bitDepth, colorType, samples, interlaced: false, plte: palette));
                var interlaced = Png.Open(TestPngEncoder.Encode(width, height, bitDepth, colorType, samples, interlaced: true, plte: palette));

                for (var y = 0; y < height; y++)
                {
                    for (var x = 0; x < width; x++)
                    {
                        var expected = plain.GetPixel(x, y);
                        var actual = interlaced.GetPixel(x, y);
                        Assert.True(expected == actual, $"{width}x{height} pixel ({x}, {y}): expected {expected}, got {actual}.");
                    }
                }

                if (colorType == TestPngEncoder.Gray || colorType == TestPngEncoder.Palette)
                {
                    AssertPixelsMatchSource(interlaced, colorType, bitDepth, samples, palette, trns: null);
                }
            }
        }

        [Theory]
        [MemberData(nameof(EightAndSixteenBitColorTypes))]
        public void EightAndSixteenBitImagesMatchTheSource(byte colorType, byte bitDepth)
        {
            const int width = 13;
            const int height = 11;
            var spp = TestPngEncoder.SamplesPerPixel(colorType);
            var samples = CreateSamples(width, height, spp, bitDepth, seed: colorType * 100 + bitDepth);

            foreach (var interlaced in new[] { false, true })
            {
                var png = Png.Open(TestPngEncoder.Encode(width, height, bitDepth, colorType, samples, interlaced));

                for (var y = 0; y < height; y++)
                {
                    for (var x = 0; x < width; x++)
                    {
                        var pixel = png.GetPixel(x, y);
                        var start = (y * width + x) * spp;

                        // Only compare the high byte, the library rounds some 16-bit samples and truncates others.
                        int High(int s) => bitDepth == 16 ? samples[start + s] >> 8 : samples[start + s];

                        var (r, g, b, a) = colorType switch
                        {
                            TestPngEncoder.Gray => (High(0), High(0), High(0), 255),
                            TestPngEncoder.GrayAlpha => (High(0), High(0), High(0), High(1)),
                            TestPngEncoder.Rgb => (High(0), High(1), High(2), 255),
                            _ => (High(0), High(1), High(2), High(3)),
                        };

                        var tolerance = bitDepth == 16 ? 1 : 0;
                        Assert.InRange(pixel.R, r - tolerance, r + tolerance);
                        Assert.InRange(pixel.G, g - tolerance, g + tolerance);
                        Assert.InRange(pixel.B, b - tolerance, b + tolerance);
                        Assert.InRange(pixel.A, a - tolerance, a + tolerance);
                    }
                }
            }
        }

        [Fact]
        public void PaletteImageWithoutPaletteThrows()
        {
            var png = TestPngEncoder.Encode(8, 1, 1, TestPngEncoder.Palette, new int[8], interlaced: false);

            Assert.Throws<InvalidOperationException>(() => Png.Open(png));
        }

        [Theory]
        [InlineData(TestPngEncoder.Gray, 1, false)]
        [InlineData(TestPngEncoder.Palette, 2, false)]
        [InlineData(TestPngEncoder.Palette, 8, true)]
        [InlineData(TestPngEncoder.Gray, 8, true)]
        public void AddPngWritesThePixels(byte colorType, byte bitDepth, bool interlaced)
        {
            const int width = 13;
            const int height = 11;
            var samples = CreateSamples(width, height, 1, bitDepth, seed: 5);
            var palette = colorType == TestPngEncoder.Palette ? CreatePalette(1 << bitDepth) : null;
            var png = TestPngEncoder.Encode(width, height, bitDepth, colorType, samples, interlaced, palette);

            using var builder = new PdfDocumentBuilder();
            builder.AddPage(100, 100).AddPng(png, new PdfRectangle(0, 0, 100, 100));

            using var document = PdfDocument.Open(builder.Build());
            Assert.True(Assert.Single(document.GetPage(1).GetImages()).TryGetBytesAsMemory(out var rgb));

            var expected = samples.SelectMany(x => palette is null
                ? Enumerable.Repeat((byte)(x * 255 / ((1 << bitDepth) - 1)), 3)
                : palette.Skip(x * 3).Take(3));
            Assert.Equal(expected.ToArray(), rgb.ToArray());
        }

        private static void AssertPixelsMatchSource(Png png, byte colorType, byte bitDepth, int[] samples, byte[] palette, byte[] trns)
        {
            for (var y = 0; y < png.Height; y++)
            {
                for (var x = 0; x < png.Width; x++)
                {
                    var sample = samples[y * png.Width + x];
                    Pixel expected;
                    if (colorType == TestPngEncoder.Palette)
                    {
                        var alpha = trns != null && sample < trns.Length ? trns[sample] : (byte)255;
                        expected = new Pixel(palette[sample * 3], palette[sample * 3 + 1], palette[sample * 3 + 2], alpha, false);
                    }
                    else
                    {
                        var gray = bitDepth == 16
                            ? (byte)Math.Round(255 * sample / 65535.0)
                            : (byte)(sample * 255 / ((1 << bitDepth) - 1));
                        expected = new Pixel(gray, gray, gray, 255, true);
                    }

                    var actual = png.GetPixel(x, y);
                    Assert.True(expected == actual, $"Pixel ({x}, {y}) of {png.Width}x{png.Height}: expected {expected}, got {actual}.");
                }
            }
        }

        private static int[] CreateSamples(int width, int height, int samplesPerPixel, int bitDepth, int seed)
        {
            var random = new Random(seed);
            var max = (1 << bitDepth) - 1;
            var samples = new int[width * height * samplesPerPixel];
            for (var i = 0; i < samples.Length; i++)
            {
                samples[i] = random.Next(max + 1);
            }

            // Make sure the extremes are present.
            samples[0] = 0;
            samples[samples.Length - 1] = max;
            return samples;
        }

        private static byte[] CreatePalette(int entries)
        {
            var palette = new byte[entries * 3];
            for (var i = 0; i < entries; i++)
            {
                palette[i * 3] = (byte)(i * 37 + 11);
                palette[i * 3 + 1] = (byte)(255 - i * 53);
                palette[i * 3 + 2] = (byte)(i * 91 + 7);
            }

            return palette;
        }
    }
}
