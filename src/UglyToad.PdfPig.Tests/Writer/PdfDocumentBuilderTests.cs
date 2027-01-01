namespace UglyToad.PdfPig.Tests.Writer
{
    using System.Xml.Linq;
    using Content;
    using Integration;
    using PdfPig.Actions;
    using PdfPig.Core;
    using PdfPig.Fonts.Standard14Fonts;
    using PdfPig.Parser.Parts;
    using PdfPig.Tokens;
    using PdfPig.Util;
    using PdfPig.Writer;
    using Tests.Fonts.TrueType;
    using UglyToad.PdfPig.Graphics.Operations.General;
    using UglyToad.PdfPig.Graphics.Operations.InlineImages;
    using UglyToad.PdfPig.Graphics.Operations.SpecialGraphicsState;
    using UglyToad.PdfPig.Outline;
    using UglyToad.PdfPig.Outline.Destinations;

    public class PdfDocumentBuilderTests
    {
        [Fact]
        public void CanWriteSingleBlankPage()
        {
            var result = CreateSingleBlankPage();

            WriteFile(nameof(CanWriteSinglePageHelloWorld), result);

            Assert.NotEmpty(result);

            var str = OtherEncodings.BytesAsLatin1String(result);
            Assert.StartsWith("%PDF", str);
            Assert.EndsWith("%%EOF", str);
        }

        [Fact]
        public void DrawOperationsRestoreLineWidthToDefault()
        {
            var builder = new PdfDocumentBuilder();
            var page = builder.AddPage(PageSize.A4);

            // Each shape drawn with a custom line width is followed by one drawn with the default
            // line width. Since the default emits no 'w' operation it inherits the graphics state,
            // so the preceding shape must have restored the line width to 1.
            page.DrawRectangle(new PdfPoint(20, 700), 100, 50, 7);
            page.DrawLine(new PdfPoint(20, 650), new PdfPoint(120, 650));

            page.DrawTriangle(new PdfPoint(20, 600), new PdfPoint(70, 640), new PdfPoint(120, 600), 5);
            page.DrawLine(new PdfPoint(20, 550), new PdfPoint(120, 550));

            page.DrawCircle(new PdfPoint(70, 480), 60, 3);
            page.DrawLine(new PdfPoint(20, 400), new PdfPoint(120, 400));

            page.DrawEllipsis(new PdfPoint(70, 330), 100, 60, 9);
            page.DrawLine(new PdfPoint(20, 250), new PdfPoint(120, 250));

            var bytes = builder.Build();

            WriteFile(nameof(DrawOperationsRestoreLineWidthToDefault), bytes);

            using (var document = PdfDocument.Open(bytes))
            {
                var paths = document.GetPage(1).Paths;

                Assert.Equal(
                    [7.0, 1.0, 5.0, 1.0, 3.0, 1.0, 9.0, 1.0],
                    paths.Select(p => p.LineWidth));
            }
        }

        [Fact]
        public void DrawOperationsWithDefaultLineWidthDoNotChangeLineWidth()
        {
            var builder = new PdfDocumentBuilder();
            var page = builder.AddPage(PageSize.A4);

            // An explicit line width set by the caller must survive shapes drawn with the default
            // line width, which are documented as leaving the graphics state alone.
            page.CurrentStream.Operations.Add(new SetLineWidth(4));

            page.DrawRectangle(new PdfPoint(20, 700), 100, 50);
            page.DrawTriangle(new PdfPoint(20, 600), new PdfPoint(70, 640), new PdfPoint(120, 600));
            page.DrawCircle(new PdfPoint(70, 480), 60);
            page.DrawLine(new PdfPoint(20, 400), new PdfPoint(120, 400));

            var bytes = builder.Build();

            using (var document = PdfDocument.Open(bytes))
            {
                var paths = document.GetPage(1).Paths;

                Assert.Equal([4.0, 4.0, 4.0, 4.0], paths.Select(p => p.LineWidth));
            }
        }

        [Fact]
        public void CanCreateSingleCustomPageSize()
        {
            var builder = new PdfDocumentBuilder();

            var page = builder.AddPage(120, 250);

            var font = builder.AddStandard14Font(Standard14Font.Helvetica);

            page.AddText("Small page.", 12, new PdfPoint(25, 200), font);

            var bytes = builder.Build();

            WriteFile(nameof(CanCreateSingleCustomPageSize), bytes);

            using (var document = PdfDocument.Open(bytes, ParsingOptions.LenientParsingOff))
            {
                Assert.Equal(1, document.NumberOfPages);

                var page1 = document.GetPage(1);

                Assert.Equal(120, page1.Width);
                Assert.Equal(250, page1.Height);

                Assert.Equal("Small page.", page1.Text);
            }
        }

        [Fact]
        public void CanFastAddPageAndInheritProps()
        {
            var first = IntegrationHelpers.GetDocumentPath("inherited_mediabox.pdf");
            var contents = File.ReadAllBytes(first);


            byte[] results = null;
            using (var existing = PdfDocument.Open(contents, ParsingOptions.LenientParsingOff))
            using (var output = new PdfDocumentBuilder())
            {
                output.AddPage(existing, 1);
                results = output.Build();
            }

            using (var rewritted = PdfDocument.Open(results, ParsingOptions.LenientParsingOff))
            {
                var pg = rewritted.GetPage(1);
                Assert.Equal(200, pg.MediaBox.Bounds.Width);
                Assert.Equal(100, pg.MediaBox.Bounds.Height);
            }
        }

        [Fact]
        public void AddPageUsesInheritedResourcesWhenPageHasNone()
        {
            var source = BuildRawPdf(
                "<< /Type /Catalog /Pages 2 0 R >>",
                "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 100 100] /Resources << /Font << /F1 4 0 R >> >> >>",
                "<< /Type /Page /Parent 2 0 R >>",
                "<< /Type /Font /Subtype /Type1 /BaseFont /Courier >>");

            var result = AddFirstPage(source);

            Assert.Contains("/Courier", OtherEncodings.BytesAsLatin1String(result));
        }

        [Theory]
        [InlineData("<< /Type /Page /Parent 2 0 R /Resources null >>", "null")]
        [InlineData("<< /Type /Pages /Parent 2 0 R /Kids [5 0 R] /Count 1 /Resources null >>", "<< /Type /Page /Parent 3 0 R >>")]
        public void AddPageInheritsPastNullResources(string third, string fifth)
        {
            // A null /Resources counts as none and hides nothing above it.
            var source = BuildRawPdf(
                "<< /Type /Catalog /Pages 2 0 R >>",
                "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 100 100] /Resources << /Font << /F1 4 0 R >> >> >>",
                third,
                "<< /Type /Font /Subtype /Type1 /BaseFont /Courier >>",
                fifth);

            var result = AddFirstPage(source);

            Assert.Contains("/Courier", OtherEncodings.BytesAsLatin1String(result));
        }

        [Fact]
        public void AddPageDoesNotMergeInheritedResourcesIntoPageResources()
        {
            // Own /Resources replace inherited ones, no merge (PDF 32000-1 7.7.3.4).
            var source = BuildRawPdf(
                "<< /Type /Catalog /Pages 2 0 R >>",
                "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 100 100] /Resources << /Font << /F1 4 0 R >> >> >>",
                "<< /Type /Page /Parent 2 0 R /Resources << /Font << /F2 5 0 R >> >> >>",
                "<< /Type /Font /Subtype /Type1 /BaseFont /Courier >>",
                "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>");

            var result = AddFirstPage(source);

            var text = OtherEncodings.BytesAsLatin1String(result);
            Assert.Contains("/Helvetica", text);
            Assert.DoesNotContain("/Courier", text);
        }

        [Fact]
        public void AddPageDoesNotCopySourcePageTreeThroughBackReference()
        {
            // A private key points back at the page; its /Parent reaches every page.
            var source = BuildRawPdf(
                "<< /Type /Catalog /Pages 2 0 R >>",
                "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 100 100] /Resources << >> >>",
                "<< /Type /Page /Parent 2 0 R /PrivateData 5 0 R >>",
                "<< /Type /Page /Parent 2 0 R /PrivateMarker (OTHER PAGE) >>",
                "<< /Pg 3 0 R >>");

            var result = AddFirstPage(source);

            Assert.DoesNotContain("OTHER PAGE", OtherEncodings.BytesAsLatin1String(result));

            using (var document = PdfDocument.Open(result, ParsingOptions.LenientParsingOff))
            {
                Assert.Equal(1, document.NumberOfPages);
            }
        }

        [Fact]
        public void AddPageDoesNotCopySourcePageTreeThroughAnnotationPopup()
        {
            // The popup's /Parent is the original annotation, whose /P is the page.
            var source = BuildRawPdf(
                "<< /Type /Catalog /Pages 2 0 R >>",
                "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 100 100] /Resources << >> >>",
                "<< /Type /Page /Parent 2 0 R /Annots [5 0 R] >>",
                "<< /Type /Page /Parent 2 0 R /PrivateMarker (OTHER PAGE) >>",
                "<< /Type /Annot /Subtype /Text /Rect [10 10 20 20] /P 3 0 R /Popup 6 0 R >>",
                "<< /Type /Annot /Subtype /Popup /Rect [20 20 60 60] /Parent 5 0 R >>");

            var result = AddFirstPage(source);

            Assert.DoesNotContain("OTHER PAGE", OtherEncodings.BytesAsLatin1String(result));
        }

        [Fact]
        public void AddPageKeepsAnnotationAndPopupLinkedToTheirAnnotsEntries()
        {
            // Acrobat cannot edit or delete an annotation that is not an indirect object.
            var source = BuildRawPdf(
                "<< /Type /Catalog /Pages 2 0 R >>",
                "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 100 100] /Resources << >> >>",
                "<< /Type /Page /Parent 2 0 R /Annots [4 0 R 5 0 R] >>",
                "<< /Type /Annot /Subtype /Highlight /Rect [10 10 20 20] /QuadPoints [10 20 20 20 10 10 20 10] /P 3 0 R /Popup 5 0 R >>",
                "<< /Type /Annot /Subtype /Popup /Rect [20 20 60 60] /Parent 4 0 R >>");

            var result = AddFirstPage(source);

            using (var document = PdfDocument.Open(result, ParsingOptions.LenientParsingOff))
            {
                var scanner = document.Structure.TokenScanner;
                var annots = document.GetPage(1).Dictionary.Get<ArrayToken>(NameToken.Annots, scanner);

                Assert.Equal(2, annots.Length);
                var highlightRef = Assert.IsType<IndirectReferenceToken>(annots[0]);
                var popupRef = Assert.IsType<IndirectReferenceToken>(annots[1]);

                var highlight = DirectObjectFinder.Get<DictionaryToken>(highlightRef, scanner);
                var popup = DirectObjectFinder.Get<DictionaryToken>(popupRef, scanner);

                Assert.Equal(popupRef.Data, Assert.IsType<IndirectReferenceToken>(highlight.Data[NameToken.Popup]).Data);
                Assert.Equal(highlightRef.Data, Assert.IsType<IndirectReferenceToken>(popup.Data[NameToken.Parent]).Data);
            }
        }

        private static byte[] AddFirstPage(byte[] source)
        {
            using (var document = PdfDocument.Open(source, ParsingOptions.LenientParsingOff))
            using (var builder = new PdfDocumentBuilder())
            {
                builder.AddPage(document, 1);
                return builder.Build();
            }
        }

        /// <summary>
        /// Writes the given dictionaries as objects 1 to n with a valid cross-reference table.
        /// </summary>
        private static byte[] BuildRawPdf(params string[] objects)
        {
            var invariant = System.Globalization.CultureInfo.InvariantCulture;
            var pdf = new System.Text.StringBuilder("%PDF-1.7\n");
            var offsets = new List<int>();

            for (var i = 0; i < objects.Length; i++)
            {
                offsets.Add(pdf.Length);
                pdf.Append(string.Format(invariant, "{0} 0 obj\n{1}\nendobj\n", i + 1, objects[i]));
            }

            var xref = pdf.Length;
            pdf.Append(string.Format(invariant, "xref\n0 {0}\n0000000000 65535 f \n", objects.Length + 1));
            foreach (var offset in offsets)
            {
                pdf.Append(string.Format(invariant, "{0:D10} 00000 n \n", offset));
            }

            pdf.Append(string.Format(invariant, "trailer\n<< /Size {0} /Root 1 0 R >>\nstartxref\n{1}\n%%EOF\n", objects.Length + 1, xref));

            return OtherEncodings.StringAsLatin1Bytes(pdf.ToString());
        }

        [Fact]
        public void AddPageRenamesClashingFieldNames()
        {
            // Acrobat shows only the first of two widgets sharing a field name.
            var source = BuildRawPdf(
                "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [4 0 R] >> >>",
                "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 100 100] /Resources << >> >>",
                "<< /Type /Page /Parent 2 0 R /Annots [4 0 R] >>",
                "<< /Type /Annot /Subtype /Widget /FT /Sig /T (Signature1) /Rect [10 10 50 30] /F 132 >>");

            byte[] result;
            using (var first = PdfDocument.Open(source, ParsingOptions.LenientParsingOff))
            using (var second = PdfDocument.Open(source, ParsingOptions.LenientParsingOff))
            using (var builder = new PdfDocumentBuilder())
            {
                builder.AddPage(first, 1);
                builder.AddPage(second, 1);
                result = builder.Build();
            }

            using (var document = PdfDocument.Open(result, ParsingOptions.LenientParsingOff))
            {
                var names = document.GetPages()
                    .SelectMany(p => p.GetAnnotations())
                    .Select(a => a.AnnotationDictionary.Get<StringToken>(NameToken.T, document.Structure.TokenScanner).Data)
                    .ToList();

                Assert.Equal(2, names.Count);
                Assert.Equal("Signature1", names[0]);
                Assert.NotEqual(names[0], names[1]);
            }
        }

        [Fact]
        public void CanFastAddPageWithStreamSubtype()
        {
            var first = IntegrationHelpers.GetDocumentPath("steam_in_page_dict.pdf");
            var contents = File.ReadAllBytes(first);


            byte[] results = null;
            using (var existing = PdfDocument.Open(contents, ParsingOptions.LenientParsingOff))
            using (var output = new PdfDocumentBuilder())
            {
                output.AddPage(existing, 1);
                results = output.Build();
            }

            using (var rewritted = PdfDocument.Open(results, ParsingOptions.LenientParsingOff))
            {
                // really just checking for no exception...
                var pg = rewritted.GetPage(1);
                Assert.NotNull(pg.Content);
            }
        }

        [Fact]
        public void CanFastAddPageAndStripLinkAnnots()
        {
            var first = IntegrationHelpers.GetDocumentPath("outline.pdf");
            var contents = File.ReadAllBytes(first);

            var annotCount = 0;
            byte[] results = null;
            using (var existing = PdfDocument.Open(contents, ParsingOptions.LenientParsingOff))
            using (var output = new PdfDocumentBuilder())
            {
                output.AddPage(existing, 1);
                results = output.Build();
                var pg = existing.GetPage(1);
                var annots = pg.GetAnnotations().ToArray();
                annotCount = annots.Length;
                Assert.Contains(annots, x => x.Type == Annotations.AnnotationType.Link);
            }

            using (var rewritten = PdfDocument.Open(results, ParsingOptions.LenientParsingOff))
            {
                var pg = rewritten.GetPage(1);
                var annots = pg.GetAnnotations().ToArray();
                Assert.Equal(annotCount - 1, annots.Length);
                Assert.DoesNotContain(annots, x => x.Type == Annotations.AnnotationType.Link);
            }
        }

        [Fact]
        public void CanFastAddPageAndStripAllAnnots()
        {
            var first = IntegrationHelpers.GetDocumentPath("outline.pdf");
            var contents = File.ReadAllBytes(first);

            byte[] results = null;
            using (var existing = PdfDocument.Open(contents, ParsingOptions.LenientParsingOff))
            using (var output = new PdfDocumentBuilder())
            {
                output.AddPage(existing, 1, new PdfDocumentBuilder.AddPageOptions
                {
                    KeepAnnotations = false
                });
                results = output.Build();
                var pg = existing.GetPage(1);
                var annots = pg.ExperimentalAccess.GetAnnotations().ToList();
                Assert.NotEmpty(annots);
            }

            using (var rewritten = PdfDocument.Open(results, ParsingOptions.LenientParsingOff))
            {
                var pg = rewritten.GetPage(1);
                var annots = pg.ExperimentalAccess.GetAnnotations().ToList();
                Assert.Empty(annots);
            }
        }

        [Fact]
        public void CanReadSingleBlankPage()
        {
            var result = CreateSingleBlankPage();

            using (var document = PdfDocument.Open(result, new ParsingOptions { UseLenientParsing = false }))
            {
                Assert.Equal(1, document.NumberOfPages);

                var page = document.GetPage(1);

                Assert.Equal(PageSize.A4, page.Size);

                Assert.Empty(page.Letters);

                Assert.NotNull(document.Structure.Catalog);

                foreach (var offset in document.Structure.CrossReferenceTable.ObjectOffsets)
                {
                    var obj = document.Structure.GetObject(offset.Key);
                
                    Assert.NotNull(obj);
                }
            }
        }

        private static byte[] CreateSingleBlankPage()
        {
            var builder = new PdfDocumentBuilder();

            builder.AddPage(PageSize.A4);

            var result = builder.Build();

            return result;
        }




        [Fact]
        public void CanWriteSinglePageStandard14FontHelloWorld()
        {
            var builder = new PdfDocumentBuilder();

            PdfPageBuilder page = builder.AddPage(PageSize.A4);

            PdfDocumentBuilder.AddedFont font = builder.AddStandard14Font(Standard14Font.Helvetica);

            page.AddText("Hello World!", 12, new PdfPoint(25, 520), font);

            var b = builder.Build();

            WriteFile(nameof(CanWriteSinglePageStandard14FontHelloWorld), b);

            using (var document = PdfDocument.Open(b))
            {
                var page1 = document.GetPage(1);

                Assert.Equal(new[] { "Hello", "World!" }, page1.GetWords().Select(x => x.Text));
            }
        }

        [Fact]
        public void CanWriteSinglePageInvisibleHelloWorld()
        {
            var builder = new PdfDocumentBuilder();

            PdfPageBuilder page = builder.AddPage(PageSize.A4);

            PdfDocumentBuilder.AddedFont font = builder.AddStandard14Font(Standard14Font.Helvetica);

            page.SetTextRenderingMode(TextRenderingMode.Neither);

            page.AddText("Hello World!", 12, new PdfPoint(25, 520), font);

            var b = builder.Build();

            WriteFile(nameof(CanWriteSinglePageInvisibleHelloWorld), b);

            using (var document = PdfDocument.Open(b))
            {
                var page1 = document.GetPage(1);

                Assert.Equal(new[] { "Hello", "World!" }, page1.GetWords().Select(x => x.Text));
            }
        }

        [Fact]
        public void CanWriteSinglePageMixedRenderingMode()
        {
            var builder = new PdfDocumentBuilder();

            PdfPageBuilder page = builder.AddPage(PageSize.A4);

            PdfDocumentBuilder.AddedFont font = builder.AddStandard14Font(Standard14Font.Helvetica);

            page.AddText("Hello World!", 12, new PdfPoint(25, 520), font);

            page.SetTextRenderingMode(TextRenderingMode.Neither);

            page.AddText("Invisible!", 12, new PdfPoint(25, 500), font);

            page.SetTextRenderingMode(TextRenderingMode.Fill);

            page.AddText("Filled again!", 12, new PdfPoint(25, 480), font);

            var b = builder.Build();

            WriteFile(nameof(CanWriteSinglePageMixedRenderingMode), b);

            using (var document = PdfDocument.Open(b))
            {
                var page1 = document.GetPage(1);

                Assert.Equal(new[] { "Hello", "World!", "Invisible!", "Filled", "again!" }, page1.GetWords().Select(x => x.Text));
            }
        }

        [Fact]
        public void CanWriteSinglePageHelloWorld()
        {
            var builder = new PdfDocumentBuilder();

            var page = builder.AddPage(PageSize.A4);

            page.DrawLine(new PdfPoint(30, 520), new PdfPoint(360, 520));
            page.DrawLine(new PdfPoint(360, 520), new PdfPoint(360, 250));

            page.SetStrokeColor(250, 132, 131);
            page.DrawLine(new PdfPoint(25, 70), new PdfPoint(100, 70), 3);
            page.ResetColor();
            page.DrawRectangle(new PdfPoint(30, 200), 250, 100, 0.5);
            page.DrawRectangle(new PdfPoint(30, 100), 250, 100, 0.5);

            var file = TrueTypeTestHelper.GetFileBytes("Andada-Regular.ttf");

            var font = builder.AddTrueTypeFont(file);

            var letters = page.AddText("Hello World!", 12, new PdfPoint(30, 50), font);

            Assert.NotEmpty(page.CurrentStream.Operations);

            var b = builder.Build();

            WriteFile(nameof(CanWriteSinglePageHelloWorld), b);

            Assert.NotEmpty(b);

            using (var document = PdfDocument.Open(b))
            {
                var page1 = document.GetPage(1);

                Assert.Equal("Hello World!", page1.Text);

                var h = page1.Letters[0];

                Assert.Equal("H", h.Value);
                Assert.Equal("Andada-Regular", h.FontName);

                var comparer = new DoubleComparer(0.01);
                var pointComparer = new PointComparer(comparer);

                for (int i = 0; i < page1.Letters.Count; i++)
                {
                    var readerLetter = page1.Letters[i];
                    var writerLetter = letters[i];

                    Assert.Equal(readerLetter.Value, writerLetter.Value);
                    Assert.Equal(readerLetter.Location, writerLetter.Location, pointComparer);
                    Assert.Equal(readerLetter.FontSize, writerLetter.FontSize, comparer);
                    Assert.Equal(readerLetter.BoundingBox.Width, writerLetter.BoundingBox.Width, comparer);
                    Assert.Equal(readerLetter.BoundingBox.Height, writerLetter.BoundingBox.Height, comparer);
                    Assert.Equal(readerLetter.BoundingBox.BottomLeft, writerLetter.BoundingBox.BottomLeft, pointComparer);
                }
            }
        }

        [Fact]
        public void CanWriteRobotoAccentedCharacters()
        {
            var builder = new PdfDocumentBuilder();

            builder.DocumentInformation.Title = "Hello Roboto!";

            var page = builder.AddPage(PageSize.A4);

            var font = builder.AddTrueTypeFont(TrueTypeTestHelper.GetFileBytes("Roboto-Regular.ttf"));

            page.AddText("eé", 12, new PdfPoint(30, 520), font);

            Assert.NotEmpty(page.CurrentStream.Operations);

            var b = builder.Build();

            WriteFile(nameof(CanWriteRobotoAccentedCharacters), b);

            Assert.NotEmpty(b);

            using (var document = PdfDocument.Open(b))
            {
                var page1 = document.GetPage(1);

                Assert.Equal("eé", page1.Text);
            }
        }

        [Fact]
        public void WindowsOnlyCanWriteSinglePageAccentedCharactersSystemFont()
        {
            var builder = new PdfDocumentBuilder();

            builder.DocumentInformation.Title = "Hello Windows!";

            var page = builder.AddPage(PageSize.A4);

            var file = @"C:\Windows\Fonts\Calibri.ttf";

            if (!File.Exists(file))
            {
                return;
            }

            byte[] bytes;
            try
            {
                bytes = File.ReadAllBytes(file);
            }
            catch
            {
                return;
            }

            var font = builder.AddTrueTypeFont(bytes);

            page.AddText("eé", 12, new PdfPoint(30, 520), font);

            Assert.NotEmpty(page.CurrentStream.Operations);

            var b = builder.Build();

            WriteFile(nameof(WindowsOnlyCanWriteSinglePageAccentedCharactersSystemFont), b);

            Assert.NotEmpty(b);

            using (var document = PdfDocument.Open(b))
            {
                var page1 = document.GetPage(1);

                Assert.Equal("eé", page1.Text);
            }
        }

        [Fact]
        public void WindowsOnlyCanWriteSinglePageHelloWorldSystemFont()
        {
            var builder = new PdfDocumentBuilder();

            builder.DocumentInformation.Title = "Hello Windows!";

            var page = builder.AddPage(PageSize.A4);

            var file = @"C:\Windows\Fonts\BASKVILL.TTF";

            if (!File.Exists(file))
            {
                return;
            }

            byte[] bytes;
            try
            {
                bytes = File.ReadAllBytes(file);
            }
            catch
            {
                return;
            }

            var font = builder.AddTrueTypeFont(bytes);

            var letters = page.AddText("Hello World!", 16, new PdfPoint(30, 520), font);
            page.AddText("This is some further text continuing to write", 12, new PdfPoint(30, 500), font);

            Assert.NotEmpty(page.CurrentStream.Operations);

            var b = builder.Build();

            WriteFile(nameof(WindowsOnlyCanWriteSinglePageHelloWorldSystemFont), b);

            Assert.NotEmpty(b);

            using (var document = PdfDocument.Open(b))
            {
                var page1 = document.GetPage(1);

                Assert.StartsWith("Hello World!", page1.Text);

                var h = page1.Letters[0];

                Assert.Equal("H", h.Value);
                Assert.Equal("BaskOldFace", h.FontName);

                var comparer = new DoubleComparer(0.01);
                var pointComparer = new PointComparer(comparer);

                for (int i = 0; i < letters.Count; i++)
                {
                    var readerLetter = page1.Letters[i];
                    var writerLetter = letters[i];

                    Assert.Equal(readerLetter.Value, writerLetter.Value);
                    Assert.Equal(readerLetter.Location, writerLetter.Location, pointComparer);
                    Assert.Equal(readerLetter.FontSize, writerLetter.FontSize, comparer);
                    Assert.Equal(readerLetter.BoundingBox.Width, writerLetter.BoundingBox.Width, comparer);
                    Assert.Equal(readerLetter.BoundingBox.Height, writerLetter.BoundingBox.Height, comparer);
                    Assert.Equal(readerLetter.BoundingBox.BottomLeft, writerLetter.BoundingBox.BottomLeft, pointComparer);
                }
            }
        }

        [Fact]
        public void CanWriteSinglePageWithAccentedCharacters()
        {
            var builder = new PdfDocumentBuilder();
            var page = builder.AddPage(PageSize.A4);

            var file = TrueTypeTestHelper.GetFileBytes("Roboto-Regular.ttf");

            var font = builder.AddTrueTypeFont(file);

            page.AddText("é (lower case, upper case É).", 9,
                new PdfPoint(30, page.PageSize.Height - 50), font);

            var bytes = builder.Build();
            WriteFile(nameof(CanWriteSinglePageWithAccentedCharacters), bytes);

            using (var document = PdfDocument.Open(bytes))
            {
                var page1 = document.GetPage(1);

                Assert.Equal("é (lower case, upper case É).", page1.Text);
            }
        }

        [Fact]
        public void CanWriteTwoPageDocument()
        {
            var builder = new PdfDocumentBuilder();
            var page1 = builder.AddPage(PageSize.A4);
            var page2 = builder.AddPage(PageSize.A4);

            var font = builder.AddTrueTypeFont(TrueTypeTestHelper.GetFileBytes("Roboto-Regular.ttf"));

            var topLine = new PdfPoint(30, page1.PageSize.Height - 60);
            var letters = page1.AddText("Lorem ipsum dolor sit amet, consectetur adipiscing elit, sed do eiusmod tempor", 9, topLine, font);
            page1.AddText("incididunt ut labore et dolore magna aliqua.", 9, new PdfPoint(30, topLine.Y - letters.Max(x => x.BoundingBox.Height) - 5), font);

            var page2Letters = page2.AddText("The very hungry caterpillar ate all the apples in the garden.", 12, topLine, font);
            var left = page2Letters[0].BoundingBox.Left;
            var bottom = page2Letters.Min(x => x.BoundingBox.Bottom);
            var right = page2Letters[page2Letters.Count - 1].BoundingBox.Right;
            var top = page2Letters.Max(x => x.BoundingBox.Top);
            page2.SetStrokeColor(10, 250, 69);
            page2.DrawRectangle(new PdfPoint(left, bottom), right - left, top - bottom);

            var bytes = builder.Build();
            WriteFile(nameof(CanWriteTwoPageDocument), bytes);

            using (var document = PdfDocument.Open(bytes))
            {
                var page1Out = document.GetPage(1);

                Assert.StartsWith("Lorem ipsum dolor sit", page1Out.Text);

                var page2Out = document.GetPage(2);

                Assert.StartsWith("The very hungry caterpillar", page2Out.Text);
            }
        }

        [Fact]
        public void CanWriteSinglePageWithCzechCharacters()
        {
            var builder = new PdfDocumentBuilder();
            var page = builder.AddPage(PageSize.A4);

            var font = builder.AddTrueTypeFont(TrueTypeTestHelper.GetFileBytes("Roboto-Regular.ttf"));

            page.AddText("Hello: řó", 9,
                new PdfPoint(30, page.PageSize.Height - 50), font);

            var bytes = builder.Build();
            WriteFile(nameof(CanWriteSinglePageWithCzechCharacters), bytes);

            using (var document = PdfDocument.Open(bytes))
            {
                var page1 = document.GetPage(1);

                Assert.Equal("Hello: řó", page1.Text);
            }
        }

        [Fact]
        public void CanWriteMoreThan255DistinctCharactersWithCompositeTrueTypeFont()
        {
            var builder = new PdfDocumentBuilder();
            var page = builder.AddPage(PageSize.A4);

            var font = builder.AddCompositeTrueTypeFont(TrueTypeTestHelper.GetFileBytes("Roboto-Regular.ttf"));

            // Basic Latin, Latin-1 Supplement and Latin Extended-A, without control characters.
            var characters = Enumerable.Range(0x21, 94)
                .Concat(Enumerable.Range(0xA0, 224))
                .Select(x => (char)x)
                .ToArray();

            var lines = new List<string>();
            for (var i = 0; i < characters.Length; i += 40)
            {
                lines.Add(new string(characters, i, Math.Min(40, characters.Length - i)));
            }

            for (var i = 0; i < lines.Count; i++)
            {
                page.AddText(lines[i], 10, new PdfPoint(30, page.PageSize.Height - 50 - (i * 14)), font);
            }

            var bytes = builder.Build();
            WriteFile(nameof(CanWriteMoreThan255DistinctCharactersWithCompositeTrueTypeFont), bytes);

            using (var document = PdfDocument.Open(bytes))
            {
                Assert.Equal(string.Concat(lines), document.GetPage(1).Text);
            }
        }

        [Fact]
        public void CanWriteChineseTextWithCompositeTrueTypeFont()
        {
            var builder = new PdfDocumentBuilder();
            var page = builder.AddPage(PageSize.A4);

            var font = builder.AddCompositeTrueTypeFont(TrueTypeTestHelper.GetFileBytes("PMingLiU.ttf"));

            var characters = Enumerable.Range(0x4E00, 1200).Select(x => (char)x).ToArray();

            var lines = new List<string>();
            for (var i = 0; i < characters.Length; i += 40)
            {
                lines.Add(new string(characters, i, 40));
            }

            for (var i = 0; i < lines.Count; i++)
            {
                page.AddText(lines[i], 10, new PdfPoint(30, page.PageSize.Height - 50 - (i * 14)), font);
            }

            var bytes = builder.Build();
            WriteFile(nameof(CanWriteChineseTextWithCompositeTrueTypeFont), bytes);

            using (var document = PdfDocument.Open(bytes))
            {
                Assert.Equal(string.Concat(lines), document.GetPage(1).Text);
            }
        }

        [Fact]
        public void CompositeTrueTypeFontEmbedsOnlyTheGlyphsOfTheText()
        {
            var builder = new PdfDocumentBuilder();
            var page = builder.AddPage(PageSize.A4);

            var font = builder.AddCompositeTrueTypeFont(TrueTypeTestHelper.GetFileBytes("PMingLiU.ttf"));

            page.AddText("你好", 12, new PdfPoint(30, page.PageSize.Height - 50), font);

            var bytes = builder.Build();

            // The font file has 638 KB while a subset with two glyphs needs a few kilobytes.
            Assert.True(bytes.Length < 20_000, $"The document has {bytes.Length} bytes.");
        }

        [Fact]
        public void CompositeTrueTypeFontThrowsForCharacterNotInFont()
        {
            var builder = new PdfDocumentBuilder();
            var page = builder.AddPage(PageSize.A4);

            var font = builder.AddCompositeTrueTypeFont(TrueTypeTestHelper.GetFileBytes("Roboto-Regular.ttf"));

            Assert.Throws<InvalidOperationException>(() => page.AddText("你好", 12, new PdfPoint(30, page.PageSize.Height - 50), font));
        }

        [Fact]
        public void CanWriteCharacterOutsideTheBasicMultilingualPlaneWithCompositeTrueTypeFont()
        {
            var builder = new PdfDocumentBuilder();
            var page = builder.AddPage(PageSize.A4);

            var font = builder.AddCompositeTrueTypeFont(TrueTypeTestHelper.GetFileBytes("Roboto-Regular-Subset-Digits-Supplementary.ttf"));

            // U+20BB7 is a surrogate pair in UTF-16.
            const string text = "1\U00020BB72";
            var letters = page.AddText(text, 12, new PdfPoint(30, page.PageSize.Height - 50), font);

            Assert.Equal(new[] { "1", "\U00020BB7", "2" }, letters.Select(x => x.Value));
            // The test font maps U+20BB7 to the glyph of '7', so it advances as far.
            var seven = page.MeasureText("7", 12, new PdfPoint(0, 0), font)[0];
            Assert.Equal(seven.EndBaseLine.X - seven.StartBaseLine.X, letters[1].EndBaseLine.X - letters[1].StartBaseLine.X, 3);

            var bytes = builder.Build();
            WriteFile(nameof(CanWriteCharacterOutsideTheBasicMultilingualPlaneWithCompositeTrueTypeFont), bytes);

            using (var document = PdfDocument.Open(bytes))
            {
                var page1 = document.GetPage(1);

                Assert.Equal(text, page1.Text);
                Assert.Equal(new[] { "1", "\U00020BB7", "2" }, page1.Letters.Select(x => x.Value));

                var pointComparer = new PointComparer(new DoubleComparer(0.01));
                for (var i = 0; i < letters.Count; i++)
                {
                    Assert.Equal(letters[i].Location, page1.Letters[i].Location, pointComparer);
                    Assert.Equal(letters[i].BoundingBox.TopRight, page1.Letters[i].BoundingBox.TopRight, pointComparer);
                }
            }
        }

        [Fact]
        public void SimpleFontSuggestsACompositeFontForACharacterOutsideTheBasicMultilingualPlane()
        {
            var builder = new PdfDocumentBuilder();
            var page = builder.AddPage(PageSize.A4);

            var trueType = builder.AddTrueTypeFont(TrueTypeTestHelper.GetFileBytes("Roboto-Regular-Subset-Digits-Supplementary.ttf"));
            var standard14 = builder.AddStandard14Font(Standard14Font.Helvetica);

            foreach (var font in new[] { trueType, standard14 })
            {
                var exception = Assert.Throws<InvalidOperationException>(() => page.AddText("1\U00020BB7", 12, new PdfPoint(30, page.PageSize.Height - 50), font));
                Assert.Contains(nameof(PdfDocumentBuilder.AddCompositeTrueTypeFont), exception.Message);
            }
        }

        [Fact]
        public void CompositeTrueTypeFontThrowsForLoneSurrogate()
        {
            var builder = new PdfDocumentBuilder();
            var page = builder.AddPage(PageSize.A4);

            var font = builder.AddCompositeTrueTypeFont(TrueTypeTestHelper.GetFileBytes("Roboto-Regular-Subset-Digits-Supplementary.ttf"));

            Assert.Throws<InvalidOperationException>(() => page.AddText("1\uD842", 12, new PdfPoint(30, page.PageSize.Height - 50), font));
        }

        [Fact]
        public void CompositeTrueTypeFontLettersAreReadBackWhereTheyWereWritten()
        {
            var builder = new PdfDocumentBuilder();
            var page = builder.AddPage(PageSize.A4);

            var font = builder.AddCompositeTrueTypeFont(TrueTypeTestHelper.GetFileBytes("Roboto-Regular.ttf"));

            var letters = page.AddText("Grüße, Привет, Γεια σου!", 12, new PdfPoint(30, page.PageSize.Height - 50), font);

            var bytes = builder.Build();
            WriteFile(nameof(CompositeTrueTypeFontLettersAreReadBackWhereTheyWereWritten), bytes);

            using (var document = PdfDocument.Open(bytes))
            {
                var readLetters = document.GetPage(1).Letters;

                Assert.Equal(letters.Count, readLetters.Count);

                var pointComparer = new PointComparer(new DoubleComparer(0.01));

                for (var i = 0; i < letters.Count; i++)
                {
                    Assert.Equal(letters[i].Value, readLetters[i].Value);
                    Assert.Equal(letters[i].Location, readLetters[i].Location, pointComparer);
                    Assert.Equal(letters[i].BoundingBox.BottomLeft, readLetters[i].BoundingBox.BottomLeft, pointComparer);
                    Assert.Equal(letters[i].BoundingBox.TopRight, readLetters[i].BoundingBox.TopRight, pointComparer);
                }
            }
        }

        [Fact]
        public void CanWriteSinglePageWithJpeg()
        {
            var builder = new PdfDocumentBuilder();
            var page = builder.AddPage(PageSize.A4);

            var font = builder.AddStandard14Font(Standard14Font.Helvetica);

            page.AddText("Smile", 12, new PdfPoint(25, page.PageSize.Height - 52), font);

            var img = IntegrationHelpers.GetDocumentPath("smile-250-by-160.jpg", false);

            var expectedBounds = new PdfRectangle(25, page.PageSize.Height - 300, 200, page.PageSize.Height - 200);

            var imageBytes = File.ReadAllBytes(img);

            page.AddJpeg(imageBytes, expectedBounds);

            var bytes = builder.Build();
            WriteFile(nameof(CanWriteSinglePageWithJpeg), bytes);

            using (var document = PdfDocument.Open(bytes))
            {
                var page1 = document.GetPage(1);

                Assert.Equal("Smile", page1.Text);

                var image = Assert.Single(page1.GetImages());

                Assert.NotNull(image);

                Assert.Equal(expectedBounds.BottomLeft, image.BoundingBox.BottomLeft);
                Assert.Equal(expectedBounds.TopRight, image.BoundingBox.TopRight);

                Assert.Equal(imageBytes, image.RawMemory.ToArray());
            }
        }

        [Fact]
        public void CanWrite2PagesSharingJpeg()
        {
            var builder = new PdfDocumentBuilder();
            var page = builder.AddPage(PageSize.A4);

            var font = builder.AddStandard14Font(Standard14Font.Helvetica);

            page.AddText("Smile", 12, new PdfPoint(25, page.PageSize.Height - 52), font);

            var img = IntegrationHelpers.GetDocumentPath("smile-250-by-160.jpg", false);

            var expectedBounds1 = new PdfRectangle(25, page.PageSize.Height - 300, 200, page.PageSize.Height - 200);

            var imageBytes = File.ReadAllBytes(img);

            var expectedBounds2 = new PdfRectangle(25, 600, 75, 650);

            var jpeg = page.AddJpeg(imageBytes, expectedBounds1);
            page.AddJpeg(jpeg, expectedBounds2);

            var expectedBounds3 = new PdfRectangle(30, 500, 130, 550);

            var page2 = builder.AddPage(PageSize.A4);
            page2.AddJpeg(jpeg, expectedBounds3);

            var bytes = builder.Build();
            WriteFile(nameof(CanWrite2PagesSharingJpeg), bytes);

            using (var document = PdfDocument.Open(bytes))
            {
                var page1 = document.GetPage(1);

                Assert.Equal("Smile", page1.Text);

                var page1Images = page1.GetImages().ToList();
                Assert.Equal(2, page1Images.Count);

                var image1 = page1Images[0];
                Assert.Equal(expectedBounds1, image1.BoundingBox);

                var image2 = page1Images[1];
                Assert.Equal(expectedBounds2, image2.BoundingBox);

                var page2Doc = document.GetPage(2);

                var image3 = Assert.Single(page2Doc.GetImages());

                Assert.NotNull(image3);

                Assert.Equal(expectedBounds3, image3.BoundingBox);

                Assert.Equal(imageBytes, image1.RawMemory.ToArray());
                Assert.Equal(imageBytes, image2.RawMemory.ToArray());
                Assert.Equal(imageBytes, image3.RawMemory.ToArray());
            }
        }

        [Theory]
        [InlineData(PdfAStandard.A1B)]
        [InlineData(PdfAStandard.A1A)]
        [InlineData(PdfAStandard.A2B)]
        [InlineData(PdfAStandard.A2A)]
        [InlineData(PdfAStandard.A3B)]
        [InlineData(PdfAStandard.A3A)]
        public void CanGeneratePdfAFile(PdfAStandard standard)
        {
            var builder = new PdfDocumentBuilder
            {
                ArchiveStandard = standard
            };

            var page = builder.AddPage(PageSize.A4);

            var imgBytes = File.ReadAllBytes(IntegrationHelpers.GetDocumentPath("smile-250-by-160.jpg", false));
            page.AddJpeg(imgBytes, new PdfRectangle(50, 70, 150, 130));

            var font = builder.AddTrueTypeFont(TrueTypeTestHelper.GetFileBytes("Roboto-Regular.ttf"));

            page.AddText($"Howdy PDF/{standard}!", 10, new PdfPoint(25, 700), font);

            var bytes = builder.Build();

            WriteFile(nameof(CanGeneratePdfAFile) + standard, bytes);

            using (var pdf = PdfDocument.Open(bytes, ParsingOptions.LenientParsingOff))
            {
                Assert.Equal(1, pdf.NumberOfPages);

                Assert.True(pdf.TryGetXmpMetadata(out var xmp));

                Assert.NotNull(xmp.GetXDocument());
            }
        }

        [Theory]
        [InlineData(PdfAStandard.A1B)]
        [InlineData(PdfAStandard.A1A)]
        [InlineData(PdfAStandard.A2B)]
        [InlineData(PdfAStandard.A2A)]
        [InlineData(PdfAStandard.A3B)]
        [InlineData(PdfAStandard.A3A)]
        public void CanGeneratePdfAFileWithCompositeTrueTypeFont(PdfAStandard standard)
        {
            var builder = new PdfDocumentBuilder
            {
                ArchiveStandard = standard
            };

            var page = builder.AddPage(PageSize.A4);

            var font = builder.AddCompositeTrueTypeFont(TrueTypeTestHelper.GetFileBytes("Roboto-Regular.ttf"));

            var text = $"Howdy PDF/{standard}! Grüße, Привет";

            page.AddText(text, 10, new PdfPoint(25, 700), font);

            var bytes = builder.Build();

            WriteFile(nameof(CanGeneratePdfAFileWithCompositeTrueTypeFont) + standard, bytes);

            using (var pdf = PdfDocument.Open(bytes, ParsingOptions.LenientParsingOff))
            {
                Assert.Equal(text, pdf.GetPage(1).Text);

                Assert.True(pdf.TryGetXmpMetadata(out var xmp));

                Assert.NotNull(xmp.GetXDocument());
            }
        }

        [Theory]
        [InlineData(PdfAStandard.A1B)]
        [InlineData(PdfAStandard.A2B)]
        [InlineData(PdfAStandard.A3B)]
        public void PdfAXmpMetadataMatchesDocumentInformation(PdfAStandard standard)
        {
            var builder = new PdfDocumentBuilder
            {
                ArchiveStandard = standard
            };

            builder.AddPage(PageSize.A4);

            builder.DocumentInformation.Title = "Annual report";
            builder.DocumentInformation.Author = "Doe, Jane";
            builder.DocumentInformation.Subject = "Finance";
            builder.DocumentInformation.Keywords = "report, 2026";
            builder.DocumentInformation.CreationDate = "D:20261230101500+01'00'";
            builder.DocumentInformation.ModifiedDate = "D:20261230111500";

            using var pdf = PdfDocument.Open(builder.Build(), ParsingOptions.LenientParsingOff);

            Assert.True(pdf.TryGetXmpMetadata(out var xmp));
            var xml = xmp.GetXDocument();

            XNamespace rdf = "http://www.w3.org/1999/02/22-rdf-syntax-ns#";
            XNamespace dc = "http://purl.org/dc/elements/1.1/";
            XNamespace basic = "http://ns.adobe.com/xap/1.0/";
            XNamespace adobePdf = "http://ns.adobe.com/pdf/1.3/";

            void AssertArray(string property, string arrayType, string expected, string? language)
            {
                var array = Assert.Single(Assert.Single(xml.Descendants(dc + property)).Elements());
                Assert.Equal(rdf + arrayType, array.Name);

                var item = Assert.Single(array.Elements(rdf + "li"));
                Assert.Equal(expected, item.Value);
                Assert.Equal(language, item.Attribute(XNamespace.Xml + "lang")?.Value);
            }

            AssertArray("title", "Alt", "Annual report", "x-default");
            AssertArray("description", "Alt", "Finance", "x-default");
            AssertArray("creator", "Seq", "Doe, Jane", null);

            Assert.Equal("report, 2026", Assert.Single(xml.Descendants(adobePdf + "Keywords")).Value);
            Assert.Equal("2026-12-30T10:15:00+01:00", Assert.Single(xml.Descendants(basic + "CreateDate")).Value);
            Assert.Equal("2026-12-30T11:15:00+00:00", Assert.Single(xml.Descendants(basic + "ModifyDate")).Value);
        }

        [Fact]
        public void PdfAXmpMetadataRemovesDuplicateDescriptionAttributes()
        {
            XNamespace rdf = "http://www.w3.org/1999/02/22-rdf-syntax-ns#";
            XNamespace adobePdf = "http://ns.adobe.com/pdf/1.3/";
            XNamespace basic = "http://ns.adobe.com/xap/1.0/";

            var customXmp = new XDocument(
                new XElement(XNamespace.Get("adobe:ns:meta/") + "xmpmeta",
                    new XElement(rdf + "RDF",
                        new XElement(rdf + "Description",
                            new XAttribute(rdf + "about", string.Empty),
                            new XAttribute(XNamespace.Xmlns + "pdf", adobePdf),
                            new XAttribute(XNamespace.Xmlns + "xmp", basic),
                            new XAttribute(adobePdf + "Keywords", "stale"),
                            new XAttribute(basic + "CreateDate", "2020-01-01T00:00:00Z")))));

            var builder = new PdfDocumentBuilder
            {
                ArchiveStandard = PdfAStandard.A2B
            };

            builder.AddPage(PageSize.A4);
            builder.DocumentInformation.Keywords = "fresh";
            builder.DocumentInformation.CreationDate = "D:20261230101500+00'00'";
            builder.XmpMetadata = customXmp;

            using var pdf = PdfDocument.Open(builder.Build(), ParsingOptions.LenientParsingOff);

            Assert.True(pdf.TryGetXmpMetadata(out var xmp));
            var xml = xmp.GetXDocument();

            Assert.Equal("fresh", Assert.Single(xml.Descendants(adobePdf + "Keywords")).Value);
            Assert.Equal("2026-12-30T10:15:00+00:00", Assert.Single(xml.Descendants(basic + "CreateDate")).Value);
            Assert.Empty(xml.Descendants(rdf + "Description").Attributes(adobePdf + "Keywords"));
            Assert.Empty(xml.Descendants(rdf + "Description").Attributes(basic + "CreateDate"));
        }

        [Fact]
        public void PdfAXmpMetadataStripsInvalidXmlCharacters()
        {
            var builder = new PdfDocumentBuilder
            {
                ArchiveStandard = PdfAStandard.A2B
            };

            builder.AddPage(PageSize.A4);
            builder.DocumentInformation.Title = "Title\0";
            builder.DocumentInformation.Author = "Jane\u0004 Doe";
            builder.DocumentInformation.Subject = "Sub\u0001ject";
            builder.DocumentInformation.Keywords = "alpha\u0004, beta";

            using var pdf = PdfDocument.Open(builder.Build(), ParsingOptions.LenientParsingOff);

            Assert.True(pdf.TryGetXmpMetadata(out var xmp));
            var xml = xmp.GetXDocument();

            XNamespace dc = "http://purl.org/dc/elements/1.1/";
            XNamespace adobePdf = "http://ns.adobe.com/pdf/1.3/";

            Assert.Equal("Title", Assert.Single(xml.Descendants(dc + "title")).Value.Trim());
            Assert.Equal("Jane Doe", Assert.Single(xml.Descendants(dc + "creator")).Value.Trim());
            Assert.Equal("Subject", Assert.Single(xml.Descendants(dc + "description")).Value.Trim());
            Assert.Equal("alpha, beta", Assert.Single(xml.Descendants(adobePdf + "Keywords")).Value);
        }

        [Fact]
        public void CanAddEmbeddedFile()
        {
            var builder = new PdfDocumentBuilder();
            builder.AddPage(PageSize.A4);

            builder.AddEmbeddedFile("hello.txt", "Hello"u8.ToArray());

            var bytes = builder.Build();

            WriteFile(nameof(CanAddEmbeddedFile), bytes);

            using (var pdf = PdfDocument.Open(bytes, ParsingOptions.LenientParsingOff))
            {
                Assert.True(pdf.Advanced.TryGetEmbeddedFiles(out var files));

                var file = Assert.Single(files);
                Assert.Equal("hello.txt", file.Name);
                Assert.Equal("hello.txt", file.FileSpecification);
                Assert.Equal("Hello"u8.ToArray(), file.Bytes.ToArray());
            }
        }

        [Fact]
        public void EmbeddedFileNamesAreSortedInTheNameTree()
        {
            var builder = new PdfDocumentBuilder();
            builder.AddPage(PageSize.A4);

            foreach (var name in new[] { "b.txt", "請求書.pdf", "a.txt", "a", "Grüße.txt" })
            {
                builder.AddEmbeddedFile(name, "Hello"u8.ToArray());
            }

            var bytes = builder.Build();

            using (var pdf = PdfDocument.Open(bytes, ParsingOptions.LenientParsingOff))
            {
                // Keys are compared byte by byte, and a key written as UTF-16 starts with the byte order mark FE FF.
                Assert.Equal(
                    new[] { "Grüße.txt", "a", "a.txt", "b.txt", "請求書.pdf" },
                    GetEmbeddedFilesNameTree(pdf).Data.Where((_, i) => i % 2 == 0).Select(x => ((StringToken)x).Data));
            }
        }

        [Fact]
        public void EmbeddedFileSpecificationHasTheFileNameAndTheUnicodeFileName()
        {
            var builder = new PdfDocumentBuilder();
            builder.AddPage(PageSize.A4);

            builder.AddEmbeddedFile("Grüße.txt", "Hello"u8.ToArray());

            var bytes = builder.Build();

            using (var pdf = PdfDocument.Open(bytes, ParsingOptions.LenientParsingOff))
            {
                var scanner = pdf.Structure.TokenScanner;
                var fileSpecification = Assert.Single(GetEmbeddedFileSpecifications(pdf));

                Assert.Equal(NameToken.Filespec, fileSpecification.Get<NameToken>(NameToken.Type, scanner));
                Assert.Equal("Grüße.txt", fileSpecification.Get<StringToken>(NameToken.F, scanner).Data);
                Assert.Equal("Grüße.txt", fileSpecification.Get<StringToken>(NameToken.Uf, scanner).Data);

                var embeddedFile = fileSpecification.Get<DictionaryToken>(NameToken.Ef, scanner);
                Assert.Equal(embeddedFile.Data[NameToken.F.Data], embeddedFile.Data[NameToken.Uf.Data]);
            }
        }

        [Fact]
        public void EmbeddedFileStreamHasTheMimeTypeSizeAndChecksum()
        {
            var builder = new PdfDocumentBuilder();
            builder.AddPage(PageSize.A4);

            builder.AddEmbeddedFile("hello.txt", "Hello"u8.ToArray());

            var bytes = builder.Build();

            using (var pdf = PdfDocument.Open(bytes, ParsingOptions.LenientParsingOff))
            {
                var scanner = pdf.Structure.TokenScanner;
                Assert.True(pdf.Advanced.TryGetEmbeddedFiles(out var files));
                var stream = Assert.Single(files).Stream.StreamDictionary;

                Assert.Equal(NameToken.EmbeddedFile, stream.Get<NameToken>(NameToken.Type, scanner));
                Assert.Equal("application/octet-stream", stream.Get<NameToken>(NameToken.Subtype, scanner).Data);
                Assert.Equal(NameToken.FlateDecode, stream.Get<NameToken>(NameToken.Filter, scanner));

                var parameters = stream.Get<DictionaryToken>(NameToken.Params, scanner);
                Assert.Equal(5, parameters.Get<NumericToken>(NameToken.Size, scanner).Int);

                // The MD5 hash of "Hello".
                Assert.Equal(
                    new byte[] { 0x8B, 0x1A, 0x99, 0x53, 0xC4, 0x61, 0x12, 0x96, 0xA8, 0x27, 0xAB, 0xF8, 0xC4, 0x78, 0x04, 0xD7 },
                    parameters.Get<HexToken>(NameToken.CheckSum, scanner).Bytes.ToArray());
            }
        }

        [Fact]
        public void EmbeddedFileFromPartOfAnArrayHasOnlyThoseBytes()
        {
            var bytes = "--Hello--"u8.ToArray();

            AssertEmbeddedFile(bytes.AsMemory(2, 5), "Hello"u8.ToArray());
        }

        [Fact]
        public void EmbeddedFileFromMemoryWithoutAnArrayHasItsBytes()
        {
            var bytes = Enumerable.Range(0, 200_000).Select(x => (byte)(x % 251)).ToArray();

            using (var memory = new MemoryWithoutArray(bytes))
            {
                AssertEmbeddedFile(memory.Memory, bytes);
            }
        }

        [Fact]
        public void EmbeddedFileCanBeEmpty()
        {
            AssertEmbeddedFile(ReadOnlyMemory<byte>.Empty, []);
        }

        [Fact]
        public void EmbeddedFileHasTheMimeTypeAndDescriptionOfTheOptions()
        {
            var builder = new PdfDocumentBuilder();
            builder.AddPage(PageSize.A4);

            builder.AddEmbeddedFile("invoice.xml", "<Invoice/>"u8.ToArray(), new EmbeddedFileOptions
            {
                MimeType = "text/xml",
                Description = "Invoice data"
            });

            var bytes = builder.Build();

            using (var pdf = PdfDocument.Open(bytes, ParsingOptions.LenientParsingOff))
            {
                var scanner = pdf.Structure.TokenScanner;
                var fileSpecification = Assert.Single(GetEmbeddedFileSpecifications(pdf));
                Assert.Equal("Invoice data", fileSpecification.Get<StringToken>(NameToken.Desc, scanner).Data);

                Assert.True(pdf.Advanced.TryGetEmbeddedFiles(out var files));
                var stream = Assert.Single(files).Stream.StreamDictionary;
                Assert.Equal("text/xml", stream.Get<NameToken>(NameToken.Subtype, scanner).Data);
            }
        }

        [Theory]
        [InlineData(60, "D:20261027153000+01'00")]
        [InlineData(330, "D:20261027153000+05'30")]
        [InlineData(-210, "D:20261027153000-03'30")]
        [InlineData(0, "D:20261027153000Z")]
        public void EmbeddedFileHasTheModifiedDateOfTheOptions(int offsetMinutes, string expected)
        {
            var builder = new PdfDocumentBuilder();
            builder.AddPage(PageSize.A4);

            builder.AddEmbeddedFile("hello.txt", "Hello"u8.ToArray(), new EmbeddedFileOptions
            {
                ModifiedDate = new DateTimeOffset(2026, 10, 27, 15, 30, 0, TimeSpan.FromMinutes(offsetMinutes))
            });

            var bytes = builder.Build();

            using (var pdf = PdfDocument.Open(bytes, ParsingOptions.LenientParsingOff))
            {
                var scanner = pdf.Structure.TokenScanner;
                Assert.True(pdf.Advanced.TryGetEmbeddedFiles(out var files));
                var parameters = Assert.Single(files).Stream.StreamDictionary.Get<DictionaryToken>(NameToken.Params, scanner);

                Assert.Equal(expected, parameters.Get<StringToken>(NameToken.ModDate, scanner).Data);
            }
        }

        [Fact]
        public void EmbeddedFileWithoutModifiedDateHasTheTimeItWasAdded()
        {
            var builder = new PdfDocumentBuilder();
            builder.AddPage(PageSize.A4);

            // The date is written to the second.
            var before = DateTimeOffset.Now.AddSeconds(-1);
            builder.AddEmbeddedFile("hello.txt", "Hello"u8.ToArray());
            var after = DateTimeOffset.Now;

            var bytes = builder.Build();

            using (var pdf = PdfDocument.Open(bytes, ParsingOptions.LenientParsingOff))
            {
                var scanner = pdf.Structure.TokenScanner;
                Assert.True(pdf.Advanced.TryGetEmbeddedFiles(out var files));
                var parameters = Assert.Single(files).Stream.StreamDictionary.Get<DictionaryToken>(NameToken.Params, scanner);

                Assert.True(DateFormatHelper.TryParseDateTimeOffset(parameters.Get<StringToken>(NameToken.ModDate, scanner).Data, out var modifiedDate));
                Assert.InRange(modifiedDate, before, after);
            }
        }

        [Theory]
        [InlineData(PdfAStandard.A3B)]
        [InlineData(PdfAStandard.A3A)]
        public void PdfA3DocumentAssociatesEachEmbeddedFileWithTheDocument(PdfAStandard standard)
        {
            var builder = new PdfDocumentBuilder
            {
                ArchiveStandard = standard
            };

            builder.AddPage(PageSize.A4);

            builder.AddEmbeddedFile("invoice.xml", "<Invoice/>"u8.ToArray(), new EmbeddedFileOptions
            {
                MimeType = "text/xml",
                Relationship = AssociatedFileRelationship.Alternative
            });
            builder.AddEmbeddedFile("notes.txt", "Hello"u8.ToArray());

            var bytes = builder.Build();

            WriteFile(nameof(PdfA3DocumentAssociatesEachEmbeddedFileWithTheDocument) + standard, bytes);

            using (var pdf = PdfDocument.Open(bytes, ParsingOptions.LenientParsingOff))
            {
                var scanner = pdf.Structure.TokenScanner;
                var fileSpecifications = GetEmbeddedFileSpecifications(pdf);

                Assert.Equal(
                    new[] { "Alternative", "Unspecified" },
                    fileSpecifications.Select(x => x.Get<NameToken>(NameToken.AfRelationship, scanner).Data));

                var associatedFiles = pdf.Structure.Catalog.CatalogDictionary.Get<ArrayToken>(NameToken.Af, scanner);
                Assert.Equal(
                    fileSpecifications,
                    associatedFiles.Data.Select(x => pdf.Structure.GetObject(((IndirectReferenceToken)x).Data).Data));
            }
        }

        [Fact]
        public void CanGeneratePdfA3DocumentWithEmbeddedInvoice()
        {
            // The steps of the example GenerateDocumentWithEmbeddedFile.
            var builder = new PdfDocumentBuilder
            {
                ArchiveStandard = PdfAStandard.A3B
            };

            var font = builder.AddTrueTypeFont(TrueTypeTestHelper.GetFileBytes("Roboto-Regular.ttf"));
            var page = builder.AddPage(PageSize.A4);
            page.AddText("Invoice 2026-001", 12, new PdfPoint(25, page.PageSize.Top - 50), font);

            var invoice = "<?xml version=\"1.0\" encoding=\"UTF-8\"?><Invoice><ID>2026-001</ID></Invoice>"u8.ToArray();
            builder.AddEmbeddedFile("invoice.xml", invoice, new EmbeddedFileOptions
            {
                MimeType = "text/xml",
                Description = "The invoice as XML",
                ModifiedDate = new DateTimeOffset(2026, 10, 27, 15, 30, 0, TimeSpan.FromHours(1)),
                Relationship = AssociatedFileRelationship.Alternative
            });

            var bytes = builder.Build();

            WriteFile(nameof(CanGeneratePdfA3DocumentWithEmbeddedInvoice), bytes);

            using (var pdf = PdfDocument.Open(bytes, ParsingOptions.LenientParsingOff))
            {
                Assert.Equal("Invoice 2026-001", pdf.GetPage(1).Text);

                Assert.True(pdf.Advanced.TryGetEmbeddedFiles(out var files));
                var file = Assert.Single(files);
                Assert.Equal("invoice.xml", file.Name);
                Assert.Equal(invoice, file.Bytes.ToArray());

                Assert.True(pdf.TryGetXmpMetadata(out var xmp));
                Assert.NotNull(xmp.GetXDocument());
            }
        }

        [Fact]
        public void DocumentThatIsNotPdfA3HasNoAssociatedFileEntries()
        {
            var builder = new PdfDocumentBuilder();
            builder.AddPage(PageSize.A4);

            builder.AddEmbeddedFile("invoice.xml", "<Invoice/>"u8.ToArray(), new EmbeddedFileOptions
            {
                Relationship = AssociatedFileRelationship.Alternative
            });

            var bytes = builder.Build();

            using (var pdf = PdfDocument.Open(bytes, ParsingOptions.LenientParsingOff))
            {
                Assert.False(Assert.Single(GetEmbeddedFileSpecifications(pdf)).ContainsKey(NameToken.AfRelationship));
                Assert.False(pdf.Structure.Catalog.CatalogDictionary.ContainsKey(NameToken.Af));
            }
        }

        [Theory]
        [InlineData(PdfAStandard.A1B)]
        [InlineData(PdfAStandard.A1A)]
        [InlineData(PdfAStandard.A2B)]
        [InlineData(PdfAStandard.A2A)]
        public void EmbeddedFilesAreNotSupportedForPdfA1AndPdfA2(PdfAStandard standard)
        {
            var builder = new PdfDocumentBuilder
            {
                ArchiveStandard = standard
            };

            builder.AddPage(PageSize.A4);
            builder.AddEmbeddedFile("hello.txt", "Hello"u8.ToArray());

            Assert.Throws<NotSupportedException>(() => builder.Build());
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        public void AddEmbeddedFileThrowsForMissingName(string? name)
        {
            var builder = new PdfDocumentBuilder();

            Assert.ThrowsAny<ArgumentException>(() => builder.AddEmbeddedFile(name, "Hello"u8.ToArray()));
        }

        [Fact]
        public void AddEmbeddedFileThrowsForNameThatIsAlreadyUsed()
        {
            var builder = new PdfDocumentBuilder();
            builder.AddEmbeddedFile("hello.txt", "Hello"u8.ToArray());

            Assert.Throws<ArgumentException>(() => builder.AddEmbeddedFile("hello.txt", "Hello again"u8.ToArray()));
        }

        [Theory]
        [InlineData("xml")]
        [InlineData("text/")]
        [InlineData("/xml")]
        [InlineData("text/xml/xml")]
        [InlineData("text/xml; charset=utf-8")]
        public void AddEmbeddedFileThrowsForInvalidMimeType(string mimeType)
        {
            var builder = new PdfDocumentBuilder();

            Assert.Throws<ArgumentException>(() => builder.AddEmbeddedFile("hello.txt", "Hello"u8.ToArray(), new EmbeddedFileOptions
            {
                MimeType = mimeType
            }));
        }

        [Fact]
        public void CanWriteSinglePageWithPng()
        {
            var builder = new PdfDocumentBuilder();
            var page = builder.AddPage(PageSize.A4);

            var font = builder.AddStandard14Font(Standard14Font.Helvetica);

            page.AddText("Piggy", 12, new PdfPoint(25, page.PageSize.Height - 52), font);

            var img = IntegrationHelpers.GetDocumentPath("pdfpig.png", false);

            var expectedBounds = new PdfRectangle(25, page.PageSize.Height - 300, 200, page.PageSize.Height - 200);

            var imageBytes = File.ReadAllBytes(img);

            page.AddPng(imageBytes, expectedBounds);

            var bytes = builder.Build();
            WriteFile(nameof(CanWriteSinglePageWithPng), bytes);

            using (var document = PdfDocument.Open(bytes))
            {
                var page1 = document.GetPage(1);

                Assert.Equal("Piggy", page1.Text);

                var image = Assert.Single(page1.GetImages());

                Assert.NotNull(image);

                Assert.Equal(expectedBounds.BottomLeft, image.BoundingBox.BottomLeft);
                Assert.Equal(expectedBounds.TopRight, image.BoundingBox.TopRight);

                Assert.True(image.TryGetPng(out var png));
                Assert.NotNull(png);

                WriteFile(nameof(CanWriteSinglePageWithPng) + "out", png, "png");
            }
        }

        [Fact]
        public void CanCreateDocumentInformationDictionaryWithNonAsciiCharacters()
        {
            const string littlePig = "маленький поросенок";
            var builder = new PdfDocumentBuilder();
            builder.DocumentInformation.Title = littlePig;
            var page = builder.AddPage(PageSize.A4);
            var font = builder.AddTrueTypeFont(TrueTypeTestHelper.GetFileBytes("Roboto-Regular.ttf"));
            page.AddText(littlePig, 12, new PdfPoint(120, 600), font);

            var file = builder.Build();
            WriteFile(nameof(CanCreateDocumentInformationDictionaryWithNonAsciiCharacters), file);
            using (var document = PdfDocument.Open(file))
            {
                Assert.Equal(littlePig, document.Information.Title);
            }
        }

        [Fact]
        public void CanCreateDocumentWithFilledRectangle()
        {
            var builder = new PdfDocumentBuilder();
            var page = builder.AddPage(PageSize.A4);

            page.SetTextAndFillColor(255, 0, 0);
            page.SetStrokeColor(0, 0, 255);

            page.DrawRectangle(new PdfPoint(20, 100), 200, 100, 1.5, true);

            var file = builder.Build();
            WriteFile(nameof(CanCreateDocumentWithFilledRectangle), file);
        }

        [Fact]
        public void CanGeneratePageWithMultipleStream()
        {
            var builder = new PdfDocumentBuilder();

            var page = builder.AddPage(PageSize.A4);

            var file = TrueTypeTestHelper.GetFileBytes("Andada-Regular.ttf");

            var font = builder.AddTrueTypeFont(file);

            var letters = page.AddText("Hello", 12, new PdfPoint(30, 50), font);

            Assert.NotEmpty(page.CurrentStream.Operations);

            page.NewContentStreamAfter();

            page.AddText("World!", 12, new PdfPoint(50, 50), font);

            Assert.NotEmpty(page.CurrentStream.Operations);


            var b = builder.Build();

            WriteFile(nameof(CanGeneratePageWithMultipleStream), b);

            Assert.NotEmpty(b);

            using (var document = PdfDocument.Open(b))
            {
                var page1 = document.GetPage(1);

                Assert.Equal("HelloWorld!", page1.Text);

                var h = page1.Letters[0];

                Assert.Equal("H", h.Value);
                Assert.Equal("Andada-Regular", h.FontName);
            }
        }

        [Fact]
        public void CanCopyIssue1017()
        {
            using (var document = PdfDocument.Open(IntegrationHelpers.GetDocumentPath("_citUR2jB1_ay56u6vELzk.pdf")))
            {
                using (var pdfWriter = new PdfDocumentBuilder())
                {
                    var page = document.GetPage(1);
                    
                    var newPage = pdfWriter.AddPage(page.Width, page.Height);
                    newPage.CopyFrom(page);
                    
                    var b = pdfWriter.Build();
                    Assert.NotEmpty(b);
                }
            }
        }

        [Fact]
        public void CopyFromKeepsPositionWhenSourceStreamTransformIsSelfCancelling()
        {
            // The pages of this document flip the co-ordinate system with a top level 'cm' and undo the
            // flip with a second top level 'cm' at the end, so no transform is left active. Merging page 2
            // onto page 1 must not move or mirror the copied image. See issue #1163.
            byte[] result;
            PdfRectangle sourceBounds;

            using (var document = PdfDocument.Open(IntegrationHelpers.GetDocumentPath("issue_1163.pdf"), ParsingOptions.LenientParsingOff))
            {
                var source = document.GetPage(2);
                sourceBounds = Assert.Single(source.GetImages()).BoundingBox;

                var builder = new PdfDocumentBuilder();
                builder.AddPage(document, 1).CopyFrom(source);

                result = builder.Build();
            }

            WriteFile(nameof(CopyFromKeepsPositionWhenSourceStreamTransformIsSelfCancelling), result);

            using (var document = PdfDocument.Open(result))
            {
                var images = document.GetPage(1).GetImages().ToList();

                Assert.Equal(2, images.Count);

                var copied = images[1].BoundingBox;

                Assert.Equal(sourceBounds.Left, copied.Left, 4);
                Assert.Equal(sourceBounds.Bottom, copied.Bottom, 4);
                Assert.Equal(sourceBounds.Width, copied.Width, 4);
                Assert.Equal(sourceBounds.Height, copied.Height, 4);
            }
        }

        [Fact]
        public void AddPageDoesNotTransformNewContentWhenCopiedStreamsCancelOut()
        {
            // The page's transform is split over 2 content streams which, taken together, leave no
            // transform active. Content added afterwards must not be transformed.
            byte[] source;
            {
                var builder = new PdfDocumentBuilder();
                var page = builder.AddPage(PageSize.A4);

                page.CurrentStream.Operations.Add(
                    new ModifyCurrentTransformationMatrix([0.75, 0, 0, -0.75, 0, 841.89]));

                page.NewContentStreamAfter();

                page.CurrentStream.Operations.Add(
                    new ModifyCurrentTransformationMatrix([1 / 0.75d, 0, 0, -1 / 0.75d, 0, 841.89 / 0.75d]));

                source = builder.Build();
            }

            byte[] result;
            using (var document = PdfDocument.Open(source))
            {
                var builder = new PdfDocumentBuilder();
                builder.AddPage(document, 1).DrawRectangle(new PdfPoint(100, 200), 50, 25);

                result = builder.Build();
            }

            WriteFile(nameof(AddPageDoesNotTransformNewContentWhenCopiedStreamsCancelOut), result);

            using (var document = PdfDocument.Open(result))
            {
                var path = Assert.Single(document.GetPage(1).Paths);
                var box = path.GetBoundingRectangle();

                Assert.NotNull(box);
                Assert.Equal(100, box.Value.Left, 4);
                Assert.Equal(200, box.Value.Bottom, 4);
                Assert.Equal(50, box.Value.Width, 4);
                Assert.Equal(25, box.Value.Height, 4);
            }
        }

        [Fact]
        public void AddPageDoesNotTransformNewContentWhenSaveRestoreSpansCopiedStreams()
        {
            // The first content stream ends with an opening 'q' which the second one closes, so every
            // transform of the second stream sits inside a save/restore and none is left active.
            // Content added afterwards must not be transformed. See issue #1462.
            byte[] source;
            {
                var builder = new PdfDocumentBuilder();
                var page = builder.AddPage(PageSize.A4);

                page.CurrentStream.Operations.Add(Push.Value);

                page.NewContentStreamAfter();

                page.CurrentStream.Operations.Add(Pop.Value);

                for (var i = 0; i < 200; i++)
                {
                    page.CurrentStream.Operations.Add(Push.Value);
                    page.CurrentStream.Operations.Add(new ModifyCurrentTransformationMatrix([100, 0, 0, 100, 0, 0]));
                    page.CurrentStream.Operations.Add(Push.Value);
                    page.CurrentStream.Operations.Add(new ModifyCurrentTransformationMatrix([0.01, 0, 0, 0.01, 0, 0]));
                    page.CurrentStream.Operations.Add(Pop.Value);
                    page.CurrentStream.Operations.Add(Pop.Value);
                }

                source = builder.Build();
            }

            byte[] result;
            using (var document = PdfDocument.Open(source, ParsingOptions.LenientParsingOff))
            {
                var builder = new PdfDocumentBuilder();
                builder.AddPage(document, 1).DrawRectangle(new PdfPoint(100, 200), 50, 25);

                result = builder.Build();
            }

            WriteFile(nameof(AddPageDoesNotTransformNewContentWhenSaveRestoreSpansCopiedStreams), result);

            using (var document = PdfDocument.Open(result, ParsingOptions.LenientParsingOff))
            {
                var path = Assert.Single(document.GetPage(1).Paths);
                var box = path.GetBoundingRectangle();

                Assert.NotNull(box);
                Assert.Equal(100, box.Value.Left, 4);
                Assert.Equal(200, box.Value.Bottom, 4);
                Assert.Equal(50, box.Value.Width, 4);
                Assert.Equal(25, box.Value.Height, 4);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void DoesNotWriteInverseOfNonInvertibleSourceTransform(bool copyFrom)
        {
            // The transform left active by the source page cannot be inverted, there is no 'cm' able to undo it.
            byte[] source;
            {
                var builder = new PdfDocumentBuilder();
                var page = builder.AddPage(PageSize.A4);

                page.CurrentStream.Operations.Add(new ModifyCurrentTransformationMatrix([0, 0, 0, 0, 0, 0]));

                // CopyFrom only resets the transform of pages having resources.
                page.AddText("Hello", 12, new PdfPoint(30, 50), builder.AddStandard14Font(Standard14Font.Helvetica));

                source = builder.Build();
            }

            byte[] result;
            using (var document = PdfDocument.Open(source, ParsingOptions.LenientParsingOff))
            {
                var builder = new PdfDocumentBuilder();

                var page = copyFrom
                    ? builder.AddPage(PageSize.A4).CopyFrom(document.GetPage(1))
                    : builder.AddPage(document, 1);

                page.DrawRectangle(new PdfPoint(100, 200), 50, 25);

                result = builder.Build();
            }

            WriteFile($"{nameof(DoesNotWriteInverseOfNonInvertibleSourceTransform)}_{copyFrom}", result);

            using (var document = PdfDocument.Open(result, ParsingOptions.LenientParsingOff))
            {
                var transform = Assert.Single(document.GetPage(1).Operations.OfType<ModifyCurrentTransformationMatrix>());

                Assert.Equal([0, 0, 0, 0, 0, 0], transform.Value);
            }
        }

        [Fact]
        public void CanCopyPage()
        {

            byte[] b;
            {
                var builder = new PdfDocumentBuilder();

                var page1 = builder.AddPage(PageSize.A4);

                var file = TrueTypeTestHelper.GetFileBytes("Andada-Regular.ttf");

                var font = builder.AddTrueTypeFont(file);

                page1.AddText("Hello", 12, new PdfPoint(30, 50), font);

                Assert.NotEmpty(page1.CurrentStream.Operations);


                using (var readDocument = PdfDocument.Open(IntegrationHelpers.GetDocumentPath("bold-italic.pdf")))
                {
                    var rpage = readDocument.GetPage(1);

                    var page2 = builder.AddPage(PageSize.A4);
                    page2.CopyFrom(rpage);
                }

                b = builder.Build();
                Assert.NotEmpty(b);
            }

            WriteFile(nameof(CanCopyPage), b);

            using (var document = PdfDocument.Open(b))
            {
                Assert.Equal(2, document.NumberOfPages);

                var page1 = document.GetPage(1);

                Assert.Equal("Hello", page1.Text);

                var page2 = document.GetPage(2);

                Assert.Equal("Lorem ipsum dolor sit amet, consectetur adipiscing elit. ", page2.Text);
            }
        }

        [Fact]
        public void CanAddHelloWorldToSimplePage()
        {
            var path = IntegrationHelpers.GetDocumentPath("Single Page Simple - from open office.pdf");
            var doc = PdfDocument.Open(path);
            var builder = new PdfDocumentBuilder();

            var page = builder.AddPage(doc, 1);

            page.DrawLine(new PdfPoint(30, 520), new PdfPoint(360, 520));
            page.DrawLine(new PdfPoint(360, 520), new PdfPoint(360, 250));

            page.SetStrokeColor(250, 132, 131);
            page.DrawLine(new PdfPoint(25, 70), new PdfPoint(100, 70), 3);
            page.ResetColor();
            page.DrawRectangle(new PdfPoint(30, 200), 250, 100, 0.5);
            page.DrawRectangle(new PdfPoint(30, 100), 250, 100, 0.5);

            var file = TrueTypeTestHelper.GetFileBytes("Andada-Regular.ttf");

            var font = builder.AddTrueTypeFont(file);

            var letters = page.AddText("Hello World!", 12, new PdfPoint(30, 50), font);

            Assert.NotEmpty(page.CurrentStream.Operations);

            var b = builder.Build();

            WriteFile(nameof(CanAddHelloWorldToSimplePage), b);

            Assert.NotEmpty(b);

            using (var document = PdfDocument.Open(b))
            {
                var page1 = document.GetPage(1);

                Assert.Equal("I am a simple pdf.Hello World!", page1.Text);

                var h = page1.Letters[18];

                Assert.Equal("H", h.Value);
                Assert.Equal("Andada-Regular", h.FontName);

                var comparer = new DoubleComparer(0.01);
                var pointComparer = new PointComparer(comparer);

                for (int i = 0; i < letters.Count; i++)
                {
                    var readerLetter = page1.Letters[i + 18];
                    var writerLetter = letters[i];

                    Assert.Equal(readerLetter.Value, writerLetter.Value);
                    Assert.Equal(readerLetter.Location, writerLetter.Location, pointComparer);
                    Assert.Equal(readerLetter.FontSize, writerLetter.FontSize, comparer);
                    Assert.Equal(readerLetter.BoundingBox.Width, writerLetter.BoundingBox.Width, comparer);
                    Assert.Equal(readerLetter.BoundingBox.Height, writerLetter.BoundingBox.Height, comparer);
                    Assert.Equal(readerLetter.BoundingBox.BottomLeft, writerLetter.BoundingBox.BottomLeft, pointComparer);
                }
            }
        }

        [Fact]
        public void CanMerge2SimpleDocumentsReversed_Builder()
        {
            var one = IntegrationHelpers.GetDocumentPath("Single Page Simple - from open office.pdf");
            var two = IntegrationHelpers.GetDocumentPath("Single Page Simple - from inkscape.pdf");


            using (var docOne = PdfDocument.Open(one))
            using (var docTwo = PdfDocument.Open(two))
            {
                var builder = new PdfDocumentBuilder();
                builder.AddPage(docOne, 1);
                builder.AddPage(docTwo, 1);
                var result = builder.Build();
                PdfMergerTests.CanMerge2SimpleDocumentsAssertions(new MemoryStream(result), "I am a simple pdf.", "Write something inInkscape", false);
            }
        }

        [Fact]
        public void CanMerge2SimpleDocuments_Builder()
        {
            var one = IntegrationHelpers.GetDocumentPath("Single Page Simple - from inkscape.pdf");
            var two = IntegrationHelpers.GetDocumentPath("Single Page Simple - from open office.pdf");

            using (var docOne = PdfDocument.Open(one))
            using (var docTwo = PdfDocument.Open(two))
            using (var builder = new PdfDocumentBuilder())
            {

                builder.AddPage(docOne, 1);
                builder.AddPage(docTwo, 1);
                var result = builder.Build();
                PdfMergerTests.CanMerge2SimpleDocumentsAssertions(new MemoryStream(result), "Write something inInkscape", "I am a simple pdf.", false);
            }


        }

        [Fact]
        public void CanDedupObjectsFromSameDoc_Builder()
        {
            var one = IntegrationHelpers.GetDocumentPath("Multiple Page - from Mortality Statistics.pdf");

            using (var doc = PdfDocument.Open(one))
            {
                var builder = new PdfDocumentBuilder();
                builder.AddPage(doc, 1);
                builder.AddPage(doc, 1);

                var result = builder.Build();

                using (var document = PdfDocument.Open(result, ParsingOptions.LenientParsingOff))
                {
                    Assert.Equal(2, document.NumberOfPages);
                    Assert.True(document.Structure.CrossReferenceTable.ObjectOffsets.Count <= 29,
                     "Expected object count to be lower than 30"); // 45 objects with duplicates, 29 with correct re-use
                }
            }
        }

        [Fact]
        public void CanDedupObjectsFromDifferentDoc_HashBuilder()
        {
            var one = IntegrationHelpers.GetDocumentPath("Multiple Page - from Mortality Statistics.pdf");
            using (var doc = PdfDocument.Open(one))
            using (var doc2 = PdfDocument.Open(one))
            using (var builder = new PdfDocumentBuilder(new MemoryStream(), true, PdfWriterType.ObjectInMemoryDedup))
            {
                builder.AddPage(doc, 1);
                builder.AddPage(doc2, 1);

                var result = builder.Build();

                using (var document = PdfDocument.Open(result, ParsingOptions.LenientParsingOff))
                {
                    Assert.Equal(2, document.NumberOfPages);
                    Assert.True(document.Structure.CrossReferenceTable.ObjectOffsets.Count <= 29,
                       "Expected object count to be lower than 30"); // 45 objects with duplicates, 29 with correct re-use
                }
            }
        }

        [Fact]
        public void CanCreatePageTree()
        {
            var count = 25 * 25 * 25 + 1;
            using (var builder = new PdfDocumentBuilder())
            {
                for (var i = 0; i < count; i++)
                {
                    builder.AddPage(PageSize.A4);
                }
                var result = builder.Build();
                WriteFile(nameof(CanCreatePageTree), result);

                using (var document = PdfDocument.Open(result, ParsingOptions.LenientParsingOff))
                {
                    Assert.Equal(count, document.NumberOfPages);
                }
            }
        }

        [Fact]
        public void CanWriteEmptyContentStream()
        {
            using (var builder = new PdfDocumentBuilder())
            {
                builder.AddPage(PageSize.A4);
                var result = builder.Build();
                using (var document = PdfDocument.Open(result, ParsingOptions.LenientParsingOff))
                {
                    Assert.Equal(1, document.NumberOfPages);
                    var pg = document.GetPage(1);
                    // single empty page should result in single content stream
                    Assert.NotNull(pg.Dictionary.Data[NameToken.Contents] as IndirectReferenceToken);
                }
            }
        }

        [Fact]
        public void CanWriteSingleContentStream()
        {
            using (var builder = new PdfDocumentBuilder())
            {
                var pb = builder.AddPage(PageSize.A4);
                pb.DrawLine(new PdfPoint(1, 1), new PdfPoint(2, 2));
                var result = builder.Build();
                using (var document = PdfDocument.Open(result, ParsingOptions.LenientParsingOff))
                {
                    Assert.Equal(1, document.NumberOfPages);
                    var pg = document.GetPage(1);
                    // single empty page should result in single content stream
                    Assert.NotNull(pg.Dictionary.Data[NameToken.Contents] as IndirectReferenceToken);
                }
            }
        }

        [Fact]
        public void CanWriteAndIgnoreEmptyContentStream()
        {
            using (var builder = new PdfDocumentBuilder())
            {
                var pb = builder.AddPage(PageSize.A4);
                pb.DrawLine(new PdfPoint(1, 1), new PdfPoint(2, 2));
                pb.NewContentStreamAfter();
                var result = builder.Build();
                using (var document = PdfDocument.Open(result, ParsingOptions.LenientParsingOff))
                {
                    Assert.Equal(1, document.NumberOfPages);
                    var pg = document.GetPage(1);
                    // empty stream should be ignored and resulting single stream should be written
                    Assert.NotNull(pg.Dictionary.Data[NameToken.Contents] as IndirectReferenceToken);
                }
            }
        }

        [Fact]
        public void CanWriteMultipleContentStream()
        {
            using (var builder = new PdfDocumentBuilder())
            {
                var pb = builder.AddPage(PageSize.A4);
                pb.DrawLine(new PdfPoint(1, 1), new PdfPoint(2, 2));
                pb.NewContentStreamAfter();
                pb.DrawLine(new PdfPoint(1, 1), new PdfPoint(2, 2));
                var result = builder.Build();
                using (var document = PdfDocument.Open(result, ParsingOptions.LenientParsingOff))
                {
                    Assert.Equal(1, document.NumberOfPages);
                    var pg = document.GetPage(1);
                    // multiple streams should be written to array
                    var streams = pg.Dictionary.Data[NameToken.Contents] as ArrayToken;
                    Assert.NotNull(streams);
                    Assert.Equal(2, streams.Length);
                }
            }
        }

        [InlineData("Single Page Simple - from google drive.pdf")]
        [InlineData("Old Gutnish Internet Explorer.pdf")]
        [InlineData("68-1990-01_A.pdf")]
        [InlineData("Multiple Page - from Mortality Statistics.pdf")]
        [Theory]
        public void CopiedPagesResultInSameData(string name)
        {
            var docPath = IntegrationHelpers.GetDocumentPath(name);

            using (var doc = PdfDocument.Open(docPath, ParsingOptions.LenientParsingOff))
            using (var builder = new PdfDocumentBuilder())
            {
                var count1 = GetCounts(doc);

                for (var i = 1; i <= doc.NumberOfPages; i++)
                {
                    builder.AddPage(doc, i);
                }
                var result = builder.Build();
                WriteFile(nameof(CopiedPagesResultInSameData) + "_" + name, result);

                using (var doc2 = PdfDocument.Open(result, ParsingOptions.LenientParsingOff))
                {
                    var count2 = GetCounts(doc2);
                    Assert.Equal(count1.Item1, count2.Item1);
                    Assert.Equal(count1.Item2, count2.Item2);
                }
            }

            (int, double) GetCounts(PdfDocument toCount)
            {
                int letters = 0;
                double location = 0;
                foreach (var page in toCount.GetPages())
                {
                    foreach (var letter in page.Letters)
                    {
                        unchecked { letters += 1; }
                        unchecked
                        {
                            location += letter.Location.X;
                            location += letter.Location.Y;
                            location += letter.FontDetails.Name.Length;
                        }
                    }
                }

                return (letters, location);
            }
        }

        [Fact]
        public void CanUseCustomTokenWriter()
        {
            var docPath = IntegrationHelpers.GetDocumentPath("68-1990-01_A.pdf");
            var tw = new TestTokenWriter();

            using (var doc = PdfDocument.Open(docPath))
            using (var ms = new MemoryStream())
            using (var builder = new PdfDocumentBuilder(ms, tokenWriter: tw))
            {
                for (var i = 1; i <= doc.NumberOfPages; i++)
                {
                    builder.AddPage(doc, i);
                }

                builder.Build();
            }

            Assert.Equal(0, tw.Objects); // No objects in sample file
            Assert.True(tw.Tokens > 1000); // Roughly 1065
            Assert.True(tw.WroteCrossReferenceTable);
        }

        [Fact]
        public void CanCopyInLineImage()
        {
            var docPath = IntegrationHelpers.GetDocumentPath("ssm2163.pdf");

            using (var docOrig = PdfDocument.Open(docPath))
            {

                // Copy original document with inline images into pdf bytes for opening and checking.
                PdfDocumentBuilder pdfBuilder = new PdfDocumentBuilder();
                var numberOfPages = docOrig.NumberOfPages;
                for (int pageNumber = 1; pageNumber <= numberOfPages; pageNumber++)
                {
                    var sourcePage = docOrig.GetPage(pageNumber);
                    pdfBuilder.AddPage(sourcePage.Width, sourcePage.Height).CopyFrom(sourcePage);
                }
                var pdfBytes = pdfBuilder.Build();


                using (var docCopy = PdfDocument.Open(pdfBytes))
                {
                    var pageNum = 7;
                    var origPage = docOrig.GetPage(pageNum);
                    var copyPage = docCopy.GetPage(pageNum);

                    var opsOrig = origPage.Operations.Where(v => v.Operator == BeginInlineImageData.Symbol).Select(v => (BeginInlineImageData)v).ToArray();
                    var opCopy = copyPage.Operations.Where(v => v.Operator == BeginInlineImageData.Symbol).Select(v => (BeginInlineImageData)v).ToArray();

                    var dictOrig = opCopy.Select(v => v.Dictionary).ToArray();
                    var dictCopy = opCopy.Select(v => v.Dictionary).ToArray();

                    var exampleCopiedDictionary = dictCopy.FirstOrDefault();

                    Assert.NotNull(exampleCopiedDictionary);
                    Assert.True(exampleCopiedDictionary.Count > 0);
                }
            }
        }

        [Fact]
        public void CanCreateDocumentWithOutline()
        {
            var builder = new PdfDocumentBuilder();
            builder.Bookmarks = new Bookmarks(new BookmarkNode[]
            {
                new DocumentBookmarkNode(
                    "1", 0, new ExplicitDestination(1, ExplicitDestinationType.XyzCoordinates, ExplicitDestinationCoordinates.Empty),
                    new[]
                    {
                        new DocumentBookmarkNode("1.1", 0, new ExplicitDestination(2, ExplicitDestinationType.FitPage, ExplicitDestinationCoordinates.Empty), Array.Empty<BookmarkNode>()),
                    }),
                new DocumentBookmarkNode(
                    "2", 0, new ExplicitDestination(3, ExplicitDestinationType.FitRectangle, ExplicitDestinationCoordinates.Empty),
                    new[]
                    {
                        new DocumentBookmarkNode("2.1", 0, new ExplicitDestination(4, ExplicitDestinationType.FitBoundingBox, ExplicitDestinationCoordinates.Empty), Array.Empty<BookmarkNode>()),
                        new DocumentBookmarkNode("2.2", 0, new ExplicitDestination(5, ExplicitDestinationType.FitBoundingBoxHorizontally, ExplicitDestinationCoordinates.Empty), Array.Empty<BookmarkNode>()),
                        new DocumentBookmarkNode("2.3", 0, new ExplicitDestination(6, ExplicitDestinationType.FitBoundingBoxVertically, ExplicitDestinationCoordinates.Empty), Array.Empty<BookmarkNode>()),
                        new DocumentBookmarkNode("2.4", 0, new ExplicitDestination(7, ExplicitDestinationType.FitHorizontally, ExplicitDestinationCoordinates.Empty), Array.Empty<BookmarkNode>()),
                        new DocumentBookmarkNode("2.5", 0, new ExplicitDestination(8, ExplicitDestinationType.FitVertically, ExplicitDestinationCoordinates.Empty), Array.Empty<BookmarkNode>()),
                    }),
                new UriBookmarkNode("3", 0, "https://github.com", Array.Empty<BookmarkNode>()),
            });

            var font = builder.AddStandard14Font(Standard14Font.Helvetica);

            foreach (var node in builder.Bookmarks.GetNodes())
            {
                builder.AddPage(PageSize.A4).AddText(node.Title, 12, new PdfPoint(25, 800), font);
            }

            var file = builder.Build();
            WriteFile(nameof(CanCreateDocumentWithOutline), file);
            using (var document = PdfDocument.Open(file))
            {
                Assert.True(document.TryGetBookmarks(out var bookmarks));

                Assert.Equal(
                    new[] { "1", "1.1", "2", "2.1", "2.2", "2.3", "2.4", "2.5", "3" },
                    bookmarks.GetNodes().Select(node => node.Title));

                Assert.Equal(
                    new[] { 0, 1, 0, 1, 1, 1, 1, 1, 0 },
                    bookmarks.GetNodes().Select(node => node.Level));

                Assert.Equal(
                    new[] { false, true, false, true, true, true, true, true, true },
                    bookmarks.GetNodes().Select(node => node.IsLeaf));

                Assert.Equal(
                    new[] { "https://github.com" },
                    bookmarks.GetNodes().OfType<UriBookmarkNode>().Select(node => node.Uri));

                Assert.Equal(
                    new byte[] 
                    {
                        (byte)ExplicitDestinationType.XyzCoordinates,
                        (byte)ExplicitDestinationType.FitPage,
                        (byte)ExplicitDestinationType.FitRectangle,
                        (byte)ExplicitDestinationType.FitBoundingBox,
                        (byte)ExplicitDestinationType.FitBoundingBoxHorizontally,
                        (byte)ExplicitDestinationType.FitBoundingBoxVertically,
                        (byte)ExplicitDestinationType.FitHorizontally,
                        (byte)ExplicitDestinationType.FitVertically,
                    },
                    bookmarks.GetNodes().OfType<DocumentBookmarkNode>().Select(node => (byte)node.Destination.Type));
            }
        }

        [Fact]
        public void CanAddLinkToPage()
        {
            var builder = new PdfDocumentBuilder();
            var page = builder.AddPage(PageSize.A4);
            var font = builder.AddStandard14Font(Standard14Font.Helvetica);

            var linkArea = new PdfRectangle(25, 690, 200, 720);
            page.AddLink("https://github.com", linkArea);

            var bytes = builder.Build();
            WriteFile(nameof(CanAddLinkToPage), bytes);

            using (var document = PdfDocument.Open(bytes))
            {
                Assert.Equal(1, document.NumberOfPages);
                var page1 = document.GetPage(1);

                var annotations = page1.GetAnnotations().ToList();
                Assert.Single(annotations);

                var linkAnnotation = annotations[0];
                Assert.Equal(Annotations.AnnotationType.Link, linkAnnotation.Type);
                Assert.Equal(linkArea, linkAnnotation.Rectangle);

                // Verify the URI link target
                Assert.NotNull(linkAnnotation.Action);
                var uriAction = Assert.IsType<UriAction>(linkAnnotation.Action);
                Assert.Equal("https://github.com", uriAction.Uri);
            }
        }

        [Fact]
        public void CanAddAndModifyPageWithArrayReference()
        {
            using var builder = new PdfDocumentBuilder();
            using (var document = PdfDocument.Open(IntegrationHelpers.GetDocumentPath("GHOSTSCRIPT-697507-0.pdf")))
            {
                var pageBuilder = builder.AddPage(document, 1);
                pageBuilder.NewContentStreamAfter();
                pageBuilder.SetStrokeColor(0, 0, 0);
            }
            var bytes = builder.Build();

            using (var document = PdfDocument.Open(bytes))
            {
                Assert.NotNull(document.GetPage(1).Content);
            }
        }

        [Fact]
        public void CanAddInternalLinkToPage()
        {
            var builder = new PdfDocumentBuilder();
            var font = builder.AddStandard14Font(Standard14Font.Helvetica);

            var page1 = builder.AddPage(PageSize.A4);
            var page2 = builder.AddPage(PageSize.A4);

            var linkArea = new PdfRectangle(25, 690, 200, 720);
            var coordinates = new ExplicitDestinationCoordinates(25, 750);
            var destination = new ExplicitDestination(1, ExplicitDestinationType.XyzCoordinates, coordinates);
            page2.AddLink(destination, linkArea);

            var bytes = builder.Build();
            WriteFile(nameof(CanAddInternalLinkToPage), bytes);

            using (var document = PdfDocument.Open(bytes))
            {
                Assert.Equal(2, document.NumberOfPages);

                var page2Doc = document.GetPage(2);

                var annotations = page2Doc.GetAnnotations().ToList();
                Assert.Single(annotations);

                var linkAnnotation = annotations[0];
                Assert.Equal(Annotations.AnnotationType.Link, linkAnnotation.Type);
                Assert.Equal(linkArea, linkAnnotation.Rectangle);

                // Verify the link destination
                Assert.NotNull(linkAnnotation.Action);
                var goToAction = Assert.IsType<GoToAction>(linkAnnotation.Action);
                Assert.Equal(1, goToAction.Destination.PageNumber);
                Assert.Equal(ExplicitDestinationType.XyzCoordinates, goToAction.Destination.Type);
                Assert.Equal(25, goToAction.Destination.Coordinates.Left);
                Assert.Equal(750, goToAction.Destination.Coordinates.Top);
            }
        }

        private static ArrayToken GetEmbeddedFilesNameTree(PdfDocument document)
        {
            var scanner = document.Structure.TokenScanner;
            return document.Structure.Catalog.CatalogDictionary
                .Get<DictionaryToken>(NameToken.Names, scanner)
                .Get<DictionaryToken>(NameToken.EmbeddedFiles, scanner)
                .Get<ArrayToken>(NameToken.Names, scanner);
        }

        private static DictionaryToken[] GetEmbeddedFileSpecifications(PdfDocument document)
        {
            return GetEmbeddedFilesNameTree(document).Data
                .Where((_, i) => i % 2 == 1)
                .Select(x => (DictionaryToken)document.Structure.GetObject(((IndirectReferenceToken)x).Data).Data)
                .ToArray();
        }

        private static void AssertEmbeddedFile(ReadOnlyMemory<byte> bytes, byte[] expected)
        {
            var builder = new PdfDocumentBuilder();
            builder.AddPage(PageSize.A4);

            builder.AddEmbeddedFile("file.txt", bytes);

            using (var pdf = PdfDocument.Open(builder.Build(), ParsingOptions.LenientParsingOff))
            {
                var scanner = pdf.Structure.TokenScanner;
                Assert.True(pdf.Advanced.TryGetEmbeddedFiles(out var files));
                var file = Assert.Single(files);

                Assert.Equal(expected, file.Bytes.ToArray());

                var parameters = file.Stream.StreamDictionary.Get<DictionaryToken>(NameToken.Params, scanner);
                Assert.Equal(expected.Length, parameters.Get<NumericToken>(NameToken.Size, scanner).Int);
                using (var md5 = System.Security.Cryptography.MD5.Create())
                {
                    Assert.Equal(md5.ComputeHash(expected), parameters.Get<HexToken>(NameToken.CheckSum, scanner).Bytes.ToArray());
                }
            }
        }

        private static void WriteFile(string name, byte[] bytes, string extension = "pdf")
        {
            try
            {
                if (!Directory.Exists("Builder"))
                {
                    Directory.CreateDirectory("Builder");
                }

                var output = Path.Combine("Builder", $"{name}.{extension}");

                File.WriteAllBytes(output, bytes);
            }
            catch
            {
                // ignored.
            }
        }
    }

    public class TestTokenWriter : ITokenWriter
    {
        public int Tokens { get; private set; }
        public int Objects { get; private set; }
        public bool WroteCrossReferenceTable { get; private set; }
        public bool WritingPageContents { get; set; }

        public void WriteToken(IToken token, Stream outputStream)
        {
            Tokens++;
        }

        public void WriteObject(long objectNumber, int generation, byte[] data, Stream outputStream)
        {
            Objects++;
        }

        public void WriteCrossReferenceTable(
            IReadOnlyDictionary<IndirectReference, long> objectOffsets,
            IndirectReference catalogToken,
            Stream outputStream,
            IndirectReference? documentInformationReference,
            long? prevTableLocation)
        {
            WroteCrossReferenceTable = true;
        }
    }
}
