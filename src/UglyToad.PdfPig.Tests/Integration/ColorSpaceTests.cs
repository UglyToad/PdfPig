namespace UglyToad.PdfPig.Tests.Integration
{
    using UglyToad.PdfPig.Content;
    using UglyToad.PdfPig.DocumentLayoutAnalysis.WordExtractor;
    using UglyToad.PdfPig.Graphics.Colors;
    using UglyToad.PdfPig.Images;
    using UglyToad.PdfPig.Images.Png;
    using UglyToad.PdfPig.Logging;

    public class ColorSpaceTests
    {
        private const string OutputFolder = "ColorSpaceTests";

        public ColorSpaceTests()
        {
            Directory.CreateDirectory(OutputFolder);
        }

        [Fact]
        public void IndexedDeviceNColorSpaceImages()
        {
            var path = IntegrationHelpers.GetDocumentPath("MOZILLA-3136-0.pdf");

            using (var document = PdfDocument.Open(path))
            {
                // page 1
                var page1 = document.GetPage(1);
                var images1 = page1.GetImages().ToArray();

                // image 12
                var image12 = images1[12];
                Assert.Equal(ColorSpace.Indexed, image12.ColorSpaceDetails.Type);
                Assert.Equal(ColorSpace.DeviceN, ((IndexedColorSpaceDetails)image12.ColorSpaceDetails).BaseColorSpace.Type);
                Assert.Equal(ColorSpace.DeviceCMYK, image12.ColorSpaceDetails.BaseType);
                Assert.True(image12.TryGetPng(out byte[] bytes1_12)); // Cyan square
                File.WriteAllBytes(Path.Combine(OutputFolder, "MOZILLA-3136-0_1_12.png"), bytes1_12);

                // image 13
                var image13 = images1[13];
                Assert.Equal(ColorSpace.Indexed, image13.ColorSpaceDetails.Type);
                Assert.Equal(ColorSpace.DeviceN, ((IndexedColorSpaceDetails)image13.ColorSpaceDetails).BaseColorSpace.Type);
                Assert.Equal(ColorSpace.DeviceCMYK, image13.ColorSpaceDetails.BaseType);
                Assert.True(image13.TryGetPng(out byte[] bytes1_13)); // Cyan square
                File.WriteAllBytes(Path.Combine(OutputFolder, "MOZILLA-3136-0_1_13.png"), bytes1_13);
            }
        }

        [Fact]
        public void BitsPerComponents16()
        {
            var path = IntegrationHelpers.GetDocumentPath("MOZILLA-3136-0.pdf");

            using (var document = PdfDocument.Open(path))
            {
                var page1 = document.GetPage(3);
                var images1 = page1.GetImages().ToArray();

                var image9 = images1[9];

                Assert.Equal(16 , image9.BitsPerComponent);

                Assert.True(image9.TryGetPng(out byte[] bytes_3_9));
                File.WriteAllBytes(Path.Combine(OutputFolder, "MOZILLA-3136-0_3_9_16bits.png"), bytes_3_9);
            }
        }

        [Fact]
        public void DeviceNColorSpaceImages()
        {
            var path = IntegrationHelpers.GetDocumentPath("DeviceN_CS_test.pdf");

            using (var document = PdfDocument.Open(path))
            {
                // page 3
                var page3 = document.GetPage(3);
                var images3 = page3.GetImages().ToArray();

                var image3_0 = images3[0];
                var deviceNCs = image3_0.ColorSpaceDetails as DeviceNColorSpaceDetails;
                Assert.NotNull(deviceNCs);
                Assert.True(deviceNCs.AlternateColorSpace is ICCBasedColorSpaceDetails);
                Assert.True(image3_0.TryGetPng(out byte[] bytes3_0));
                File.WriteAllBytes(Path.Combine(OutputFolder, "DeviceN_CS_test_3_0.png"), bytes3_0);

                var image3_2 = images3[2];
                deviceNCs = image3_2.ColorSpaceDetails as DeviceNColorSpaceDetails;
                Assert.NotNull(deviceNCs);
                Assert.True(deviceNCs.AlternateColorSpace is ICCBasedColorSpaceDetails);
                Assert.True(image3_2.TryGetPng(out byte[] bytes3_2));
                File.WriteAllBytes(Path.Combine(OutputFolder, "DeviceN_CS_test_3_2.png"), bytes3_2);

                // page 6
                var page6 = document.GetPage(6);
                var images6 = page6.GetImages().ToArray();

                var image6_0 = images6[0];
                deviceNCs = image6_0.ColorSpaceDetails as DeviceNColorSpaceDetails;
                Assert.NotNull(deviceNCs);
                Assert.True(deviceNCs.AlternateColorSpace is ICCBasedColorSpaceDetails);
                Assert.True(image6_0.TryGetPng(out byte[] bytes6_0));
                File.WriteAllBytes(Path.Combine(OutputFolder, "DeviceN_CS_test_6_0.png"), bytes6_0);

                var image6_1 = images6[1];
                deviceNCs = image6_0.ColorSpaceDetails as DeviceNColorSpaceDetails;
                Assert.NotNull(deviceNCs);
                Assert.True(deviceNCs.AlternateColorSpace is ICCBasedColorSpaceDetails);
                Assert.True(image6_1.TryGetPng(out byte[] bytes6_1));
                File.WriteAllBytes(Path.Combine(OutputFolder, "DeviceN_CS_test_6_1.png"), bytes6_1);

                var image6_2 = images6[2];
                deviceNCs = image6_2.ColorSpaceDetails as DeviceNColorSpaceDetails;
                Assert.NotNull(deviceNCs);
                Assert.True(deviceNCs.AlternateColorSpace is ICCBasedColorSpaceDetails);
                Assert.True(image6_2.TryGetPng(out byte[] bytes6_2));
                File.WriteAllBytes(Path.Combine(OutputFolder, "DeviceN_CS_test_6_2.png"), bytes6_2);
            }
        }

        [Fact]
        public void SeparationColorSpaceImages()
        {
            var path = IntegrationHelpers.GetDocumentPath("MOZILLA-7375-0.pdf");

            using (var document = PdfDocument.Open(path))
            {
                var page1 = document.GetPage(1);
                var images = page1.GetImages().ToArray();
                var image1page1 = images[0];
                var separationCs = image1page1.ColorSpaceDetails as SeparationColorSpaceDetails;
                Assert.NotNull(separationCs);
                Assert.True(separationCs.AlternateColorSpace is DeviceCmykColorSpaceDetails);

                for (int i = 0; i < images.Length; i++)
                {
                    if (images[i].TryGetPng(out var png))
                    {
                        File.WriteAllBytes(Path.Combine(OutputFolder, $"MOZILLA-7375-0_1_{i}.png"), png);
                    }
                }
            }
        }

        [Fact]
        public void SeparationColorSpace()
        {
            var path = IntegrationHelpers.GetDocumentPath("MOZILLA-3136-0.pdf");

            using (var document = PdfDocument.Open(path))
            {
                var page = document.GetPage(4);
                var images = page.GetImages().ToArray();

                var image4 = images[4];

                var separation = image4.ColorSpaceDetails as SeparationColorSpaceDetails;
                Assert.NotNull(separation);

                Assert.True(image4.TryGetPng(out var png4));

                File.WriteAllBytes(Path.Combine(OutputFolder, "MOZILLA-3136-0_4_separation.png"), png4);

                // Green dolphin image 
                // "Colorized TIFF (should appear only in GWG Green separation)"
                var image9 = images[9];

                var indexedCs = image9.ColorSpaceDetails as IndexedColorSpaceDetails;
                Assert.NotNull(indexedCs);
                Assert.Equal(ColorSpace.Separation, indexedCs.BaseColorSpace.Type);

                Assert.True(image9.TryGetPng(out var png9));

                File.WriteAllBytes(Path.Combine(OutputFolder, "MOZILLA-3136-0_9_separation.png"), png9);
            }
        }

        [Fact]
        public void SeparationImageCacheIsNotSizedByPixelCount()
        {
            const int width = 1000;
            const int height = 100;
            const string content = "q 1000 0 0 100 0 0 cm /Im Do Q";

            // Every tint once, then tint 0. Hex because BuildPdf writes ASCII.
            var samples = new byte[width * height];
            for (var i = 0; i < 256; i++)
            {
                samples[i] = (byte)i;
            }

            var hex = BitConverter.ToString(samples).Replace("-", string.Empty);

            var pdf = IntegrationHelpers.BuildPdf(
                "<< /Type /Catalog /Pages 2 0 R >>",
                "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
                $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {width} {height}] /Resources << /XObject << /Im 5 0 R >> >> /Contents 4 0 R >>",
                $"<< /Length {content.Length} >>\nstream\n{content}\nendstream",
                $"<< /Type /XObject /Subtype /Image /Width {width} /Height {height} /BitsPerComponent 8 /ColorSpace [/Separation /Spot /DeviceGray << /FunctionType 2 /Domain [0 1] /C0 [1] /C1 [0] /N 1 >>] /Filter /ASCIIHexDecode /Length {hex.Length} >>\nstream\n{hex}\nendstream");

            using var document = PdfDocument.Open(pdf);
            var image = Assert.Single(document.GetPage(1).GetImages());
            Assert.True(image.TryGetBytesAsMemory(out var memory));

#if NET
            var allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
#endif
            var converted = ColorSpaceDetailsByteConverter.Convert(image.ColorSpaceDetails!, memory.Span, 8, width, height);
#if NET
            // 100 kB for the converted bytes
            Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - allocatedBefore, 0L, 2L * width * height);
#endif
            Assert.Equal(samples.Select(s => (byte)(255 - s)), converted.ToArray());
        }

        [Fact]
        public void IndexedCalRgbColorSpaceImages()
        {
            var path = IntegrationHelpers.GetDocumentPath("MOZILLA-10084-0.pdf");

            using (var document = PdfDocument.Open(path))
            {
                var page1 = document.GetPage(1);
                var images1 = page1.GetImages().ToArray();

                var image0 = images1[0];
                Assert.Equal(ColorSpace.Indexed, image0.ColorSpaceDetails.Type);

                var indexedCs = image0.ColorSpaceDetails as IndexedColorSpaceDetails;
                Assert.NotNull(indexedCs);
                Assert.Equal(ColorSpace.CalRGB, indexedCs.BaseColorSpace.Type);
                Assert.True(image0.TryGetPng(out byte[] bytes0));
                File.WriteAllBytes(Path.Combine(OutputFolder, "MOZILLA-10084-0_1_0.png"), bytes0);

                var image1 = images1[1];
                Assert.Equal(ColorSpace.Indexed, image1.ColorSpaceDetails.Type);
                indexedCs = image1.ColorSpaceDetails as IndexedColorSpaceDetails;
                Assert.NotNull(indexedCs);
                Assert.Equal(ColorSpace.CalRGB, indexedCs.BaseColorSpace.Type);
                Assert.True(image1.TryGetPng(out byte[] bytes1));
                File.WriteAllBytes(Path.Combine(OutputFolder, "MOZILLA-10084-0_1_1.png"), bytes1);
            }
        }

        [Fact]
        public void StencilIndexedIccColorSpaceImages()
        {
            var path = IntegrationHelpers.GetDocumentPath("MOZILLA-10225-0.pdf");

            using (var document = PdfDocument.Open(path))
            {
                // page 1
                var page1 = document.GetPage(2);
                var images1 = page1.GetImages().ToArray();

                var image0 = images1[0];
                Assert.Equal(ColorSpace.Indexed, image0.ColorSpaceDetails.Type); // Icc
                Assert.True(image0.TryGetPng(out byte[] bytes0));
                File.WriteAllBytes(Path.Combine(OutputFolder, "MOZILLA-10225-0_1_0.png"), bytes0);

                var image1 = images1[1];
                Assert.Equal(ColorSpace.Indexed, image1.ColorSpaceDetails.Type); // stencil
                Assert.True(image1.TryGetPng(out byte[] bytes1));
                File.WriteAllBytes(Path.Combine(OutputFolder, "MOZILLA-10225-0_1_1.png"), bytes1);

                // page 23
                var page23 = document.GetPage(23);
                var images23 = page23.GetImages().ToArray();

                var image23_0 = images23[0];
                Assert.Equal(ColorSpace.Indexed, image23_0.ColorSpaceDetails.Type);
                Assert.True(image23_0.TryGetPng(out byte[] bytes23_0));
                File.WriteAllBytes(Path.Combine(OutputFolder, "MOZILLA-10225-0_23_0.png"), bytes23_0);

                // page 332
                var page332 = document.GetPage(332);
                var images332 = page332.GetImages().ToArray();

                var image332_0 = images332[0];
                Assert.Equal(ColorSpace.ICCBased, image332_0.ColorSpaceDetails.Type);
                Assert.True(image332_0.TryGetPng(out byte[] bytes332_0));
                File.WriteAllBytes(Path.Combine(OutputFolder, "MOZILLA-10225-0_332_0.png"), bytes332_0);

                // page 338
                var page338 = document.GetPage(338);
                var images338 = page338.GetImages().ToArray();

                var image338_1 = images338[1];
                Assert.Equal(ColorSpace.Indexed, image338_1.ColorSpaceDetails.Type);
                Assert.True(image338_1.TryGetPng(out byte[] bytes338_1));
                File.WriteAllBytes(Path.Combine(OutputFolder, "MOZILLA-10225-0_338_1.png"), bytes338_1);

                // page 339
                var page339 = document.GetPage(339);
                var images339 = page339.GetImages().ToArray();

                var image339_0 = images339[0];
                Assert.Equal(ColorSpace.Indexed, image339_0.ColorSpaceDetails.Type);
                Assert.True(image339_0.TryGetPng(out byte[] bytes339_0));
                File.WriteAllBytes(Path.Combine(OutputFolder, "MOZILLA-10225-0_339_0.png"), bytes339_0);

                var image339_1 = images339[1];
                Assert.Equal(ColorSpace.Indexed, image339_1.ColorSpaceDetails.Type);
                Assert.True(image339_1.TryGetPng(out byte[] bytes339_1));
                File.WriteAllBytes(Path.Combine(OutputFolder, "MOZILLA-10225-0_339_1.png"), bytes339_1);

                // page 341
                var page341 = document.GetPage(341);
                var images341 = page341.GetImages().ToArray();

                var image341_0 = images341[0];
                Assert.Equal(ColorSpace.Indexed, image341_0.ColorSpaceDetails.Type);
                Assert.True(image341_0.TryGetPng(out byte[] bytes341_0));
                File.WriteAllBytes(Path.Combine(OutputFolder, "MOZILLA-10225-0_341_0.png"), bytes341_0);
            }
        }
        
        [Fact]
        public void CanGetAllPagesImages()
        {
            var path = IntegrationHelpers.GetDocumentPath("Pig Production Handbook.pdf");

            using (var document = PdfDocument.Open(path))
            {
                for (int p = 0; p < document.NumberOfPages; p++)
                {
                    var page = document.GetPage(p + 1);
                    var images = page.GetImages().ToArray();
                    for (int i = 0; i < images.Length; i++)
                    {
                        if (images[i].TryGetPng(out var png))
                        {
                            File.WriteAllBytes(Path.Combine(OutputFolder, $"Pig Production Handbook_{p + 1}_{i}.png"), png);
                        }
                    }
                }
            }
        }

        [Fact]
        public void SeparationIccColorSpacesWithForm()
        {
            var path = IntegrationHelpers.GetDocumentPath("68-1990-01_A.pdf");

            using (var document = PdfDocument.Open(path))
            {
                Page page1 = document.GetPage(1);
                var paths1 = page1.Paths.Where(p => p.IsFilled).ToArray();
                var reflexRed = paths1[0].FillColor.ToRGBValues(); // 'Reflex Red' Separation color space
                Assert.Equal(0.930496, reflexRed.r, 6);
                Assert.Equal(0.111542, reflexRed.g, 6);
                Assert.Equal(0.142197, reflexRed.b, 6);

                Page page2 = document.GetPage(2);
                var words = page2.GetWords(NearestNeighbourWordExtractor.Instance).ToArray();

                var urlWord = words.First(w => w.ToString().Contains("www.extron.com"));
                var firstLetter = urlWord.Letters[0];
                Assert.Equal("w", firstLetter.Value);
                Assert.Equal((0, 0, 1), firstLetter.Color.ToRGBValues()); // Blue

                var paths2 = page2.Paths;
                var filledPath = paths2.Where(p => p.IsFilled).ToArray();
                var filledRects = filledPath.Where(p => p.Count == 1 && p[0].IsDrawnAsRectangle).ToArray();

                // Colors picked from Acrobat reader
                (double r, double g, double b) lightRed = (0.985, 0.942, 0.921);
                (double r, double g, double b) lightRed2 = (1, 0.95, 0.95);
                (double r, double g, double b) lightOrange = (0.993, 0.964, 0.929);

                var filledColors = filledRects
                    .OrderBy(x => x.GetBoundingRectangle().Value.Left)
                    .ThenByDescending(x => x.GetBoundingRectangle().Value.Top)
                    .Select(x => x.FillColor).ToArray();

                for (int r = 0; r < filledColors.Length; r++)
                {
                    var color = filledColors[r];
                    Assert.Equal(ColorSpace.DeviceRGB, color.ColorSpace);

                    if (r % 2 == 0)
                    {
                        if (r == 2)
                        {
                            Assert.Equal(lightRed2, color.ToRGBValues());
                        }
                        else
                        {
                            Assert.Equal(lightRed, color.ToRGBValues());
                        }
                    }
                    else
                    {
                        Assert.Equal(lightOrange, color.ToRGBValues());
                    }
                }
            }
        }

        [Fact]
        public void Issue724()
        {
            // 11194059_2017-11_de_s
            var path = IntegrationHelpers.GetDocumentPath("11194059_2017-11_de_s.pdf");
            using (var document = PdfDocument.Open(path))
            {
                // Should not throw an exception.
                // Fixed an issue in the Type 4 function Copy() StackOperators
                Page page1 = document.GetPage(1);
                Assert.NotNull(page1);

                Page page2 = document.GetPage(2);
                Assert.NotNull(page2);
            }
        }

        [Theory]
        [InlineData("/DeviceRGB 3 <FF000000FF000000FF>", "FF0000 00FF00 0000FF 000000")]
        [InlineData("/DeviceGray 3 <FF8040>", "FFFFFF 808080 404040 000000")]
        [InlineData("/DeviceRGB 3 (\\377\\000\\000\\000\\377\\000\\000\\000\\377)", "FF0000 00FF00 0000FF 000000")]
        [InlineData("/DeviceRGB 3 <FF000000FF000000FF80>", "FF0000 00FF00 0000FF 800000")]
        public void IndexedImageWithShortColorTable(string baseHivalLookup, string expected)
        {
            // The table is short and the last sample selects an entry it has none or only one byte of.
            var pdf = IndexedImagePdf($"[/Indexed {baseHivalLookup}]", 0, 1, 2, 3);

            using var document = PdfDocument.Open(pdf);
            var image = Assert.Single(document.GetPage(1).GetImages());

            Assert.True(image.TryGetPng(out var bytes));
            Assert.Equal(expected, FirstRow(bytes));
        }

        [Theory]
        [InlineData("256", 255)]
        [InlineData("300", 255)]
        [InlineData("-1", 0)]
        [InlineData("2.9", 2)]
        public void IndexedHivalIsReadAsAWholeNumberFrom0To255(string hival, byte expected)
        {
            // Entry i of the table is (i, 255 - i, 0x80).
            var table = string.Concat(Enumerable.Range(0, 256).Select(i => $"{i:X2}{255 - i:X2}80"));
            var pdf = IndexedImagePdf($"[/Indexed /DeviceRGB {hival} <{table}>]", 0, 1, 2, 3);

            using var document = PdfDocument.Open(pdf);
            var image = Assert.Single(document.GetPage(1).GetImages());

            Assert.Equal(expected, Assert.IsType<IndexedColorSpaceDetails>(image.ColorSpaceDetails).HiVal);
            Assert.True(image.TryGetPng(out var bytes));
            var entries = Enumerable.Range(0, 4).Select(i => Math.Min(i, (int)expected));
            Assert.Equal(string.Join(" ", entries.Select(e => $"{e:X2}{255 - e:X2}80")), FirstRow(bytes));
        }

        [Fact]
        public void IndexedHivalNaNIsReadAs0()
        {
            // 0e999 is read as NaN.
            var pdf = IndexedImagePdf("[/Indexed /DeviceRGB 0e999 <>]", 0, 1);

            using var document = PdfDocument.Open(pdf);
            var image = Assert.Single(document.GetPage(1).GetImages());

            Assert.Equal(0, Assert.IsType<IndexedColorSpaceDetails>(image.ColorSpaceDetails).HiVal);
            Assert.True(image.TryGetPng(out var bytes));
            Assert.Equal("000000 000000", FirstRow(bytes));
        }

        [Fact]
        public void IndexedFillColorWithShortColorTable()
        {
            // The table has entry 0, one byte of entry 1 and nothing of entry 2.
            const string content = "/CS0 cs 0 sc 0 0 10 10 re f /CS0 cs 1 sc 10 0 10 10 re f /CS0 cs 2 sc 20 0 10 10 re f";
            var pdf = IntegrationHelpers.BuildPdf(
                "<< /Type /Catalog /Pages 2 0 R >>",
                "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
                "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 30 10] /Resources << /ColorSpace << /CS0 [/Indexed /DeviceRGB 2 <00FF0080>] >> >> /Contents 4 0 R >>",
                $"<< /Length {content.Length} >>\nstream\n{content}\nendstream");

            using var document = PdfDocument.Open(pdf);
            var paths = document.GetPage(1).Paths;

            Assert.Equal((0d, 1d, 0d), paths[0].FillColor?.ToRGBValues());
            Assert.Equal((128 / 255d, 0d, 0d), paths[1].FillColor?.ToRGBValues());
            Assert.Equal((0d, 0d, 0d), paths[2].FillColor?.ToRGBValues());
        }

        [Fact]
        public void IndexedColorSpaceWithShortColorTable()
        {
            // Entry 1 has one of its three bytes and entry 2 none.
            var rgb = new IndexedColorSpaceDetails(DeviceRgbColorSpaceDetails.Instance, 2, [0xFF, 0x00, 0x00, 0x80]);

            Assert.Equal(
                new byte[] { 0xFF, 0x00, 0x00, 0x80, 0x00, 0x00, 0x00, 0x00, 0x00 },
                ColorSpaceDetailsByteConverter.Convert(rgb, new byte[] { 0, 1, 2 }, 8, 3, 1).ToArray());
            Assert.Equal((128 / 255d, 0d, 0d), rgb.GetColor([1]).ToRGBValues());
            rgb.GetRgb([2], out var r, out var g, out var b);
            Assert.Equal((0d, 0d, 0d), (r, g, b));

            // Four bits per sample, so the grey levels are written over the indices.
            var gray = new IndexedColorSpaceDetails(DeviceGrayColorSpaceDetails.Instance, 3, [0xFF, 0x80]);

            Assert.Equal(
                new byte[] { 0xFF, 0x80, 0x00, 0x00 },
                ColorSpaceDetailsByteConverter.Convert(gray, new byte[] { 0x01, 0x23 }, 4, 4, 1).ToArray());
        }

        [Theory]
        [InlineData("/DeviceGray", "FFFFFF 000000")]
        [InlineData("/DeviceRGB", "FFFFFF 000000")]
        [InlineData("/DeviceCMYK", "FFFFFF 000000")]
        [InlineData("[/Lab << /WhitePoint [0.9505 1 1.089] >>]", "FFFFFF 000000")]
        [InlineData("[/Separation /Spot /DeviceCMYK << /FunctionType 2 /Domain [0 1] /C0 [0 0 0 0] /C1 [0 0 0 1] /N 1 >>]", "000000 FFFFFF")]
        public void CcittImageColors(string colorSpace, string expected)
        {
            // Group 4 data for a white and a black pixel. A CCITT image has one component per pixel: over a
            // colour space with more it comes out as over DeviceGray, a Separation reads the samples as tints.
            var pdf = ImagePdf(
                $"/Width 2 /Height 1 /BitsPerComponent 1 /ColorSpace {colorSpace} /Filter [/ASCIIHexDecode /CCITTFaxDecode] /DecodeParms [null << /K -1 /Columns 2 >>]",
                0x23, 0xA0, 0x01, 0x00, 0x10);

            using var document = PdfDocument.Open(pdf);
            var image = Assert.Single(document.GetPage(1).GetImages());

            Assert.True(image.TryGetPng(out var bytes));
            Assert.Equal(expected, FirstRow(bytes));
        }

        [Fact]
        public void CcittImageOverIndexedIsListed()
        {
            // A CCITT image is read through a table whose base cannot be Indexed, so here the base is unsupported.
            var pdf = ImagePdf(
                "/Width 2 /Height 1 /BitsPerComponent 1 /ColorSpace [/Indexed /DeviceRGB 1 <000000FFFFFF>] /Filter [/ASCIIHexDecode /CCITTFaxDecode] /DecodeParms [null << /K -1 /Columns 2 >>]",
                0x23, 0xA0, 0x01, 0x00, 0x10);

            using var document = PdfDocument.Open(pdf);

            Assert.Single(document.GetPage(1).GetImages());
        }

        [Fact]
        public void IndexedColorSpaceRepairsAreLogged()
        {
            Assert.Empty(IndexedImageWarnings("[/Indexed /DeviceRGB 0 <FF0000>]"));

            // One byte more than one entry.
            Assert.Empty(IndexedImageWarnings("[/Indexed /DeviceRGB 0 <FF000000>]"));

            // 256 entries of 3 bytes.
            Assert.Empty(IndexedImageWarnings($"[/Indexed /DeviceRGB 255 <{new string('0', 1536)}>]"));

            var warnings = IndexedImageWarnings("[/Indexed /DeviceRGB 300 <FF0000>]");
            Assert.Contains("The hival of an Indexed colour space is 300 where 0 to 255 is valid; using 255.", warnings);
            Assert.Contains("The colour table of an Indexed colour space has 3 bytes where 768 are required; the missing bytes are read as 0.", warnings);

            // 0e999 is read as NaN.
            warnings = IndexedImageWarnings("[/Indexed /DeviceRGB 0e999 <>]");
            Assert.Contains("The hival of an Indexed colour space is NaN where 0 to 255 is valid; using 0.", warnings);
            Assert.Contains("The colour table of an Indexed colour space has 0 bytes where 3 are required; the missing bytes are read as 0.", warnings);
        }

        private static byte[] IndexedImagePdf(string colorSpace, params byte[] samples)
        {
            return ImagePdf($"/Width {samples.Length} /Height 1 /BitsPerComponent 8 /ColorSpace {colorSpace} /Filter /ASCIIHexDecode", samples);
        }

        // The data is written in hex, so the first filter in imageEntries is /ASCIIHexDecode.
        private static byte[] ImagePdf(string imageEntries, params byte[] data)
        {
            const string content = "q 40 0 0 10 0 0 cm /Im1 Do Q";
            var hex = string.Concat(data.Select(b => $"{b:X2}")) + ">";

            return IntegrationHelpers.BuildPdf(
                "<< /Type /Catalog /Pages 2 0 R >>",
                "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
                "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 40 10] /Resources << /XObject << /Im1 5 0 R >> >> /Contents 4 0 R >>",
                $"<< /Length {content.Length} >>\nstream\n{content}\nendstream",
                $"<< /Type /XObject /Subtype /Image {imageEntries} /Length {hex.Length} >>\nstream\n{hex}\nendstream");
        }

        private static string FirstRow(byte[] pngBytes)
        {
            var png = Png.Open(pngBytes);
            return string.Join(" ", Enumerable.Range(0, png.Width).Select(x => png.GetPixel(x, 0)).Select(p => $"{p.R:X2}{p.G:X2}{p.B:X2}"));
        }

        private static List<string> IndexedImageWarnings(string colorSpace)
        {
            var log = new RecordingLog();
            using (var document = PdfDocument.Open(IndexedImagePdf(colorSpace, 0, 1), new ParsingOptions { Logger = log }))
            {
                Assert.Single(document.GetPage(1).GetImages());
            }

            return log.Warnings;
        }

        private sealed class RecordingLog : ILog
        {
            public List<string> Warnings { get; } = new List<string>();

            public void Debug(string message) { }

            public void Debug(string message, Exception ex) { }

            public void Warn(string message) => Warnings.Add(message);

            public void Error(string message) { }

            public void Error(string message, Exception ex) { }
        }
    }
}
