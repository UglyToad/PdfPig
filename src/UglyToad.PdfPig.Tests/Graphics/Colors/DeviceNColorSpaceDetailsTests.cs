namespace UglyToad.PdfPig.Tests.Graphics.Colors
{
    using PdfPig.Functions;
    using PdfPig.Graphics.Colors;
    using PdfPig.Images;
    using PdfPig.Tokens;

    public class DeviceNColorSpaceDetailsTests
    {
        [Fact]
        public void OneComponentImageGivesEachByteItsOwnColour()
        {
            // Every byte twice
            var samples = Enumerable.Range(0, 512).Select(i => (byte)i).ToArray();
            var tint = new FirstSecondAndLastComponent(1);

            var converted = ConvertRow(samples, 1, tint);

            Assert.Equal(samples.SelectMany(b => new[] { b, b, b }), converted);
            Assert.Equal(256, tint.Calls);
        }

        [Theory]
        [InlineData(2)]
        [InlineData(8)]
        [InlineData(9)]
        public void ImageGivesEachPixelItsOwnColour(int components)
        {
            // Twelve pixels, eight colours: colours that must not share a cache entry, such as (0, 31) and (1, 0) or
            // (1, 0) and (0, 128), a pixel twice in a row, pixels that differ from the one before only in the first, the
            // last or a middle component, and a colour that comes back after one from the cache.
            byte[][] pixels = [[0, 31], [1, 0], [0, 127], [4, 3], [1, 31], [1, 31], [0, 31], [0, 31], [1, 0], [0, 31], [0, 128], [0, 128]];
            pixels = pixels.Select(p => p.Concat(new byte[components - 2]).ToArray()).ToArray();
            pixels[7][components - 1] = 5;
            pixels[9][components - 1] = 5;
            pixels[11][components / 2] = 7;
            var tint = new FirstSecondAndLastComponent(components);

            var converted = ConvertRow(pixels.SelectMany(p => p).ToArray(), components, tint);

            Assert.Equal(pixels.SelectMany(p => new[] { p[0], p[1], p[components - 1] }), converted);
            Assert.Equal(8, tint.Calls);
        }

        [Theory]
        [InlineData(3)]
        [InlineData(9)]
        public void CacheIsClearedAfter65536Colours(int components)
        {
            // 65,536 colours fill the cache, and three of them come from it again. A new colour clears the cache, so
            // the colour before it is computed again right after it, and both come from the cache when they return.
            var pixels = new List<byte[]>();
            for (var i = 0; i < 65536; i++)
            {
                var pixel = new byte[components];
                pixel[0] = (byte)(i >> 8);
                pixel[1] = (byte)i;
                pixels.Add(pixel);
            }

            var newColour = new byte[components];
            newColour[components - 1] = 1;
            pixels.Add(pixels[0]);
            pixels.Add(pixels[2]);
            pixels.Add(pixels[1]);
            pixels.Add(newColour);
            pixels.Add(pixels[1]);
            pixels.Add(newColour);
            pixels.Add(pixels[1]);
            pixels.Add(newColour);
            var tint = new FirstSecondAndLastComponent(components);

            var converted = ConvertRow(pixels.SelectMany(p => p).ToArray(), components, tint);

            Assert.Equal(pixels.SelectMany(p => new[] { p[0], p[1], p[components - 1] }), converted);
            Assert.Equal(65536 + 2, tint.Calls);
        }

        private static byte[] ConvertRow(byte[] samples, int components, PdfFunction tint)
        {
            var names = Enumerable.Range(0, components).Select(c => NameToken.Create($"C{c}")).ToArray();
            var deviceN = new DeviceNColorSpaceDetails(names, DeviceRgbColorSpaceDetails.Instance, tint);

            return ColorSpaceDetailsByteConverter.Convert(deviceN, samples, 8, samples.Length / components, 1).ToArray();
        }

        /// <summary>
        /// Gives the first, second and last component as red, green and blue, and counts its calls.
        /// </summary>
        private sealed class FirstSecondAndLastComponent : PdfFunction
        {
            public FirstSecondAndLastComponent(int components)
                : base(new DictionaryToken(new Dictionary<NameToken, IToken>()), UnitIntervals(components), UnitIntervals(3))
            {
            }

            public int Calls { get; private set; }

            public override FunctionTypes FunctionType => FunctionTypes.Exponential;

            public override int Eval(ReadOnlySpan<double> input, Span<double> output)
            {
                Calls++;
                output[0] = input[0];
                output[1] = input[input.Length > 1 ? 1 : 0];
                output[2] = input[input.Length - 1];
                return 3;
            }

            private static ArrayToken UnitIntervals(int count)
            {
                return new ArrayToken(Enumerable.Range(0, 2 * count).Select(i => (IToken)new NumericToken(i % 2)).ToArray());
            }
        }
    }
}
