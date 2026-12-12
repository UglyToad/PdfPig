namespace UglyToad.PdfPig.Tests.Images
{
    using PdfPig.Graphics.Colors;
    using PdfPig.Graphics.Core;
    using PdfPig.Images;
    using PdfPig.Images.Png;
    using PdfPig.Tests.Integration;

    /// <summary>
    /// <see cref="ColorSpaceDetailsByteConverter"/> is given the bytes from <see cref="Content.IPdfImage.TryGetBytesAsMemory"/>,
    /// which an image hands out again on every call, so converting them must leave them as they are.
    /// </summary>
    public class ColorSpaceDetailsByteConverterTests
    {
        [Fact]
        public void SixteenBitSamplesLeaveTheInputAsItIs()
        {
            AssertConverts(DeviceGrayColorSpaceDetails.Instance, [0x12, 0x34, 0xAB, 0xCD], 16, 2, 1, null, [0x12, 0xAB]);
        }

        [Theory]
        [InlineData(1, new byte[] { 1, 2, 3, 4, 9, 9 }, new byte[] { 1, 2, 3, 4 })]
        [InlineData(3, new byte[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 99, 99, 99, 99, 99, 99 }, new byte[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12 })]
        [InlineData(4, new byte[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 99, 99, 99, 99, 99, 99, 99, 99 }, new byte[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16 })]
        public void TrailingDataLeavesTheInputAsItIs(int components, byte[] input, byte[] expected)
        {
            // Data for three rows of an image two pixels wide and two rows high. As in #1183, the rows are read one
            // after another and the data after the last row is left out.
            AssertConverts(DeviceColorSpace(components), input, 8, 2, 2, null, expected);
        }

        [Fact]
        public void TrailingDataOfLessThanARow()
        {
            // Indexed samples followed by an end-of-line marker.
            var indexed = new IndexedColorSpaceDetails(DeviceGrayColorSpaceDetails.Instance, 3, [10, 20, 30, 40]);

            AssertConverts(indexed, [0, 1, 2, 3, 0, 1, 2, 3, 0, 0x0D, 0x0A], 8, 3, 3, null, [10, 20, 30, 40, 10, 20, 30, 40, 10]);
        }

        [Fact]
        public void TrailingDataWithSixteenBitSamples()
        {
            AssertConverts(DeviceGrayColorSpaceDetails.Instance, [0x12, 0x34, 0xAB, 0xCD, 0x56, 0x78, 0xEF, 0x01, 0x99, 0x99, 0x99, 0x99],
                16, 2, 2, null, [0x12, 0xAB, 0x56, 0xEF]);
        }

        [Theory]
        [InlineData(1, new byte[] { 10, 20, 30, 40, 50 }, new byte[] { 10, 20, 30, 40, 50, 0 })]
        [InlineData(3, new byte[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16 }, new byte[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 0, 0 })]
        [InlineData(4, new byte[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 21, 22 }, new byte[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 21, 22, 0, 0 })]
        public void ShortData(int components, byte[] input, byte[] expected)
        {
            // An image two pixels wide and three rows high whose data ends early. The samples keep their places
            // and the missing ones are 0.
            AssertConverts(DeviceColorSpace(components), input, 8, 2, 3, null, expected);
        }

        [Fact]
        public void ShortDataWithHalfOfTheSamples()
        {
            AssertConverts(DeviceGrayColorSpaceDetails.Instance, [10, 20, 30], 8, 2, 3, null, [10, 20, 30, 0, 0, 0]);
        }

        [Fact]
        public void ShortDataWithSixteenBitSamples()
        {
            AssertConverts(DeviceGrayColorSpaceDetails.Instance, [0x12, 0x34, 0xAB, 0xCD, 0x56, 0x78], 16, 2, 2, null, [0x12, 0xAB, 0x56, 0]);
        }

        [Fact]
        public void ShortDataWithLessThanHalfOfTheSamplesGivesNoSamples()
        {
            AssertConverts(DeviceGrayColorSpaceDetails.Instance, [10, 20], 8, 2, 3, null, []);

            // Four of nine samples, and with more components two of six pixels.
            AssertConverts(DeviceGrayColorSpaceDetails.Instance, [10, 20, 30, 40], 8, 3, 3, null, []);
            AssertConverts(DeviceRgbColorSpaceDetails.Instance, [1, 2, 3, 4, 5, 6], 8, 2, 3, null, []);
            AssertConverts(DeviceCmykColorSpaceDetails.Instance, [1, 2, 3, 4, 5, 6, 7, 8], 8, 2, 3, null, []);

            // At 16 bits the samples count, not the bytes: four bytes hold two of six samples.
            AssertConverts(DeviceGrayColorSpaceDetails.Instance, [0x12, 0x34, 0xAB, 0xCD], 16, 3, 2, null, []);

            // An image of a million samples with ten bytes of data, at each bit depth.
            var input = new byte[10];

            foreach (var bitsPerComponent in new[] { 1, 2, 4, 8, 16 })
            {
#if NET
                var allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
#endif
                var result = ColorSpaceDetailsByteConverter.Convert(DeviceGrayColorSpaceDetails.Instance, input, bitsPerComponent, 1000, 1000, null, RenderingIntent.RelativeColorimetric);
#if NET
                Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - allocatedBefore, 0, 64 * 1024);
#endif

                Assert.True(result.IsEmpty);
            }

            var image = new TestPdfImage
            {
                ColorSpaceDetails = DeviceGrayColorSpaceDetails.Instance,
                DecodedBytes = input,
                WidthInSamples = 1000,
                HeightInSamples = 1000
            };

            Assert.False(image.TryGetPng(out _));
        }

        [Fact]
        public void ShortIndexedSamplesAllocateOneBuffer()
        {
            // The indices are padded in a buffer of the converter's own, so the lookup can work in it.
            var indexed = new IndexedColorSpaceDetails(DeviceGrayColorSpaceDetails.Instance, 255,
                Enumerable.Range(0, 256).Select(x => (byte)x).ToArray());
            var input = new byte[768 * 1024];

#if NET
            var allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
#endif
            var result = ColorSpaceDetailsByteConverter.Convert(indexed, input, 8, 1024, 1024, null, RenderingIntent.RelativeColorimetric);
#if NET
            Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - allocatedBefore, 1024 * 1024, (1024 * 1024) + (64 * 1024));
#endif

            Assert.Equal(1024 * 1024, result.Length);
        }

        [Fact]
        public void TryGetPngWithShortIndexedData()
        {
            // As on page 2 of PDFBOX-492-4.jar-8.pdf, the data ends after 77 % of the samples. The rows are red, green
            // and blue in turn, and the missing indices are 0.
            byte[] palette = [0, 0, 0, 255, 0, 0, 0, 255, 0, 0, 0, 255];
            var indices = Enumerable.Range(0, 77).Select(i => (byte)(((i / 10) % 3) + 1)).ToArray();
            var image = new TestPdfImage
            {
                ColorSpaceDetails = new IndexedColorSpaceDetails(DeviceRgbColorSpaceDetails.Instance, 3, palette),
                DecodedBytes = indices,
                WidthInSamples = 10,
                HeightInSamples = 10
            };

            Assert.True(image.TryGetPng(out var bytes));
            var png = Png.Open(bytes);

            for (var i = 0; i < 100; i++)
            {
                var index = i < indices.Length ? indices[i] : 0;
                Assert.Equal(new Pixel(palette[3 * index], palette[(3 * index) + 1], palette[(3 * index) + 2], byte.MaxValue, false),
                    png.GetPixel(i % 10, i / 10));
            }
        }

        [Theory]
        [InlineData(0, 2)]
        [InlineData(2, 0)]
        [InlineData(-1, 2)]
        [InlineData(2, -1)]
        public void ImageWithoutPixels(int width, int height)
        {
            AssertConverts(DeviceGrayColorSpaceDetails.Instance, [1], 8, width, height, null, []);
        }

        [Fact]
        public void ImageWithMoreSamplesThanAnArrayHolds()
        {
            // 3 by 1431655767 samples are 2^32 + 5, which is 5 in an int.
            AssertConverts(DeviceGrayColorSpaceDetails.Instance, [1, 2, 3, 4, 5, 6, 7, 8, 9, 10], 8, 3, 1431655767, null, []);

            // A row of int.MaxValue CMYK pixels has more samples than an int holds, and the image more than a long.
            AssertConverts(DeviceCmykColorSpaceDetails.Instance, [1, 2, 3, 4, 5, 6, 7, 8, 9, 10], 8, int.MaxValue, int.MaxValue, null, []);
        }

        [Fact]
        public void DecodeArrayLeavesTheInputAsItIs()
        {
            AssertConverts(DeviceGrayColorSpaceDetails.Instance, [0, 64, 128, 255], 8, 4, 1, [1.0, 0.0], [255, 191, 127, 0]);
        }

        [Fact]
        public void ShortDataWithDecodeArray()
        {
            // As in MuPDF the missing sample is 0 before the Decode array, which turns it into 255.
            AssertConverts(DeviceGrayColorSpaceDetails.Instance, [0, 64, 128], 8, 4, 1, [1.0, 0.0], [255, 191, 127, 255]);
        }

        [Fact]
        public void DecodeArrayOnIndexedLeavesTheInputAsItIs()
        {
            // The Decode array turns index i into 255 - i.
            var indexed = new IndexedColorSpaceDetails(DeviceGrayColorSpaceDetails.Instance, 255,
                Enumerable.Range(0, 256).Select(x => (byte)(x / 2)).ToArray());

            AssertConverts(indexed, [0, 1, 2, 255], 8, 4, 1, [255.0, 0.0], [127, 127, 126, 0]);
        }

        [Fact]
        public void NothingToConvertReturnsTheInput()
        {
            byte[] input = [0, 64, 128, 255];

            var result = ColorSpaceDetailsByteConverter.Convert(DeviceGrayColorSpaceDetails.Instance, input, 8, 4, 1, null, RenderingIntent.RelativeColorimetric);

            Assert.True(result.Overlaps(input));
        }

        [Fact]
        public void IndexedOnOneComponentWithDecodeArrayAllocatesOneBuffer()
        {
            // The decoded indices are in a buffer of the converter's own, so the colours can go over them.
            var indexed = new IndexedColorSpaceDetails(DeviceGrayColorSpaceDetails.Instance, 255,
                Enumerable.Range(0, 256).Select(x => (byte)x).ToArray());
            double[] decode = [255.0, 0.0];
            var input = new byte[1024 * 1024];

#if NET
            var allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
#endif
            var result = ColorSpaceDetailsByteConverter.Convert(indexed, input, 8, 1024, 1024, decode, RenderingIntent.RelativeColorimetric);
#if NET
            Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - allocatedBefore, input.Length, input.Length + 64 * 1024);
