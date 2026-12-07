namespace UglyToad.PdfPig.Tests.Integration
{
    using Content;
    using DocumentLayoutAnalysis.PageSegmenter;
    using DocumentLayoutAnalysis.WordExtractor;
    using PdfPig.Core;
    using PdfPig.Tokens;
    using SkiaSharp;
    using UglyToad.PdfPig.AcroForms;
    using UglyToad.PdfPig.AcroForms.Fields;
    using UglyToad.PdfPig.Fonts;
    using UglyToad.PdfPig.Fonts.Standard14Fonts;
    using UglyToad.PdfPig.Graphics.Colors;
    using UglyToad.PdfPig.Graphics.Operations.SpecialGraphicsState;
    using UglyToad.PdfPig.Tests.Dla;
    using UglyToad.PdfPig.Writer;

    public class GithubIssuesTests
    {
        [Theory]
        [InlineData("issues-1219", "Fouilles de Conimbriga I, L’architecture .Paris.")]
        [InlineData("issues-1219-2", "chap. 6 of L’Ambiguïté du Livre:")]
        public void Issues1219(string document, string expected)
        {
            // Options from https://github.com/UglyToad/PdfPig/issues/1219
            var extractor = new NearestNeighbourWordExtractor(new NearestNeighbourWordExtractor.NearestNeighbourWordExtractorOptions()
            {
                Filter = (pivot, candidate) =>
                {
                    if (string.IsNullOrWhiteSpace(candidate.Value))
                    {
                        return false;
                    }

                    double maxHeight = Math.Max(pivot.PointSize, candidate.PointSize);
                    double minHeight = Math.Min(pivot.PointSize, candidate.PointSize);
                    if (minHeight != 0 && maxHeight / minHeight > 2.0)
                    {
                        return false;
                    }

                    return pivot.Color.Equals(candidate.Color);
                },
                MaximumDistance = (l1, l2) =>
                {
                    var exceptions = new List<string> { "V", "T", "/", "'" };
                    double maxDist = Math.Max(Math.Max(Math.Max(Math.Max(Math.Max(
                        Math.Abs(l1.BoundingBox.Width),
                        Math.Abs(l2.BoundingBox.Width)),
                        Math.Abs(l1.Width)),
                        Math.Abs(l2.Width)),
                        l1.PointSize), l2.PointSize) * 0.16;

                    if (exceptions.Contains(l1.Value))
                    {
                        maxDist *= 1.2;
                    }

                    if (l1.TextOrientation == TextOrientation.Other || l2.TextOrientation == TextOrientation.Other)
                    {
                        return 2.0 * maxDist;
                    }

                    return maxDist;
                }
            });

            using (var pdf = PdfDocument.Open(DlaHelper.GetDocumentPath(document)))
            {
                var words = extractor.GetWords(pdf.GetPage(1).Letters)
                    .Where(w => !string.IsNullOrWhiteSpace(w.Text))
                    .ToArray();

                NearestNeighbourWordExtractorQualitativeTests.AssertContainsWords(words, expected);
            }
        }

        [Fact]
        public void Issues1445()
        {
            var path = IntegrationHelpers.GetSpecificTestDocumentPath("EE24LC01_EE24LC02#MIC.pdf");
            using (var document = PdfDocument.Open(path, new ParsingOptions() { UseLenientParsing = true }))
            {
                var page = document.GetPage(5);
                Assert.NotNull(page);
                Assert.NotEmpty(page.Letters);
            }
        }

        [Fact]
        public void Issues1436()
        {
            // An outline item whose /First entry references itself.
            var path = IntegrationHelpers.GetSpecificTestDocumentPath("outline_self_first.pdf");
            using (var document = PdfDocument.Open(path))
            {
                Assert.True(document.TryGetBookmarks(out var bookmarks, true));

                var root = Assert.Single(bookmarks.Roots);
                Assert.Equal("Loop", root.Title);
                Assert.Empty(root.Children);
            }

            // Two outline items whose /First entries form an A -> B -> A cycle.
            path = IntegrationHelpers.GetSpecificTestDocumentPath("outline_2cycle_first.pdf");
            using (var document = PdfDocument.Open(path))
            {
                Assert.True(document.TryGetBookmarks(out var bookmarks, true));

                var root = Assert.Single(bookmarks.Roots);
                Assert.Equal("A", root.Title);

                var child = Assert.Single(root.Children);
                Assert.Equal("B", child.Title);
                Assert.Empty(child.Children);
            }
        }

        [Fact]
        public void Issues1436_Deep()
        {
            const int depth = 20_000;

            string path = IntegrationHelpers.GetSpecificTestDocumentPath("outline_20000cycle_first.pdf");
            using (var document = PdfDocument.Open(path))
            {
                Assert.True(document.TryGetBookmarks(out var bookmarks, true));

                var node = Assert.Single(bookmarks.Roots);

                // Walk the tree iteratively, Bookmarks.GetNodes() is itself recursive.
                var actual = 1;
                while (node.Children.Count > 0)
                {
                    node = node.Children[0];
                    actual++;
                }

                Assert.Equal(depth, actual);
            }
        }

        [Fact]
        public void Issues1436_FirstNoDest()
        {
            // The first child of 'Root' has neither a /Dest(ination) nor an /A(ction) entry, its siblings should
            // still be read.
            var path = IntegrationHelpers.GetSpecificTestDocumentPath("outline_first_child_no_dest.pdf");

            using (var document = PdfDocument.Open(path))
            {
                Assert.True(document.TryGetBookmarks(out var bookmarks));

                var root = Assert.Single(bookmarks.Roots);
                Assert.Equal("Root", root.Title);
                Assert.Equal(new[] { "Second", "Third" }, root.Children.Select(c => c.Title));
            }

            // With container nodes allowed the child without a destination is kept as well.
            using (var document = PdfDocument.Open(path))
            {
                Assert.True(document.TryGetBookmarks(out var bookmarks, true));

                var root = Assert.Single(bookmarks.Roots);
                Assert.Equal(new[] { "No destination", "Second", "Third" }, root.Children.Select(c => c.Title));
            }
        }

        [Fact]
        public void Issues1421()
        {
            var path = IntegrationHelpers.GetSpecificTestDocumentPath("t3000.pdf");

            using (var document = PdfDocument.Open(path, new ParsingOptions() { UseLenientParsing = true }))
            {
                var page = document.GetPage(1);
                Assert.NotNull(page);
            }
        }

        [Fact]
        public void Issues1426()
        {
            var path = IntegrationHelpers.GetSpecificTestDocumentPath("minimal_iccbased_scn.pdf");

            using (var document = PdfDocument.Open(path, new ParsingOptions() { UseLenientParsing = true }))
            {
                var page = document.GetPage(1);
                Assert.NotNull(page);
                Assert.Equal("hello world", page.Text);
                Assert.Equal(11, page.Letters.Count);
                Assert.All(page.Letters, l => Assert.Same(GrayColor.Black, l.Color)); // Fall back to black
            }
        }

        [Fact]
        public void Issues1394()
        {
            var path = IntegrationHelpers.GetSpecificTestDocumentPath("repro_cmap_deep_array_so.pdf");

            using (var document = PdfDocument.Open(path, new ParsingOptions() { UseLenientParsing = true }))
            {
                var ex = Assert.Throws<PdfDocumentStackDepthException>(() => document.GetPage(1));
                Assert.Equal("Exceeded maximum nesting depth of 256.", ex.Message);
            }
        }

        [Fact]
        public void Issues1393()
        {
            var path = IntegrationHelpers.GetSpecificTestDocumentPath("BVCM050486_provided.pdf");

            // The document is encrypted with AESV2 but stores its metadata streams as plain text
            using (var document = PdfDocument.Open(path, new ParsingOptions() { UseLenientParsing = true }))
            {
                var imageCount = 0;

                foreach (var page in document.GetPages())
                {
                    Assert.NotNull(page);

                    foreach (var image in page.GetImages())
                    {
                        Assert.NotNull(image);
                        Assert.False(image.RawBytes.IsEmpty);
                        imageCount++;
                    }
                }

                Assert.Equal(99, imageCount);
            }
        }

        [Fact]
        public void Issues1284()
        {
            var path = IntegrationHelpers.GetSpecificTestDocumentPath("50058.pdf");

            // UseLenientParsing = true
            using (var document = PdfDocument.Open(path, new ParsingOptions() { UseLenientParsing = true }))
            {
                Assert.NotNull(document.GetPage(1));
            }

            // UseLenientParsing = false
            using (var document = PdfDocument.Open(path, new ParsingOptions() { UseLenientParsing = false }))
            {
                var ex = Assert.Throws<InvalidFontFormatException>(() => document.GetPage(1));
                Assert.Equal("No encoding found with name '/PDFDocEncoding' to use as base encoding.", ex.Message);
            }
        }

        [Fact]
        public void Issues1286()
        {
            var path = IntegrationHelpers.GetSpecificTestDocumentPath("issue_1286.pdf");

            // Lenient parsing On
            using (var document = PdfDocument.Open(path))
            {
                Assert.Equal(1, document.NumberOfPages);
                Assert.NotNull(document.GetPage(1));
            }

            // Lenient parsing Off
            using (var document = PdfDocument.Open(path, ParsingOptions.LenientParsingOff))
            {
                Assert.Equal(1, document.NumberOfPages);
                var ex = Assert.Throws<PdfDocumentFormatException>(() => document.GetPage(1));
                Assert.Equal("The contents contained something which was not an indirect reference: null.", ex.Message);
            }
        }
        
        [Fact]
        public void Issues1371()
        {
            var path = IntegrationHelpers.GetSpecificTestDocumentPath("094.-.Fiat.CR.32.Aces.of.the.Spanish.Civil.War.pdf");

            // UseLenientParsing = true
            using (var document = PdfDocument.Open(path, new ParsingOptions() { UseLenientParsing = true }))
            {
                foreach (var page in document.GetPages())
                {
                    Assert.NotNull(page);
                }
            }

            // UseLenientParsing = false
            using (var document = PdfDocument.Open(path, new ParsingOptions() { UseLenientParsing = false }))
            {
                var ex = Assert.Throws<PdfDocumentFormatException>(() => document.GetPage(2));
                Assert.Equal("Cannot convert FormXObject bbox array to rectangle.", ex.Message);
            }
        }

        [Fact]
        public void Issues1356()
        {
            var path = IntegrationHelpers.GetSpecificTestDocumentPath("539_2671-3.pdf");
            using (var document = PdfDocument.Open(path, new ParsingOptions() { UseLenientParsing = true }))
            {
                var page = document.GetPage(1);
                var images = page.GetImages().ToArray();
                foreach (var image in images)
                {
                    Assert.Same(DeviceRgbColorSpaceDetails.Instance, image.ColorSpaceDetails);
                    Assert.Empty(image.Decode);
                }
            }
        }

        [Fact]
        public void Issues1354()
        {
            var path = IntegrationHelpers.GetSpecificTestDocumentPath("DefaultColourSpaces.230802.pdf");
            using (var document = PdfDocument.Open(path, new ParsingOptions() { UseLenientParsing = true }))
            {
                foreach (var page in document.GetPages())
                {
                    Assert.NotNull(page);
                    Assert.NotEmpty(page.Text);
                }
            }
        }

        [Fact]
        public void Issues1347()
        {
            var path = IntegrationHelpers.GetSpecificTestDocumentPath("issue_1347.pdf");
            using (var document = PdfDocument.Open(path, new ParsingOptions() { UseLenientParsing = true }))
            {
                foreach (var page in document.GetPages())
                {
                    Assert.NotNull(page);
                    Assert.NotEmpty(page.Text);
                }
            }
        }

        [Fact]
        public void Issues1349()
        {
            var path = IntegrationHelpers.GetDocumentPath("Type3Test.pdf");
            using (var document = PdfDocument.Open(path, new ParsingOptions() { UseLenientParsing = true }))
            {
                var page = document.GetPage(1);
                Assert.NotNull(page);
                Assert.NotNull(page.Text);
            }
        }

        [Fact]
        public void Issues1351()
        {
            var path = IntegrationHelpers.GetDocumentPath("IndexedCS_negative_and_high.pdf");
            using (var document = PdfDocument.Open(path, new ParsingOptions() { UseLenientParsing = true }))
            {
                var page = document.GetPage(1);
                Assert.NotNull(page);
                Assert.NotNull(page.Text);
            }
        }

        [Fact]
        public void Issues1330()
        {
            var path = IntegrationHelpers.GetDocumentPath("issue_1330.pdf");
            using (var document = PdfDocument.Open(path, new ParsingOptions() { UseLenientParsing = true }))
            {
                var page = document.GetPage(1);
                var cropBox = page.CropBox.Bounds;
                Assert.Equal(new PdfPoint(10, 10), cropBox.BottomLeft);
                Assert.Equal(new PdfPoint(90, 90), cropBox.TopRight);
                Assert.Equal(0, cropBox.Rotation);

                var mediaBox = page.MediaBox.Bounds;
                Assert.Equal(new PdfPoint(0, 0), mediaBox.BottomLeft);
                Assert.Equal(new PdfPoint(100, 100), mediaBox.TopRight);
                Assert.Equal(0, mediaBox.Rotation);

                Assert.Equal(80, page.Width);
                Assert.Equal(80, page.Height);
            }
        }

        [Fact]
        public void Issues1331()
        {
            var path = IntegrationHelpers.GetDocumentPath("issue_1331.pdf");
            using (var document = PdfDocument.Open(path, new ParsingOptions() { UseLenientParsing = true }))
            {
                var page = document.GetPage(1);
                Assert.NotNull(page);
                Assert.Contains("Müügihind", page.Text);
            }
        }

        [Fact]
        public void Issues1332_1()
        {
            var path = IntegrationHelpers.GetSpecificTestDocumentPath("0012156.pdf");
            using (var document = PdfDocument.Open(path, new ParsingOptions() { UseLenientParsing = true }))
            {
                foreach (var page in document.GetPages())
                {
                    Assert.NotNull(page);
                    Assert.NotEmpty(page.Paths);
                }
            }
        }

        [Fact]
        public void Issues1332()
        {
            var path = IntegrationHelpers.GetSpecificTestDocumentPath("color_icc_based.pdf");
            using (var document = PdfDocument.Open(path, new ParsingOptions() { UseLenientParsing = true }))
            {
                var page = document.GetPage(1);
                Assert.NotNull(page);
                Assert.NotEmpty(page.Paths);
            }
        }

        [Fact]
        public void Issues1328()
        {
            var path = IntegrationHelpers.GetDocumentPath("testPdf-1.pdf");

            using (var document = PdfDocument.Open(path, new ParsingOptions() { UseLenientParsing = true }))
            {
                var page1 = document.GetPage(1);
                var images1 = page1.GetImages().ToArray();
                Assert.Single(images1);
                Assert.Equal(293179, images1[0].RawBytes.Length);

                var page2 = document.GetPage(2);
                var images2 = page2.GetImages().ToArray();
                Assert.Single(images2);
                Assert.Equal(187334, images2[0].RawBytes.Length);
            }
        }
        
        [Fact]
        public void Issues1237()
        {
            var path = IntegrationHelpers.GetSpecificTestDocumentPath("issues-1237.pdf");

            using (var document = PdfDocument.Open(path, new ParsingOptions() { UseLenientParsing = true }))
            {
                var page = document.GetPage(1);
                Assert.NotNull(page);
                Assert.NotEmpty(page.Text);
            }
        }

        [Fact]
        public void Issues1309()
        {
            var path = IntegrationHelpers.GetDocumentPath("LKR824191.pdf");

            using (var document = PdfDocument.Open(path, new ParsingOptions() { UseLenientParsing = true, UseActualText = true }))
            {
                var page = document.GetPage(1);
                var words = NearestNeighbourWordExtractor.Instance.GetWords(page.Letters);
                var blocks = DocstrumBoundingBoxes.Instance.GetBlocks(words);
                Assert.Equal(23, blocks.Count);

                var text = blocks[13].Text;
                Assert.Equal("-5,15 -5,15 -1,24 -6,39", text);
            }
        }

        [Fact]
        public void Issues1297_1()
        {
            var path = IntegrationHelpers.GetDocumentPath("soundandvision.pdf");

            // UseActualText = true
            using (var document = PdfDocument.Open(path, new ParsingOptions() { UseLenientParsing = true, UseActualText = true }))
            {
                var page = document.GetPage(1);
                var words = NearestNeighbourWordExtractor.Instance.GetWords(page.Letters);
                var blocks = DocstrumBoundingBoxes.Instance.GetBlocks(words);
                Assert.Equal(24, blocks.Count);

                var text = blocks[18].Text;
                Assert.Equal("Subtotal:\nTax:\nTotal (EUR):\nReceived:\nTo be paid (EUR):", text);
            }

            // UseActualText = false
            using (var document = PdfDocument.Open(path, new ParsingOptions() { UseLenientParsing = true, UseActualText = false }))
            {
                var page = document.GetPage(1);
                var words = NearestNeighbourWordExtractor.Instance.GetWords(page.Letters);
                var blocks = DocstrumBoundingBoxes.Instance.GetBlocks(words);
                Assert.Equal(24, blocks.Count);

                var text = blocks[18].Text;
                Assert.Equal("Subtotal:\nTax:\nTotal EUR\nReceived:\nTo be paid EUR", text);
            }
        }

        [Fact]
        public void Issues1297_2()
        {
            var path = IntegrationHelpers.GetDocumentPath("Arve.nr.1615.17.04.2026.pdf");

            // UseActualText = true
            using (var document = PdfDocument.Open(path, new ParsingOptions() { UseLenientParsing = true, UseActualText = true }))
            {
                var page = document.GetPage(1);
                var words = NearestNeighbourWordExtractor.Instance.GetWords(page.Letters);
                var blocks = DocstrumBoundingBoxes.Instance.GetBlocks(words);
                Assert.Equal(11, blocks.Count);

                var text = blocks[6].Text;
                Assert.Equal("Kogus\nÜhik\n1\nkmpl\nVahesumma:\nSoodustus (10%):\nSumma käibemaksuta:\nKäibemaks (24%):\nKokku (EUR):", text);
            }

            // UseActualText = false
            using (var document = PdfDocument.Open(path, new ParsingOptions() { UseLenientParsing = true, UseActualText = false }))
            {
                var page = document.GetPage(1);
                var words = NearestNeighbourWordExtractor.Instance.GetWords(page.Letters);
                var blocks = DocstrumBoundingBoxes.Instance.GetBlocks(words);
                Assert.Equal(11, blocks.Count);

                var text = blocks[6].Text;
                Assert.Equal("Kogus\nÜhik\n1\nkmpl\nVahesumma:\nSoodustus 10%\nSumma käibemaksuta:\nKäibemaks 24%\nKokku EUR", text);
            }
        }

        [Fact]
        public void Issues1274()
        {
            // Minimal PDF with self-referencing object: "1 0 obj 1 0 R"
            const string pdf = "255044462d312e300a312030206f626a3c3c2f547970652f4361742e300a312030" +
                               "206f626a2031203020523e22656e646f626a0a322030206f626a3c33203020525d" +
                               "2f436f756e7420313e3e656e646f626a0a332030206f626a3c3c2f547970652f50" +
                               "6167652f4d65646961426f785b30143020363132203739325d2f50617265603020" +
                               "522f5265736f75726365733c3c2f466f6e743cc2c2c2c23030303030206e200a30" +
                               "302030206e200a36362030c2c2c2c2c2c2c2c2c2c2c2c2c2c2c2c2c2c2c2c2c2" +
                               "c23c2f46312034203020523e3e3e3e2f436f6e74656e74732035203020523e3e65" +
                               "6e646f626a0a352030206f626a3c3c2f547970652f466f6e742f53756274797065" +
                               "2f54797065312f42617365466f6e742f48656c7665746963613e3e656e536f626a" +
                               "0a352030206f626a3c3c2f4c656e6774682034343e3e73747265616d0a425b5b5b" +
                               "5b5b5b5b735b5b5b5b7fff30203730302054642028486500006f2920546a204554" +
                               "0a656e6473747265616d20656e646f626a0a787265660a3020360a303020363535" +
                               "33352066200a3030203030303030206e200a35382030306e200a30302030206e20" +
                               "0a36362030206e200a33332030206e200a747261696c65723c3c2f53697a652036" +
                               "2f526f6f742031203020523e3e0a7374617274787265660a3432370a2525454f46";

            var payload = FromHexString(pdf);

            var options = new ParsingOptions { MaxStackDepth = 256 };
            using var ms = new MemoryStream(payload);
            var ex = Assert.Throws<PdfDocumentStackDepthException>(() => PdfDocument.Open(ms, options));
            Assert.Equal($"Exceeded maximum nesting depth of {options.MaxStackDepth}.", ex.Message);
            return;

            static byte[] FromHexString(string hexString)
            {
                if (hexString.Length % 2 != 0)
                {
                    throw new ArgumentException("Hex string must have an even number of characters.", nameof(hexString));
                }

                byte[] result = new byte[hexString.Length / 2];
                for (int i = 0; i < result.Length; i++)
                {
                    result[i] = Convert.ToByte(hexString.Substring(i * 2, 2), 16);
                }
                return result;
            }
        }

        [Fact]
        public void Issues1250()
        {
            // Issue comes from HasFormXObjectCircularReference
            var path = IntegrationHelpers.GetDocumentPath("SPE8EF26T0545.pdf");
            using (var document = PdfDocument.Open(path, new ParsingOptions() { UseLenientParsing = true }))
            {
                var page = document.GetPage(1);
                Assert.NotNull(page);
                Assert.NotEmpty(page.Letters);

                page = document.GetPage(7);
                Assert.NotNull(page);
                Assert.NotEmpty(page.Letters);
            }

            // Ensure still no StackOverflowException
            using (var document = PdfDocument.Open(IntegrationHelpers.GetDocumentPath("issue_671")))
            {
                var page = document.GetPage(1);
                Assert.NotNull(page);
                Assert.NotEmpty(page.Letters);
            }
        }

        [Fact]
        public void Issues1245()
        {
            var path = IntegrationHelpers.GetSpecificTestDocumentPath("16457_03-20-529-004-A.pdf");

            // Translate by (150, 100) then write text at the origin. The text should end up in the
            // same place whether ResetColor() is called before or after the 'cm' operation.
            double[] translation = [1, 0, 0, 1, 150, 100];

            byte[] Build(bool applyTransform, bool resetColorAfterTransform)
            {
                using (var document = PdfDocument.Open(path))
                {
                    var builder = new PdfDocumentBuilder();
                    var page = builder.AddPage(document, 1);
                    var font = builder.AddStandard14Font(Standard14Font.Helvetica);

                    page.SetTextAndFillColor(255, 0, 0);
                    page.AddText("R", 12, new PdfPoint(10, 10), font);

                    if (!resetColorAfterTransform)
                    {
                        page.ResetColor();
                    }

                    if (applyTransform)
                    {
                        page.CurrentStream.Operations.Add(new ModifyCurrentTransformationMatrix(translation));
                    }

                    if (resetColorAfterTransform)
                    {
                        page.ResetColor();
                    }

                    page.AddText("B", 12, new PdfPoint(0, 0), font);

                    return builder.Build();
                }
            }

            static (Letter red, Letter black) GetAddedLetters(byte[] bytes)
            {
                using (var document = PdfDocument.Open(bytes))
                {
                    // The letters added by the builder are the last drawn on the page.
                    var letters = document.GetPage(1).Letters;
                    var red = letters[letters.Count - 2];
                    var black = letters[letters.Count - 1];
                    Assert.Equal("R", red.Value);
                    Assert.Equal("B", black.Value);
                    return (red, black);
                }
            }

            var (_, blackNoTransform) = GetAddedLetters(Build(false, false));
            var (redBefore, blackBefore) = GetAddedLetters(Build(true, false));
            var (redAfter, blackAfter) = GetAddedLetters(Build(true, true));

            // The 'cm' must be honoured: 'B' moves by the length of the translation vector.
            // (The page is rotated, so the translation is not axis aligned on the rendered page.)
            var dx = blackBefore.Location.X - blackNoTransform.Location.X;
            var dy = blackBefore.Location.Y - blackNoTransform.Location.Y;
            Assert.Equal(Math.Sqrt(150.0 * 150.0 + 100.0 * 100.0), Math.Sqrt(dx * dx + dy * dy), 5);

            // ResetColor() must only reset the colour, so the ordering makes no difference.
            Assert.Equal(redBefore.Location.X, redAfter.Location.X, 5);
            Assert.Equal(redBefore.Location.Y, redAfter.Location.Y, 5);
            Assert.Equal(blackBefore.Location.X, blackAfter.Location.X, 5);
            Assert.Equal(blackBefore.Location.Y, blackAfter.Location.Y, 5);

            // ...and the colours are still correct.
            Assert.Equal((1.0, 0.0, 0.0), redAfter.Color.ToRGBValues());
            Assert.Equal(GrayColor.Black, blackAfter.Color);
        }

        [Fact]
        public void Issues1248()
        {
            var path = IntegrationHelpers.GetDocumentPath("jtehm-melillo-2679746.pdf");
            using (var document = PdfDocument.Open(path, new ParsingOptions() { UseLenientParsing = true }))
            {
                var page = document.GetPage(1);
                foreach (var letter in page.Letters)
                {
                    var font = letter.GetFont();

                    if (font?.Name?.Data.Contains("TimesLT") == true)
                    {
                        Assert.True(font.TryGetPath(100, out _));
                    }
                }
            }
        }
        
        [Fact]
        public void Issues1238()
        {
            var path = IntegrationHelpers.GetDocumentPath("6.Secrets.to.Startup.Success.PDFDrive.pdf");

            using (var document = PdfDocument.Open(path, new ParsingOptions() { UseLenientParsing = true }))
            {
                var page = document.GetPage(159);
                Assert.NotNull(page);
                Assert.StartsWith("uct. At the longer-cycle, broader end of the spectrum are identity-level", page.Text);
                Assert.Equal(0, page.Rotation.Value);
            }
        }

        [Fact]
        public void Issue1217()
        {
            var path = IntegrationHelpers.GetSpecificTestDocumentPath("stackoverflow_error.pdf");

            var options = new ParsingOptions()
            {
                UseLenientParsing = true
            };
            var ex = Assert.Throws<PdfDocumentStackDepthException>(() => PdfDocument.Open(path, options));
            Assert.Equal($"Exceeded maximum nesting depth of {options.MaxStackDepth}.", ex.Message);
        }

        [Fact]
        public void Issue1223()
        {
            var path = IntegrationHelpers.GetSpecificTestDocumentPath("23056.PMC2132516.pdf");
            using (var document = PdfDocument.Open(path, new ParsingOptions() { UseLenientParsing = true }))
            {
                Assert.NotNull(document);
                var firstPage = document.GetPage(1);
                Assert.NotNull(firstPage);
                Assert.Contains("The Rockefeller University Press", firstPage.Text);
            }
        }

        [Fact]
        public void Issue1213()
        {
            var path = IntegrationHelpers.GetDocumentPath("GlyphDataTableReadCompositeGlyphError.pdf");

            using (var document = PdfDocument.Open(path, new ParsingOptions() { UseLenientParsing = true }))
            {
                for (int p = 1; p <= document.NumberOfPages; p++)
                {
                    var page = document.GetPage(p);
                    Assert.NotNull(page);
                }
            }
        }

        [Fact]
        public void Issue1208()
        {
            string[] files = ["Input.visible.pdf", "Input.invisible.pdf"];

            foreach (var file in files)
            {
                var path = IntegrationHelpers.GetSpecificTestDocumentPath(file);

                using (var document = PdfDocument.Open(path, new ParsingOptions() { UseLenientParsing = true }))
                {
                    Assert.True(document.TryGetForm(out AcroForm form));
                    Assert.Single(form.Fields);
                    Assert.Equal(AcroFieldType.Signature, form.Fields[0].FieldType);
                }
            }
        }

        [Fact]
        public void Issue1209()
        {
            var path = IntegrationHelpers.GetDocumentPath("MOZILLA-9176-2.pdf");

            using (var document = PdfDocument.Open(path, new ParsingOptions() { UseLenientParsing = true }))
            {
                for (int p = 1; p <= document.NumberOfPages; p++)
                {
                    var page = document.GetPage(p);
                    Assert.NotNull(page);

                    foreach (var image in page.GetImages())
                    {
                        Assert.True(image.ImageDictionary.ContainsKey(NameToken.Height)); // Was missing
                        Assert.True(image.ImageDictionary.ContainsKey(NameToken.Width));

                        if (image.ImageDictionary.TryGet<DictionaryToken>(NameToken.DecodeParms, out var decodeParms))
                        {
                            Assert.True(decodeParms.ContainsKey(NameToken.Columns)); // Was missing
                            Assert.True(decodeParms.ContainsKey(NameToken.Rows));
                        }
                    }
                }
            }
        }

        [Fact]
        public void Revert_e11dc6b()
        {
            var path = IntegrationHelpers.GetDocumentPath("GHOSTSCRIPT-699488-0.pdf");

            using (var document = PdfDocument.Open(path, new ParsingOptions() { UseLenientParsing = true }))
            {
                var page = document.GetPage(1);
                var images = page.GetImages().ToArray();

                Assert.Equal(9, images.Length);

                foreach (var image in images)
                {
                    if (image.ImageDictionary.TryGet(NameToken.Filter, out var token) && token is NameToken nt)
                    {
                        if (nt.Data.Contains("DCT"))
                        {
                            continue;
                        }
                    }

                    Assert.True(image.TryGetPng(out _));
                }

                var paths = page.Paths;
                Assert.Equal(66, paths.Count);
                var letters = page.Letters;
                Assert.Equal(2685, letters.Count);
            }
        }

        [Fact]
        public void Issue1199()
        {
            var path = IntegrationHelpers.GetDocumentPath("TrueTypeTablesGlyphDataTableReadGlyphsError.pdf");

            using (var document = PdfDocument.Open(path, new ParsingOptions() { UseLenientParsing = true }))
            {
                for (int p = 1; p <= document.NumberOfPages; p++)
                {
                    var page = document.GetPage(p);
                    Assert.NotNull(page);
                }
            }
        }

        [Fact]
        public void Issue1183()
        {
            var path = IntegrationHelpers.GetDocumentPath("test_a.pdf");

            byte[] expected =
            [
                82, 85, 134, 255, 87, 90, 139, 255, 81, 84, 133, 255, 87, 89, 139, 255, 89, 91, 141, 255, 81, 83, 133,
                255, 84, 86, 136, 255, 84, 86, 136, 255, 70, 59, 113, 255, 69, 62, 116, 255, 75, 73, 126, 255, 45, 48,
                100, 255, 42, 48, 99, 255, 50, 55, 107, 255, 56, 59, 111, 255, 64, 66, 118, 255, 68, 63, 118, 255, 61,
                56, 111, 255, 70, 64, 120, 255, 67, 62, 117, 255, 61, 56, 111, 255, 68, 63, 118, 255, 68, 62, 118, 255,
                59, 54, 109, 255, 61, 60, 117, 255, 69, 65, 122, 255, 67, 59, 116, 255, 71, 62, 118, 255, 66, 60, 115,
                255, 47, 49, 102, 255, 40, 51, 102, 255, 35, 51, 100, 255, 70, 58, 114, 255, 68, 56, 112, 255, 76, 65,
                121, 255, 68, 58, 114, 255, 66, 58, 114, 255, 71, 64, 119, 255, 62, 56, 111, 255, 67, 62, 117, 255, 77,
                61, 118, 255, 71, 56, 113, 255, 76, 63, 119, 255, 74, 63, 118, 255, 63, 55, 108, 255, 71, 64, 116, 255,
                73, 68, 119, 255, 52, 49, 99, 255, 38, 51, 99, 255, 49, 62, 110, 255, 39, 51, 100, 255, 46, 55, 106,
                255, 50, 55, 107, 255, 63, 62, 116, 255, 67, 60, 116, 255, 71, 60, 116, 255, 67, 58, 112, 255, 68, 61,
                114, 255, 70, 67, 119, 255, 50, 50, 101, 255, 42, 47, 96, 255, 49, 59, 106, 255, 40, 54, 100, 255, 42,
                57, 103, 255, 51, 51, 102, 255, 67, 60, 112, 255, 73, 62, 114, 255, 71, 65, 117, 255, 48, 53, 103, 255,
                45, 55, 104, 255, 49, 55, 105, 255, 63, 63, 114, 255, 68, 59, 115, 255, 71, 59, 115, 255, 73, 59, 115,
                255, 74, 61, 118, 255, 66, 58, 114, 255, 50, 51, 105, 255, 39, 51, 104, 255, 34, 52, 103, 255, 64, 60,
                116, 255, 67, 64, 119, 255, 66, 66, 120, 255, 46, 49, 102, 255, 45, 51, 102, 255, 52, 61, 111, 255, 39,
                51, 99, 255, 41, 54, 102, 255, 42, 54, 100, 255, 43, 53, 99, 255, 47, 55, 103, 255, 51, 56, 104, 255,
                56, 57, 108, 255, 67, 65, 117, 255, 67, 63, 116, 255, 52, 47, 100, 255, 44, 55, 106, 255, 44, 56, 106,
                255, 42, 54, 103, 255, 42, 54, 102, 255, 40, 52, 100, 255, 41, 52, 99, 255, 45, 57, 103, 255, 42, 53,
                99, 255, 38, 54, 95, 255, 39, 55, 97, 255, 47, 64, 105, 255, 37, 53, 95, 255, 37, 53, 95, 255, 46, 63,
                104, 255, 39, 55, 96, 255, 42, 58, 99, 255, 41, 55, 105, 255, 45, 55, 106, 255, 46, 51, 103, 255, 51,
                51, 103, 255, 63, 61, 114, 255, 70, 68, 121, 255, 60, 60, 113, 255, 46, 48, 100, 255, 49, 51, 101, 255,
                51, 52, 103, 255, 58, 58, 109, 255, 69, 66, 119, 255, 64, 60, 113, 255, 61, 55, 109, 255, 70, 62, 118,
                255, 67, 58, 114, 255, 72, 59, 115, 255, 70, 58, 115, 255, 72, 62, 118, 255, 61, 55, 110, 255, 64, 62,
                116, 255, 65, 65, 119, 255, 47, 50, 104, 255, 52, 56, 109, 255, 39, 53, 106, 255, 41, 54, 107, 255, 40,
                50, 102, 255, 45, 51, 103, 255, 64, 66, 117, 255, 62, 61, 112, 255, 67, 63, 114, 255, 53, 47, 98, 255,
                49, 54, 101, 255, 51, 56, 104, 255, 43, 48, 95, 255, 50, 55, 102, 255, 49, 54, 102, 255, 42, 47, 94,
                255, 51, 56, 103, 255, 47, 52, 100, 255, 72, 62, 114, 255, 71, 62, 114, 255, 72, 67, 119, 255, 52, 52,
                103, 255, 44, 48, 99, 255, 48, 57, 106, 255, 39, 52, 100, 255, 43, 58, 106, 255, 43, 51, 98, 255, 44,
                52, 99, 255, 48, 57, 104, 255, 46, 55, 102, 255, 41, 50, 97, 255, 45, 55, 101, 255, 49, 59, 105, 255,
                43, 53, 100, 255, 51, 57, 106, 255, 41, 49, 98, 255, 40, 52, 100, 255, 45, 60, 107, 255, 38, 53, 101,
                255, 36, 48, 96, 255, 46, 54, 102, 255, 49, 55, 104, 255, 44, 55, 104, 255, 46, 56, 105, 255, 48, 58,
                107, 255, 41, 49, 99, 255, 43, 50, 100, 255, 52, 59, 108, 255, 50, 55, 105, 255, 50, 55, 105, 255, 43,
                54, 105, 255, 42, 51, 102, 255, 45, 53, 104, 255, 45, 49, 101, 255, 63, 63, 116, 255, 66, 63, 116, 255,
                68, 63, 117, 255, 62, 55, 109, 255, 74, 60, 120, 255, 73, 59, 119, 255, 72, 58, 119, 255, 76, 62, 122,
                255, 74, 60, 120, 255, 71, 57, 118, 255, 75, 61, 121, 255, 76, 62, 123, 255
            ];

            using (var document = PdfDocument.Open(path, new ParsingOptions() { UseLenientParsing = true }))
            {
                var page = document.GetPage(16);
                var images = page.GetImages().ToArray();
                
                Assert.Single(images);

                var image = images[0];
                
                Assert.True(image.TryGetPng(out var bytes));

                File.WriteAllBytes("test_a_16.png", bytes);

                using (SKBitmap actual = SKBitmap.Decode(bytes, new SKImageInfo(431, 690, SKColorType.Bgra8888)))
                {
                    var pixels = actual.GetPixelSpan();
                    Assert.Equal(1189560, pixels.Length);
                    Assert.Equal(expected, pixels.Slice(0, 4 * 200).ToArray());

                    // The extra data follows the last row, so the last row starts as poppler reads it.
                    byte[] lastRow = [109, 117, 181, 255, 152, 158, 219, 255, 91, 94, 150, 255, 103, 103, 156, 255];
                    Assert.Equal(lastRow, pixels.Slice(4 * 431 * 689, 4 * 4).ToArray());
                }
            }
        }

        [Fact]
        public void Issue1156()
        {
            var path = IntegrationHelpers.GetDocumentPath("felltypes-test.pdf");

            using (var document = PdfDocument.Open(path, new ParsingOptions() { UseLenientParsing = true }))
            {
                var page = document.GetPage(1);

                var letters = page.Letters;

                var words = NearestNeighbourWordExtractor.Instance.GetWords(letters).ToArray();

                var wordThe = words[0];
                Assert.Equal("THE", wordThe.Text);
                Assert.Equal(wordThe.BoundingBox.BottomLeft, new PdfPoint(x: 242.9877, y: 684.7435));
                Assert.Equal(wordThe.BoundingBox.BottomRight, new PdfPoint(x: 323.93999999999994, y: 684.7435));

                var wordBook = words[2];
                Assert.Equal("BOOK:", wordBook.Text);
                Assert.Equal(wordBook.BoundingBox.BottomLeft, new PdfPoint(x: 280.4371, y: 652.0399));
                Assert.Equal(wordBook.BoundingBox.BottomRight, new PdfPoint(x: 405.65439999999995, y: 652.0399));

                var wordPremeffa = words[35];
                Assert.Equal("preme\ue009a.", wordPremeffa.Text); // The 'ff' glyph is not properly parsed
                Assert.Equal(wordPremeffa.BoundingBox.BottomLeft, new PdfPoint(x: 331.16020000000003, y: 515.2256999999998));
                Assert.Equal(wordPremeffa.BoundingBox.BottomRight, new PdfPoint(x: 374.2954000000001, y: 515.2256999999998));
            }
        }

        [Fact]
        public void Issue1148()
        {
            var path = IntegrationHelpers.GetSpecificTestDocumentPath("P2P-33713919.pdf");

            using (var document = PdfDocument.Open(path, new ParsingOptions() { UseLenientParsing = true }))
            {
                var page = document.GetPage(2);

                var letters = page.Letters;

                var words = NearestNeighbourWordExtractor.Instance.GetWords(letters).ToArray();

                var firstTableLine = words[42];

                Assert.EndsWith("C<--,:", firstTableLine.Text); // Just to make sure we are looking at the correct line. Text might change as this is not actually correct

                Assert.Equal(firstTableLine.BoundingBox.BottomLeft, new PdfPoint(x: 31.890118, y: 693.035685));
                Assert.Equal(firstTableLine.BoundingBox.BottomRight, new PdfPoint(x: 563.3851179999991, y: 693.035685));
            }
        }

        [Fact]
        public void Issue1122()
        {
            var path = IntegrationHelpers.GetSpecificTestDocumentPath("StackOverflow_Issue_1122.pdf");
            
            var ex = Assert.Throws<PdfDocumentFormatException>(() => PdfDocument.Open(path, new ParsingOptions() { UseLenientParsing = true }));
            Assert.StartsWith("Circular reference encountered when looking", ex.Message);
        }

        [Fact]
        public void Issue1096()
        {
            // Ensure no StackOverflowException
            // (already fixed by https://github.com/UglyToad/PdfPig/pull/1097)
            
            var path = IntegrationHelpers.GetSpecificTestDocumentPath("issue_1096.pdf");

            using (var document = PdfDocument.Open(path, new ParsingOptions() { UseLenientParsing = true }))
            {
                for (int p = 1; p <= document.NumberOfPages; p++)
                {
                    var page = document.GetPage(p);
                    foreach (var image in page.GetImages())
                    {
                        Assert.NotNull(image);
                    }
                }
            }
        }

        [Fact]
        public void Issue1067()
        {
            var path = IntegrationHelpers.GetSpecificTestDocumentPath("GHOSTSCRIPT-691770-0.pdf");

            using (var document = PdfDocument.Open(path, new ParsingOptions() { UseLenientParsing = true }))
            {
                var ex = Assert.Throws<PdfDocumentFormatException>(() => document.GetPage(1));
                Assert.StartsWith("Decoded stream size exceeds the estimated maximum size.", ex.Message);
            }
        }

        [Fact]
        public void Issue1054()
        {
            var path = IntegrationHelpers.GetSpecificTestDocumentPath("MOZILLA-11518-0.pdf");

            using (var document = PdfDocument.Open(path, new ParsingOptions() { UseLenientParsing = true }))
            {
                for (int p = 1; p <= document.NumberOfPages; p++)
                {
                    var page = document.GetPage(p);
                    foreach (var image in page.GetImages())
                    {
                        Assert.NotNull(image);
                    }
                }
            }
        }

        [Fact]
        public void Issue1050()
        {
            var path = IntegrationHelpers.GetSpecificTestDocumentPath("SpookyPass.pdf");
            var ex = Assert.Throws<PdfDocumentFormatException>(() => PdfDocument.Open(path, new ParsingOptions() { UseLenientParsing = true }));
            Assert.StartsWith("Object stream cannot contain itself", ex.Message);
        }

        [Fact]
        public void Issue1047()
        {
            var path = IntegrationHelpers.GetSpecificTestDocumentPath("Hang.pdf");

            using var doc = PdfDocument.Open(path, new ParsingOptions { UseLenientParsing = true });

            var ex = Assert.Throws<PdfDocumentFormatException>(() => doc.GetPage(1));
            Assert.StartsWith("Could not find", ex.Message);
        }

        [Fact]
        public void Issue1048()
        {
            var path = IntegrationHelpers.GetSpecificTestDocumentPath("InvalidCast.pdf");

            using (var document = PdfDocument.Open(path, new ParsingOptions() { UseLenientParsing = true }))
            {
                var page = document.GetPage(1);
                Assert.NotNull(page.Letters);

                var words = NearestNeighbourWordExtractor.Instance.GetWords(page.Letters);
                var blocks = DocstrumBoundingBoxes.Instance.GetBlocks(words);

                Assert.Single(blocks);
                Assert.Equal("hey, i'm a bug.", blocks[0].Text);
            }
        }

        [Fact]
        public void Issue554()
        {
            var path = IntegrationHelpers.GetSpecificTestDocumentPath("2022.pdf");

            using (var document = PdfDocument.Open(path, new ParsingOptions() { UseLenientParsing = true }))
            {
                for (int p = 1; p <= document.NumberOfPages; p++)
                {
                    var page = document.GetPage(p);
                    Assert.NotNull(page.Letters);

                    if (p < document.NumberOfPages)
                    {
                        Assert.NotEmpty(page.Letters);
                    }
                }
            }
        }

        [Fact]
        public void Issue822()
        {
            var path = IntegrationHelpers.GetSpecificTestDocumentPath("FileData_7.pdf");

            using (var document = PdfDocument.Open(path, new ParsingOptions() { UseLenientParsing = true }))
            {
                for (int p = 1; p <= document.NumberOfPages; p++)
                {
                    var page = document.GetPage(p);
                    Assert.NotNull(page.Letters);
                }
            }
        }
        
        [Fact]
        public void Issue1040()
        {
            var path = IntegrationHelpers.GetSpecificTestDocumentPath("pdfpig-issue-1040.pdf");

            using (var document = PdfDocument.Open(path, new ParsingOptions() { UseLenientParsing = true}))
            {
                var page1 = document.GetPage(1);
                Assert.NotEmpty(page1.Letters);

                var page2 = document.GetPage(2);
                Assert.NotEmpty(page2.Letters);
            }
        }
        
        [Fact]
        public void Issue1013()
        {
            // NB: We actually do not fix issue 953 here, but another bug found with the same document.
            var path = IntegrationHelpers.GetSpecificTestDocumentPath("document_with_failed_fonts.pdf");

            // Lenient parsing ON + Skip missing fonts
            using (var document = PdfDocument.Open(path, new ParsingOptions() { UseLenientParsing = true, SkipMissingFonts = true }))
            {
                var page2 = document.GetPage(2);
                Assert.NotEmpty(page2.Letters);

                var words2 = NearestNeighbourWordExtractor.Instance.GetWords(page2.Letters).ToArray();
                Assert.Equal("Doplňující", words2[0].Text);

                var page3 = document.GetPage(3);
                Assert.NotEmpty(page3.Letters);

                var words3 = NearestNeighbourWordExtractor.Instance.GetWords(page3.Letters).ToArray();
                Assert.Equal("Vinohradská", words3[8].Text);
            }
        }

        [Fact]
        public void Issue1016()
        {
            // Doc has letters with Shading pattern color

            var path = IntegrationHelpers.GetSpecificTestDocumentPath("colorcomparecrash.pdf");

            using (var document = PdfDocument.Open(path, new ParsingOptions() { UseLenientParsing = true, SkipMissingFonts = true }))
            {
                var page = document.GetPage(1);

                var letters = page.Letters;

                var firstLetter = letters[0];
                Assert.NotNull(firstLetter.Color);

                var secondLetter = letters[1];
                Assert.NotNull(secondLetter.Color);

                Assert.True(firstLetter.Color.Equals(secondLetter.Color));
            }
        }

        [Fact]
        public void Issue953()
        {
            // NB: We actually do not fix issue 953 here, but another bug found with the same document.
            var path = IntegrationHelpers.GetSpecificTestDocumentPath("FailedToParseContentForPage32.pdf");

            // Lenient parsing ON + Skip missing fonts
            using (var document = PdfDocument.Open(path, new ParsingOptions() { UseLenientParsing = true, SkipMissingFonts = true}))
            {
                var page = document.GetPage(33);
                Assert.Equal(33, page.Number);
                Assert.Equal(792, page.Height);
                Assert.Equal(612, page.Width);
            }

            // Lenient parsing ON + Do not Skip missing fonts
            using (var document = PdfDocument.Open(path, new ParsingOptions() { UseLenientParsing = true, SkipMissingFonts = false }))
            {
                var pageException = Assert.Throws<InvalidOperationException>(() =>  document.GetPage(33));
                Assert.Equal("Could not find the font with name /TT4 in the resource store. It has not been loaded yet.", pageException.Message);
            }

            var docException = Assert.Throws<PdfDocumentFormatException>(() =>
                PdfDocument.Open(path, new ParsingOptions() { UseLenientParsing = false, SkipMissingFonts = false }));
            Assert.Equal("Could not find dictionary associated with reference in pages kids array: 102 0.", docException.Message);
        }

        [Fact]
        public void Issue953_IntOverflow()
        {
            // There is an integer overflow in Docstrum. We might want to fix that later on.
            var path = IntegrationHelpers.GetSpecificTestDocumentPath("FailedToParseContentForPage32.pdf");

            // Lenient parsing ON + Skip missing fonts
            using (var document = PdfDocument.Open(path, new ParsingOptions() { UseLenientParsing = true, SkipMissingFonts = true }))
            {
                var page = document.GetPage(13);
                // This used to fail with an overflow exception when we failed to validate the zlib encoded data
                Assert.Throws<OverflowException>(() => DocstrumBoundingBoxes.Instance.GetBlocks(page.GetWords()));
            }
        }

        [Fact]
        public void Issue987()
        {
            var path = IntegrationHelpers.GetSpecificTestDocumentPath("zeroheightdemo.pdf");

            using (var document = PdfDocument.Open(path))
            {
                var page = document.GetPage(1);
                var words = page.GetWords().ToArray();
                foreach (var word in words)
                {
                    Assert.True(word.BoundingBox.Width > 0);
                    Assert.True(word.BoundingBox.Height > 0);
                }
            }
        }
        
        [Fact]
        public void Issue982()
        {
            var path = IntegrationHelpers.GetSpecificTestDocumentPath("PDFBOX-659-0.pdf");

            using (var document = PdfDocument.Open(path))
            {
                for (int p = 1; p <= document.NumberOfPages; ++p)
                {
                    var page = document.GetPage(p);
                    foreach (var pdfImage in page.GetImages())
                    {
                        Assert.True(pdfImage.TryGetPng(out _));
                    }
                }
            }
        }

        [Fact]
        public void Issue973()
        {
            var path = IntegrationHelpers.GetSpecificTestDocumentPath("JD5008.pdf");

            // Lenient parsing ON
            using (var document = PdfDocument.Open(path, new ParsingOptions() { UseLenientParsing = true }))
            {
                var page = document.GetPage(2);
                Assert.NotNull(page);
                Assert.Equal(2, page.Number);
                Assert.NotEmpty(page.Letters);
            }

            // Lenient parsing OFF
            using (var document = PdfDocument.Open(path, new ParsingOptions() { UseLenientParsing = false }))
            {
                var exception = Assert.Throws<InvalidOperationException>(() => document.GetPage(2));
                Assert.Equal("Cannot execute a pop of the graphics state stack, it would leave the stack empty.",
                    exception.Message);
            }
        }

        [Fact]
        public void Issue959()
        {
            var path = IntegrationHelpers.GetSpecificTestDocumentPath("algo.pdf");

            // Lenient parsing ON
            using (var document = PdfDocument.Open(path, new ParsingOptions() { UseLenientParsing = true }))
            {
                for (int i = 1; i <= document.NumberOfPages; ++i)
                {
                    var page = document.GetPage(i);
                    Assert.NotNull(page);
                    Assert.Equal(i, page.Number);
                }
            }
        }

        [Fact]
        public void Issue945()
        {
            // Odd ligatures names
            var path = IntegrationHelpers.GetDocumentPath("MOZILLA-3136-0.pdf");
            using (var document = PdfDocument.Open(path))
            {
                var page = document.GetPage(2);
                Assert.Contains("ff", page.Letters.Select(l => l.Value));
            }

            path = IntegrationHelpers.GetDocumentPath("68-1990-01_A.pdf");
            using (var document = PdfDocument.Open(path))
            {
                var page = document.GetPage(7);
                Assert.Contains("fi", page.Letters.Select(l => l.Value));
            }

            path = IntegrationHelpers.GetDocumentPath("TIKA-2054-0.pdf");
            using (var document = PdfDocument.Open(path))
            {
                var page = document.GetPage(3);
                Assert.Contains("fi", page.Letters.Select(l => l.Value));

                page = document.GetPage(4);
                Assert.Contains("ff", page.Letters.Select(l => l.Value));

                page = document.GetPage(6);
                Assert.Contains("fl", page.Letters.Select(l => l.Value));

                page = document.GetPage(16);
                Assert.Contains("ffi", page.Letters.Select(l => l.Value));
            }
        }

        [Fact]
        public void Issue943()
        {
            var path = IntegrationHelpers.GetDocumentPath("MOZILLA-10225-0.pdf");

            using (var document = PdfDocument.Open(path))
            {
                var page = document.GetPage(1);
                Assert.NotNull(page);

                var letters = page.Letters;
                Assert.NotNull(letters);

                var words = NearestNeighbourWordExtractor.Instance.GetWords(page.Letters);
                var blocks = DocstrumBoundingBoxes.Instance.GetBlocks(words);

                Assert.Equal("Rocket and Spacecraft Propulsion", blocks[0].TextLines[0].Text);
                Assert.Equal("Principles, Practice and New Developments (Second Edition)", blocks[0].TextLines[1].Text);
            }
        }

        [Fact]
        public void Issue736()
        {
            var doc = IntegrationHelpers.GetDocumentPath("Approved_Document_B__fire_safety__volume_2_-_Buildings_other_than_dwellings__2019_edition_incorporating_2020_and_2022_amendments.pdf");

            using (var document = PdfDocument.Open(doc, new ParsingOptions() { UseLenientParsing = true, SkipMissingFonts = true }))
            {
                Assert.True(document.TryGetBookmarks(out var bookmarks));
                Assert.Single(bookmarks.Roots);
                Assert.Equal(36, bookmarks.Roots[0].Children.Count);
            }
        }

        [Fact]
        public void Issue693()
        {
            var doc = IntegrationHelpers.GetDocumentPath("reference-2-numeric-error.pdf");

            using (var document = PdfDocument.Open(doc, new ParsingOptions() { UseLenientParsing = true, SkipMissingFonts = true }))
            {
                var page1 = document.GetPage(1);
                Assert.Equal(1269, page1.Letters.Count);
            }
        }

        [Fact]
        public void Issue692()
        {
            var doc = IntegrationHelpers.GetDocumentPath("cmap-parsing-exception.pdf");

            using (var document = PdfDocument.Open(doc, new ParsingOptions() { UseLenientParsing = true, SkipMissingFonts = true }))
            {
                var page1 = document.GetPage(1);
                Assert.Equal(796, page1.Letters.Count);
            }

            using (var document = PdfDocument.Open(doc, new ParsingOptions() { UseLenientParsing = false, SkipMissingFonts = false }))
            {
                var ex = Assert.Throws<InvalidOperationException>(() => document.GetPage(1));
                Assert.StartsWith("Read byte called on input bytes which was at end of byte set.", ex.Message);
            }
        }

        [Fact]
        public void Issue874()
        {
            var doc = IntegrationHelpers.GetDocumentPath("ErcotFacts.pdf");

            using (var document = PdfDocument.Open(doc, new ParsingOptions() { UseLenientParsing = true, SkipMissingFonts = false }))
            {
                var page1 = document.GetPage(1);
                Assert.Equal(1939, page1.Letters.Count);

                var page2 = document.GetPage(2);
                Assert.Equal(2434, page2.Letters.Count);
            }
        }

        [Fact]
        public void Issue913()
        {
            var doc = IntegrationHelpers.GetSpecificTestDocumentPath("Rotation 45.pdf");

            using (var document = PdfDocument.Open(doc))
            {
                var page1 = document.GetPage(1);

                for (int l = 131; l <= 137; ++l)
                {
                    var letter = page1.Letters[l];
                    Assert.Equal(TextOrientation.Other, letter.TextOrientation);
                    Assert.Equal(45.0, letter.BoundingBox.Rotation, 5);
                }

                var page2 = document.GetPage(2);
                Assert.Equal(157, page2.Letters.Count);

                var page3 = document.GetPage(3);
                Assert.Equal(283, page3.Letters.Count);

                var page4 = document.GetPage(4);
                Assert.Equal(304, page4.Letters.Count);
            }
        }
    }
}
