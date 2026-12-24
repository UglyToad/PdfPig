namespace UglyToad.PdfPig.Tests.Images
{
    using UglyToad.PdfPig.Graphics.Colors;
    using UglyToad.PdfPig.Images.Png;
    using UglyToad.PdfPig.Tests.Integration;

    public class PngFromPdfImageFactoryTests
    {
        private static readonly byte[] RgbBlack = new byte[] { 0, 0, 0 };
        private static readonly byte[] RgbWhite = new byte[] { 255, 255, 255 };
        private static readonly byte[][] RgbPalette = new[] { RgbBlack, RgbWhite };

        private static readonly byte[] CmykBlack = new byte[] { 0, 0, 0, 255 };
        private static readonly byte[] CmykWhite = new byte[] { 0, 0, 0, 0 };

        private static readonly byte GrayscaleBlack = 0;
        private static readonly byte GrayscaleWhite = 255;

        [Fact]
        public void CanGeneratePngFromDeviceRgbImageData()
        {
            var pixels = new[]
            {
                RgbWhite, RgbBlack, RgbWhite,
                RgbBlack, RgbWhite, RgbBlack,
                RgbWhite, RgbBlack, RgbWhite
            };

            var image = new TestPdfImage
            {
                ColorSpaceDetails = DeviceRgbColorSpaceDetails.Instance,
                DecodedBytes = pixels.SelectMany(b => b).ToArray(),
                WidthInSamples = 3,
                HeightInSamples = 3
            };

            Assert.True(PngFromPdfImageFactory.TryGenerate(image, out var bytes));
            Assert.True(ImageHelpers.ImagesAreEqual(LoadImage("3x3.png"), bytes));
        }

        [Fact]
        public void CanGeneratePngFromDeviceCMYKImageData()
        {
            var pixels = new[]
            {
                CmykWhite, CmykBlack, CmykWhite,
                CmykBlack, CmykWhite, CmykBlack,
                CmykWhite, CmykBlack, CmykWhite
            };

            var image = new TestPdfImage
            {
                ColorSpaceDetails = DeviceCmykColorSpaceDetails.Instance,
                DecodedBytes = pixels.SelectMany(b => b).ToArray(),
                WidthInSamples = 3,
                HeightInSamples = 3
            };

            Assert.True(PngFromPdfImageFactory.TryGenerate(image, out var bytes));
            Assert.True(ImageHelpers.ImagesAreEqual(LoadImage("3x3.png"), bytes));
        }

        [Fact]
        public void CanGeneratePngFromDeviceGrayscaleImageData()
        {
            var pixels = new[]
            {
                GrayscaleWhite, GrayscaleBlack, GrayscaleWhite,
                GrayscaleBlack, GrayscaleWhite, GrayscaleBlack,
                GrayscaleWhite, GrayscaleBlack, GrayscaleWhite
            };

            var image = new TestPdfImage
            {
                ColorSpaceDetails = DeviceGrayColorSpaceDetails.Instance,
                DecodedBytes = pixels,
                WidthInSamples = 3,
                HeightInSamples = 3
            };

            Assert.True(PngFromPdfImageFactory.TryGenerate(image, out var bytes));
            Assert.True(ImageHelpers.ImagesAreEqual(LoadImage("3x3.png"), bytes));
        }

        [Fact]
        public void CanGeneratePngFromIndexedImageData8bpc()
        {
            var indices = new byte[]
            {
                1, 0, 1,
                0, 1, 0,
                1, 0, 1
            };

            var image = new TestPdfImage
            {
                ColorSpaceDetails = new IndexedColorSpaceDetails(DeviceRgbColorSpaceDetails.Instance, 1, RgbPalette.SelectMany(b => b).ToArray()),
                DecodedBytes = indices,
                WidthInSamples = 3,
                HeightInSamples = 3
            };

            Assert.True(PngFromPdfImageFactory.TryGenerate(image, out var bytes));
            Assert.True(ImageHelpers.ImagesAreEqual(LoadImage("3x3.png"), bytes));
        }

        [Fact]
        public void CanExtractPngFromPdfWithIndexedImageData8bpc()
        {
            var documetFolder = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "..", "..", "Images", "Files"));

            var pdfPath = Path.Combine(documetFolder, "Pdf",  "indexed-png-with-mask.pdf");

            using (PdfDocument document = PdfDocument.Open(pdfPath))
            {
                var page = document.GetPage(1);

                var img = page.GetImages().First();

                var result = img.TryGetPng(out var bytes);

                if (result)
                {
                    var outputPath = Path.Combine(documetFolder, "Pdf", "indexed-png-with-mask.png");

                    File.WriteAllBytes(outputPath, bytes);
                }
            }
        }

        [Fact]
        public void CanGeneratePngFromIndexedImageData1bpc()
        {
            // Indices for a 3x3 RGB image, each index is represented by a single bit
            // 1, 0, 1, 
            // 0, 1, 0,
            // 1, 0, 1
            //
            // A scanline must be at least one byte wide, so the remaining five bits are padding:
            // Byte 0: 10100000  (bits #7 and #5 are 1)
            // Byte 1: 01000000  (bit #6 is 1)
            // Byte 2: 10100000  (bits #7 and #5 are 1)
            //         ||||||||
            // Bit # : 76543210

            var lines = new byte[3];
            lines[0] |= (1 << 7); // Set bit #7 to 1
            lines[0] |= (1 << 5); // Set bit #5 to 1

            lines[1] |= (1 << 6); // Set bit #6 to 1

            lines[2] |= (1 << 7); // Set bit #7 to 1
            lines[2] |= (1 << 5); // Set bit #5 to 1

            var colorTable = RgbPalette.SelectMany(b => b).ToArray();

            var image = new TestPdfImage
            {
                ColorSpaceDetails = new IndexedColorSpaceDetails(DeviceRgbColorSpaceDetails.Instance, 1, colorTable),
                DecodedBytes = lines,
                WidthInSamples = 3,
                HeightInSamples = 3,
                BitsPerComponent = 1
            };

            Assert.True(PngFromPdfImageFactory.TryGenerate(image, out var bytes));
            Assert.True(ImageHelpers.ImagesAreEqual(LoadImage("3x3.png"), bytes));
        }

        [Fact]
        public void CanGeneratePngFromCcittFaxDecodedImageData()
        {
            var decodedBytes = ImageHelpers.LoadFileBytes("ccittfax-decoded.bin");
            var image = new TestPdfImage
            {
                ColorSpaceDetails = IndexedColorSpaceDetails.Stencil(DeviceGrayColorSpaceDetails.Instance),
                DecodedBytes = decodedBytes,
                WidthInSamples = 1800,
                HeightInSamples = 3113,
                BitsPerComponent = 1,
                Decode = [1.0, 0]
            };

            Assert.True(PngFromPdfImageFactory.TryGenerate(image, out var bytes));
            Assert.True(ImageHelpers.ImagesAreEqual(LoadImage("ccittfax.png"), bytes));
        }

        [Fact]
        public void CanGeneratePngFromICCBasedImageData()
        {
            var decodedBytes = ImageHelpers.LoadFileBytes("iccbased-decoded.bin");
            var image = new TestPdfImage
            {
                ColorSpaceDetails = new ICCBasedColorSpaceDetails(
                    numberOfColorComponents: 3,
                    alternateColorSpaceDetails: DeviceRgbColorSpaceDetails.Instance,
                    range: new List<double> { 0, 1, 0, 1, 0, 1 },
                    metadata: null,
                    null),
                DecodedBytes = decodedBytes,
                WidthInSamples = 1,
                HeightInSamples = 1,
                BitsPerComponent = 8
            };

            Assert.True(PngFromPdfImageFactory.TryGenerate(image, out var bytes));
            Assert.True(ImageHelpers.ImagesAreEqual(LoadImage("iccbased.png"), bytes));
        }

        [Fact]
        public void AlternateColorSpaceDetailsIsCurrentlyUsedInPdfPigWhenGeneratingPngsFromICCBasedImageData()
        {
            var decodedBytes = ImageHelpers.LoadFileBytes("iccbased-decoded.bin");
            var iccBasedImage = new TestPdfImage
            {
                ColorSpaceDetails = new ICCBasedColorSpaceDetails(
                    numberOfColorComponents: 3,
                    alternateColorSpaceDetails: DeviceRgbColorSpaceDetails.Instance,
                    range: new List<double> { 0, 1, 0, 1, 0, 1 },
                    metadata: null,
                    null),
                DecodedBytes = decodedBytes,
                WidthInSamples = 1,
                HeightInSamples = 1,
                BitsPerComponent = 8
            };

            var deviceRGBImage = new TestPdfImage
            {
                ColorSpaceDetails = DeviceRgbColorSpaceDetails.Instance,
                DecodedBytes = decodedBytes,
                WidthInSamples = 1,
                HeightInSamples = 1,
                BitsPerComponent = 8
            };

            Assert.True(PngFromPdfImageFactory.TryGenerate(iccBasedImage, out var iccPngBytes));
            Assert.True(PngFromPdfImageFactory.TryGenerate(deviceRGBImage, out var deviceRgbBytes));
            Assert.Equal(iccPngBytes, deviceRgbBytes);
        }

        [Fact]
        public void CanGeneratePngFromCalRGBImageData()
        {
            var decodedBytes = ImageHelpers.LoadFileBytes("calrgb-decoded.bin");
            var image = new TestPdfImage
            {
                ColorSpaceDetails = new CalRGBColorSpaceDetails(
                    whitePoint: [0.95043, 1, 1.09],
                    blackPoint: null,
                    gamma: [2.2, 2.2, 2.2],
                    matrix: [
                        0.41239, 0.21264, 0.01933,
                        0.35758, 0.71517, 0.11919,
                        0.18045, 0.07218, 0.9504]),
                DecodedBytes = decodedBytes,
                WidthInSamples = 153,
                HeightInSamples = 83,
                BitsPerComponent = 8
            };

            Assert.True(PngFromPdfImageFactory.TryGenerate(image, out var bytes));
            Assert.True(ImageHelpers.ImagesAreEqual(LoadImage("calrgb.png"), bytes));
        }

        [Fact]
        public void CanGeneratePngFromCalGrayImageData()
        {
            var decodedBytes = ImageHelpers.LoadFileBytes("calgray-decoded.bin", isCompressed: true);
            var image = new TestPdfImage
            {
                ColorSpaceDetails = new CalGrayColorSpaceDetails(
                    whitePoint: [0.9505000114, 1, 1.0889999866],
                    blackPoint: null,
                    gamma: 2.2000000477),
                DecodedBytes = decodedBytes,
                WidthInSamples = 2480,
                HeightInSamples = 1748,
                BitsPerComponent = 8,
            };

            Assert.True(PngFromPdfImageFactory.TryGenerate(image, out var bytes));
            Assert.True(ImageHelpers.ImagesAreEqual(LoadImage("calgray.png"), bytes));
        }

        [Theory]
        [InlineData(1, false, false)]
        [InlineData(1, true, false)]
        [InlineData(1, true, true)]
        [InlineData(3, false, false)]
        [InlineData(3, true, false)]
        [InlineData(3, true, true)]
        [InlineData(4, false, false)]
        [InlineData(4, true, false)]
        [InlineData(4, true, true)]
        public void PixelsAndSoftMaskReachThePng(int numberOfComponents, bool hasMask, bool reverseMask)
        {
            // Tall enough for the rows to reach the compressor in several pieces.
            const int width = 150;
            const int height = 300;

            var samples = RandomBytes(width * height * numberOfComponents, 1);
            var mask = RandomBytes(width * height, 2);

            var image = new TestPdfImage
            {
                ColorSpaceDetails = numberOfComponents switch
                {
                    1 => DeviceGrayColorSpaceDetails.Instance,
                    3 => DeviceRgbColorSpaceDetails.Instance,
                    _ => DeviceCmykColorSpaceDetails.Instance
                },
                DecodedBytes = samples,
                WidthInSamples = width,
                HeightInSamples = height
            };

            if (hasMask)
            {
                image.MaskImage = new TestPdfImage
                {
                    ColorSpaceDetails = DeviceGrayColorSpaceDetails.Instance,
                    DecodedBytes = mask,
                    WidthInSamples = width,
                    HeightInSamples = height,
                    Decode = reverseMask ? [1.0, 0] : null
                };
            }

            Assert.True(PngFromPdfImageFactory.TryGenerate(image, out var bytes));

            var png = Png.Open(bytes);
            Assert.Equal(hasMask, png.HasAlphaChannel);

            for (var y = 0; y < height; y++)
            {
                for (var x = 0; x < width; x++)
                {
                    var p = (y * width) + x;
                    var s = p * numberOfComponents;
                    var (r, g, b) = numberOfComponents switch
                    {
                        1 => (samples[s], samples[s], samples[s]),
                        3 => (samples[s], samples[s + 1], samples[s + 2]),
                        _ => (FromCmyk(samples[s], samples[s + 3]), FromCmyk(samples[s + 1], samples[s + 3]), FromCmyk(samples[s + 2], samples[s + 3]))
                    };
                    var a = !hasMask ? byte.MaxValue : reverseMask ? (byte)(255 - mask[p]) : mask[p];

                    Assert.Equal(new Pixel(r, g, b, a, false), png.GetPixel(x, y));
                }
            }
        }

        [Theory]
        [InlineData("", 255, 0)]
        [InlineData("/Decode [0 1]", 255, 0)]
        [InlineData("/Decode [1 0]", 0, 255)]
        public void ExplicitMaskReachesThePng(string decode, byte alphaOfZero, byte alphaOfOne)
        {
            // Two red pixels. The mask has the samples 0 and 1, and the 6 bits after them are padding.
            const string content = "q 20 0 0 10 0 0 cm /Im1 Do Q";
            var pdf = IntegrationHelpers.BuildPdf(
                "<< /Type /Catalog /Pages 2 0 R >>",
                "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
                "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 20 10] /Resources << /XObject << /Im1 5 0 R >> >> /Contents 4 0 R >>",
                $"<< /Length {content.Length} >>\nstream\n{content}\nendstream",
                "<< /Type /XObject /Subtype /Image /Width 2 /Height 1 /BitsPerComponent 8 /ColorSpace /DeviceRGB /Mask 6 0 R /Filter /ASCIIHexDecode /Length 13 >>\nstream\nFF0000FF0000>\nendstream",
                $"<< /Type /XObject /Subtype /Image /Width 2 /Height 1 /ImageMask true {decode} /Filter /ASCIIHexDecode /Length 3 >>\nstream\n40>\nendstream");

            using var document = PdfDocument.Open(pdf);
            var image = Assert.Single(document.GetPage(1).GetImages());

            Assert.True(image.TryGetPng(out var bytes));

            var png = Png.Open(bytes);
            Assert.Equal(new Pixel(255, 0, 0, alphaOfZero, false), png.GetPixel(0, 0));
            Assert.Equal(new Pixel(255, 0, 0, alphaOfOne, false), png.GetPixel(1, 0));
        }

        [Theory]
        [InlineData(0, 2, "")]
        [InlineData(2, 0, "")]
        [InlineData(0, 1, "\u0001\u0001\u0001")]
        [InlineData(0, 1, "\n")]
        public void NoPngForAnImageWithoutPixels(int width, int height, string data)
        {
            const string content = "q 10 0 0 10 0 0 cm /Im1 Do Q";
            var pdf = IntegrationHelpers.BuildPdf(
                "<< /Type /Catalog /Pages 2 0 R >>",
                "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
                "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] /Resources << /XObject << /Im1 5 0 R >> >> /Contents 4 0 R >>",
                $"<< /Length {content.Length} >>\nstream\n{content}\nendstream",
                $"<< /Type /XObject /Subtype /Image /Width {width} /Height {height} /BitsPerComponent 8 /ColorSpace /DeviceRGB /Length {data.Length} >>\nstream\n{data}\nendstream");

            using var document = PdfDocument.Open(pdf);
            var image = Assert.Single(document.GetPage(1).GetImages());

            Assert.False(image.TryGetPng(out _));
        }

        [Fact]
        public void NoPngForAnInlineImageWithoutPixels()
        {
            const string content = "q 10 0 0 10 0 0 cm BI /W 0 /H 1 /BPC 8 /CS /RGB ID\nEI Q";
            var pdf = IntegrationHelpers.BuildPdf(
                "<< /Type /Catalog /Pages 2 0 R >>",
                "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
                "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] /Contents 4 0 R >>",
                $"<< /Length {content.Length} >>\nstream\n{content}\nendstream");

            using var document = PdfDocument.Open(pdf);
            var image = Assert.Single(document.GetPage(1).GetImages());

            Assert.False(image.TryGetPng(out _));
        }

        [Fact]
        public void LargeDimensionsDoNotWrapAroundInTheSizeCheck()
        {
            // 2^29 by 8 samples are 2^32, which is 0 in an int.
            var image = new TestPdfImage
            {
                ColorSpaceDetails = DeviceGrayColorSpaceDetails.Instance,
                WidthInSamples = 1 << 29,
                HeightInSamples = 8
            };

            Assert.False(PngFromPdfImageFactory.IsCorrectlySized(image, []));
        }

        [Fact]
        public void NoSoftMaskFromLessThanHalfOfItsSamples()
        {
            // As for the image itself, less than half of the samples give none, so the image goes without its mask.
            var image = new TestPdfImage
            {
                ColorSpaceDetails = DeviceGrayColorSpaceDetails.Instance,
                DecodedBytes = new byte[] { 10, 20, 30, 40 },
                WidthInSamples = 2,
                HeightInSamples = 2,
                MaskImage = new TestPdfImage
                {
                    ColorSpaceDetails = DeviceGrayColorSpaceDetails.Instance,
                    DecodedBytes = new byte[] { 255 },
                    WidthInSamples = 2,
                    HeightInSamples = 2
                }
            };

            Assert.True(PngFromPdfImageFactory.TryGenerate(image, out var bytes));
            Assert.False(Png.Open(bytes).HasAlphaChannel);
        }

        private static byte FromCmyk(byte color, byte black) => (byte)(255 * (1 - (color / 255d)) * (1 - (black / 255d)));

        private static byte[] RandomBytes(int length, int seed)
        {
            var bytes = new byte[length];
            new Random(seed).NextBytes(bytes);
            return bytes;
        }

        private static byte[] LoadImage(string name)
        {
            return ImageHelpers.LoadFileBytes(name);
        }
    }
}