#endif

            Assert.Equal(255, result[0]);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void UnpackedIndexedSamplesAllocateOneBuffer(bool withDecode)
        {
            // The indices are unpacked into a buffer of the converter's own, one byte each, so decoding and the
            // lookup can work in it.
            var indexed = new IndexedColorSpaceDetails(DeviceGrayColorSpaceDetails.Instance, 255,
                Enumerable.Range(0, 256).Select(x => (byte)x).ToArray());
            double[]? decode = withDecode ? [15.0, 0.0] : null;
            var input = new byte[512 * 1024];

#if NET
            var allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
#endif
            var result = ColorSpaceDetailsByteConverter.Convert(indexed, input, 4, 1024, 1024, decode, RenderingIntent.RelativeColorimetric);
#if NET
            Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - allocatedBefore, 2 * input.Length, 2 * input.Length + 64 * 1024);
#endif

            Assert.Equal(withDecode ? 15 : 0, result[0]);
        }

        [Fact]
        public void IndexedOnOneComponentLeavesTheInputAsItIs()
        {
            // The last index is above hival, so it is read as hival.
            var indexed = new IndexedColorSpaceDetails(DeviceGrayColorSpaceDetails.Instance, 2, [10, 20, 30]);

            AssertConverts(indexed, [0, 1, 2, 7], 8, 4, 1, null, [10, 20, 30, 30]);
        }

        [Fact]
        public void IndexAboveHivalLeavesTheInputAsItIs()
        {
            var indexed = new IndexedColorSpaceDetails(DeviceRgbColorSpaceDetails.Instance, 1, [0, 0, 0, 255, 255, 255]);

            AssertConverts(indexed, [0, 1, 5], 8, 3, 1, null, [0, 0, 0, 255, 255, 255, 255, 255, 255]);
        }

        [Fact]
        public void UnpackedSamplesWithStridePadding()
        {
            // Four bits a sample and rows padded to whole bytes, so each row ends in half a byte to drop.
            AssertConverts(DeviceGrayColorSpaceDetails.Instance, [0x12, 0x30, 0x45, 0x60], 4, 3, 2, null, [17, 34, 51, 68, 85, 102]);
        }

        [Fact]
        public void UnpackedIndexedSamples()
        {
            // A one-bit scan stored as Indexed on DeviceGray. The lookup works in the unpacked samples.
            var indexed = new IndexedColorSpaceDetails(DeviceGrayColorSpaceDetails.Instance, 1, [0, 255]);

            AssertConverts(indexed, [0b1010_0000, 0b0100_0000], 1, 3, 2, null, [255, 0, 255, 0, 255, 0]);
        }

        [Theory]
        [InlineData(3, 4, new byte[] { 0x12, 0x3F, 0x45, 0x6F }, new byte[] { 17, 34, 51, 68, 85, 102 })]
        [InlineData(3, 1, new byte[] { 0b1011_1111, 0b0111_1111 }, new byte[] { 255, 0, 255, 0, 255, 255 })]
        [InlineData(4, 1, new byte[] { 0b1010_1111, 0b0101_1111 }, new byte[] { 255, 0, 255, 0, 0, 255, 0, 255 })]
        public void UnpackedSamplesWithMoreThanOneComponent(int components, int bitsPerComponent, byte[] input, byte[] expected)
        {
            // An image one pixel wide and two rows high. Each row is padded to whole bytes with bits that are set.
            ColorSpaceDetails details = components == 3 ? DeviceRgbColorSpaceDetails.Instance : DeviceCmykColorSpaceDetails.Instance;

            AssertConverts(details, input, bitsPerComponent, 1, 2, null, expected);
        }

        [Fact]
        public void UnpackedSamplesWithMoreThanOneComponentAcrossBytes()
        {
            // Three pixels of two-bit RGB make 18 bits a row, so each row ends in six padding bits.
            AssertConverts(DeviceRgbColorSpaceDetails.Instance, [0xC6, 0xC5, 0xBF, 0x2F, 0xD8, 0x7F], 2, 3, 2, null,
                [255, 0, 85, 170, 255, 0, 85, 85, 170, 0, 170, 255, 255, 255, 85, 170, 0, 85]);
        }

        [Fact]
        public void UnpackedSamplesEndingInsideARow()
        {
            // Four bits a sample in rows of two bytes, and the data ends halfway through the second row.
            AssertConverts(DeviceGrayColorSpaceDetails.Instance, [0x12, 0x3F, 0x45], 4, 3, 2, null, [17, 34, 51, 68, 85, 0]);
        }

        [Fact]
        public void UnpackedSamplesEndingBeforeTheLastRow()
        {
            // Four bits a sample in rows of two bytes, and the data ends halfway through the second of three rows.
            AssertConverts(DeviceGrayColorSpaceDetails.Instance, [0x12, 0x3F, 0x45], 4, 3, 3, null, [17, 34, 51, 68, 85, 0, 0, 0, 0]);
        }

        [Fact]
        public void UnpackedSamplesOfARowThatEndsEarly()
        {
            // The samples in the data count, not the row they start: one byte holds 8 of 32 one-bit samples, and
            // three bytes hold 6 of 16 four-bit samples.
            AssertConverts(DeviceGrayColorSpaceDetails.Instance, [0xA5], 1, 16, 2, null, []);
            AssertConverts(DeviceGrayColorSpaceDetails.Instance, [0x12, 0x34, 0x56], 4, 8, 2, null, []);

            // Ten bytes of an image of a million one-bit samples.
            var input = new byte[10];

#if NET
            var allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
#endif
            var result = ColorSpaceDetailsByteConverter.Convert(DeviceGrayColorSpaceDetails.Instance, input, 1, 100_000, 10, null, RenderingIntent.RelativeColorimetric);
#if NET
            Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - allocatedBefore, 0, 64 * 1024);
#endif

            Assert.True(result.IsEmpty);
        }

        [Fact]
        public void UnpackedSamplesWithAnEndOfLineAfterTheLastRow()
        {
            AssertConverts(DeviceGrayColorSpaceDetails.Instance, [0b1010_1010, 0b0101_0101, 0x0D], 1, 8, 2, null,
                [255, 0, 255, 0, 255, 0, 255, 0, 0, 255, 0, 255, 0, 255, 0, 255]);
        }

        [Fact]
        public void UnpackedSamplesOfAnImageWithoutWidth()
        {
            AssertConverts(DeviceGrayColorSpaceDetails.Instance, [0xFF, 0xFF], 1, 0, 2, null, []);
        }

        [Theory]
        [InlineData(3)]
        [InlineData(12)]
        public void TryGetPngWithUnsupportedBitsPerComponent(int bitsPerComponent)
        {
            // ISO 32000-1 allows 1, 2, 4, 8 and 16 bits a component.
            var image = new TestPdfImage
            {
                ColorSpaceDetails = DeviceRgbColorSpaceDetails.Instance,
                DecodedBytes = new byte[2 * (((9 * bitsPerComponent) + 7) / 8)],
                BitsPerComponent = bitsPerComponent,
                WidthInSamples = 3,
                HeightInSamples = 2
            };

            Assert.False(image.TryGetPng(out _));
        }

        [Fact]
        public void TryGetPngWithAnEndOfLineAfterTheLastRow()
        {
            // One-bit images without a filter, 96 by 64 pixels, whose data ends in a carriage return after the last row.
            var path = IntegrationHelpers.GetDocumentPath("ssm2163.pdf");
            using var document = PdfDocument.Open(path, new ParsingOptions { UseLenientParsing = true, SkipMissingFonts = true });

            var images = document.GetPage(7).GetImages().ToArray();

            Assert.Equal(3, images.Length);
            foreach (var image in images)
            {
                Assert.True(image.TryGetBytesAsMemory(out var memory));
                var data = memory.ToArray();
                Assert.Equal((12 * 64) + 1, data.Length);

                Assert.True(image.TryGetPng(out var bytes));
                var png = Png.Open(bytes);

                for (var y = 0; y < 64; y++)
                {
                    for (var x = 0; x < 96; x++)
                    {
                        var gray = ((data[(y * 12) + (x / 8)] >> (7 - (x % 8))) & 1) == 1 ? byte.MaxValue : byte.MinValue;
                        Assert.Equal(new Pixel(gray, gray, gray, byte.MaxValue, false), png.GetPixel(x, y));
                    }
                }
            }
        }

        [Theory]
        [InlineData("MOZILLA-3136-0.pdf", 1)] // Indexed on a DeviceN with one colorant
        [InlineData("MOZILLA-3136-0.pdf", 3)] // 16 bits a component, and Indexed on DeviceGray
        [InlineData("TIKA-1552-0.pdf", 241)] // DeviceGray with /Decode [1 0]
        [InlineData("PDFBOX-492-4.jar-8.pdf", 2)] // Data that ends early
        public void TryGetPngLeavesTheImageBytesAsTheyAre(string document, int pageNumber)
        {
            AssertTryGetPngLeavesTheImageBytes(IntegrationHelpers.GetDocumentPath(document), pageNumber);
        }

        [Fact]
        public void TryGetPngLeavesTheImageBytesAsTheyAreWithTrailingData()
        {
            AssertTryGetPngLeavesTheImageBytes(IntegrationHelpers.GetSpecificTestDocumentPath("FailedToParseContentForPage32.pdf"), 17);
        }

        [Fact]
        public void TrailingDataInADocumentIsLeftOut()
        {
            // The image's data runs on for more than two rows after its last row.
            var path = IntegrationHelpers.GetSpecificTestDocumentPath("FailedToParseContentForPage32.pdf");
            using var document = PdfDocument.Open(path, new ParsingOptions { UseLenientParsing = true, SkipMissingFonts = true });
            var image = Assert.Single(document.GetPage(17).GetImages());
            Assert.True(image.TryGetBytesAsMemory(out var memory));
            var size = image.WidthInSamples * image.HeightInSamples;
            Assert.True(memory.Length > size + (2 * image.WidthInSamples));

            var expected = ColorSpaceDetailsByteConverter.Convert(image.ColorSpaceDetails!, memory.Span.Slice(0, size), image.BitsPerComponent,
                image.WidthInSamples, image.HeightInSamples).ToArray();
            var actual = ColorSpaceDetailsByteConverter.Convert(image.ColorSpaceDetails!, memory.Span, image.BitsPerComponent,
                image.WidthInSamples, image.HeightInSamples).ToArray();

            Assert.Equal(expected, actual);
        }

        [Fact]
        public void ShortDataInADocumentReadsAsIfTheMissingSamplesWereZero()
        {
            // The image's Flate stream breaks off before its last rows.
            var path = IntegrationHelpers.GetDocumentPath("PDFBOX-492-4.jar-8.pdf");
            using var document = PdfDocument.Open(path, new ParsingOptions { UseLenientParsing = true, SkipMissingFonts = true });
            var image = Assert.Single(document.GetPage(2).GetImages());
            Assert.True(image.TryGetBytesAsMemory(out var memory));
            Assert.True(memory.Length < image.WidthInSamples * image.HeightInSamples);

            var padded = new byte[image.WidthInSamples * image.HeightInSamples];
            memory.Span.CopyTo(padded);

            var expected = ColorSpaceDetailsByteConverter.Convert(image.ColorSpaceDetails!, padded, image.BitsPerComponent,
                image.WidthInSamples, image.HeightInSamples).ToArray();
            var actual = ColorSpaceDetailsByteConverter.Convert(image.ColorSpaceDetails!, memory.Span, image.BitsPerComponent,
                image.WidthInSamples, image.HeightInSamples).ToArray();

            Assert.Equal(expected, actual);
        }

        private static ColorSpaceDetails DeviceColorSpace(int components) => components switch
        {
            1 => DeviceGrayColorSpaceDetails.Instance,
            3 => DeviceRgbColorSpaceDetails.Instance,
            _ => DeviceCmykColorSpaceDetails.Instance
        };

        private static void AssertConverts(ColorSpaceDetails details, byte[] input, int bitsPerComponent, int width, int height,
            double[]? decode, byte[] expected)
        {
            var original = input.ToArray();

            var first = ColorSpaceDetailsByteConverter.Convert(details, input, bitsPerComponent, width, height, decode,
                RenderingIntent.RelativeColorimetric).ToArray();

            Assert.Equal(original, input);
            Assert.Equal(expected, first);

            var second = ColorSpaceDetailsByteConverter.Convert(details, input, bitsPerComponent, width, height, decode,
                RenderingIntent.RelativeColorimetric).ToArray();

            Assert.Equal(expected, second);
        }

        private static void AssertTryGetPngLeavesTheImageBytes(string path, int pageNumber)
        {
            using var document = PdfDocument.Open(path, new ParsingOptions { UseLenientParsing = true, SkipMissingFonts = true });

            var pngs = 0;
            foreach (var image in document.GetPage(pageNumber).GetImages())
            {
                if (!image.TryGetBytesAsMemory(out var memory))
                {
                    continue;
                }

                var bytes = memory.ToArray();

                var hasPng = image.TryGetPng(out var first);

                Assert.True(image.TryGetBytesAsMemory(out var after));
                Assert.Equal(bytes, after.ToArray());

                Assert.Equal(hasPng, image.TryGetPng(out var second));
                Assert.Equal(first, second);

                pngs += hasPng ? 1 : 0;
            }

            Assert.True(pngs > 0);
        }
    }
}
