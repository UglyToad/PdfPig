namespace UglyToad.PdfPig.Tests.Integration
{
    using System.Text;
    using System.Xml;
    using System.Xml.Linq;
    using UglyToad.PdfPig.Content;
    using UglyToad.PdfPig.Core;
    using UglyToad.PdfPig.DocumentLayoutAnalysis.Export;
    using UglyToad.PdfPig.DocumentLayoutAnalysis.PageSegmenter;
    using UglyToad.PdfPig.Fonts.Standard14Fonts;
    using UglyToad.PdfPig.Tests.Fonts.TrueType;
    using UglyToad.PdfPig.Util;
    using UglyToad.PdfPig.Writer;

    public class HOcrTextExporterTests
    {
        [Theory]
        [InlineData(InvalidCharStrategy.DoNotCheck)]
        [InlineData(InvalidCharStrategy.Remove)]
        [InlineData(InvalidCharStrategy.ConvertToHexadecimal)]
        public void EscapesMarkupInWords(InvalidCharStrategy strategy)
        {
            var exporter = new HOcrTextExporter(
                DefaultWordExtractor.Instance,
                RecursiveXYCut.Instance,
                invalidCharacterStrategy: strategy);

            using (var document = PdfDocument.Open(CreateDocument("R&D a<b c>d &amp; don't")))
            {
                var words = GetWords(exporter.Get(document.GetPage(1)));

                Assert.Equal(new[] { "R&D", "a<b", "c>d", "&amp;", "don't" }, words);
            }
        }

        [Fact]
        public void EscapesMarkupInImageName()
        {
            var exporter = new HOcrTextExporter(
                DefaultWordExtractor.Instance,
                RecursiveXYCut.Instance);

            using (var document = PdfDocument.Open(CreateDocument("text")))
            {
                var hocr = Parse(exporter.Get(document.GetPage(1), imageName: "Q&A <John's>.png"));

                var page = hocr.Descendants().Single(x => (string)x.Attribute("class") == "ocr_page");
                Assert.StartsWith("image \"Q&A <John's>.png\"; bbox 0 0 ", (string)page.Attribute("title"));
            }
        }

        [Fact]
        public void EscapesMarkupInFontName()
        {
            var exporter = new HOcrTextExporter(
                DefaultWordExtractor.Instance,
                RecursiveXYCut.Instance);

            byte[] bytes;
            using (var builder = new PdfDocumentBuilder())
            {
                var font = builder.AddTrueTypeFont(TrueTypeTestHelper.GetFileBytes("Roboto-Regular.ttf"));
                builder.AddPage(PageSize.A4).AddText("text", 12, new PdfPoint(25, 700), font);
                bytes = builder.Build();
            }

            // Keep the length so the offsets in the file stay valid
            var pdf = OtherEncodings.BytesAsLatin1String(bytes).Replace("/Roboto-Regular", "/R#26'o-Regular");

            using (var document = PdfDocument.Open(OtherEncodings.StringAsLatin1Bytes(pdf)))
            {
                var hocr = Parse(exporter.Get(document.GetPage(1)));

                var word = hocr.Descendants().Single(x => (string)x.Attribute("class") == "ocrx_word");
                Assert.Contains("; x_font R&'o-Regular", (string)word.Attribute("title"));
            }
        }

        private static byte[] CreateDocument(string text)
        {
            using (var builder = new PdfDocumentBuilder())
            {
                var font = builder.AddStandard14Font(Standard14Font.Helvetica);
                builder.AddPage(PageSize.A4).AddText(text, 12, new PdfPoint(25, 700), font);
                return builder.Build();
            }
        }

        private static string[] GetWords(string hocr)
        {
            return Parse(hocr)
                .Descendants()
                .Where(x => (string)x.Attribute("class") == "ocrx_word")
                .Select(x => x.Value)
                .ToArray();
        }

        private static XDocument Parse(string hocr)
        {
            var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore };
            using (var reader = XmlReader.Create(new StringReader(hocr), settings))
            {
                return XDocument.Load(reader);
            }
        }

        [Fact]
        public void Issue655NoCheckStrategy()
        {
            var hex_0x0006 = IntegrationHelpers.GetDocumentPath("hex_0x0006.pdf");

            var pageXmlTextExporter = new HOcrTextExporter(
                DefaultWordExtractor.Instance,
                RecursiveXYCut.Instance);

            Assert.Equal(InvalidCharStrategy.DoNotCheck, pageXmlTextExporter.InvalidCharStrategy);

            using (var document = PdfDocument.Open(hex_0x0006))
            {
                var page = document.GetPage(1);

                // Convert page to text
                string xml = pageXmlTextExporter.Get(page, useHocrjs: true);

                // Save text to an xml file
                File.WriteAllText("issue655.nocheck.hocr.html", xml);

                string rawText = File.ReadAllText("issue655.nocheck.hocr.html");
                Assert.Contains("1\u00062345\u0006678\u0006ABC", rawText);
            }
        }

        [Fact]
        public void Issue655RemoveStrategy()
        {
            var hex_0x0006 = IntegrationHelpers.GetDocumentPath("hex_0x0006.pdf");

            var pageXmlTextExporter = new HOcrTextExporter(
                DefaultWordExtractor.Instance,
                RecursiveXYCut.Instance,
                invalidCharacterStrategy: InvalidCharStrategy.Remove);

            Assert.Equal(InvalidCharStrategy.Remove, pageXmlTextExporter.InvalidCharStrategy);

            using (var document = PdfDocument.Open(hex_0x0006))
            {
                var page = document.GetPage(1);

                // Convert page to text
                string xml = pageXmlTextExporter.Get(page, useHocrjs: true);

                // Save text to an xml file
                File.WriteAllText("issue655.remove.hocr.html", xml);

                string rawText = File.ReadAllText("issue655.remove.hocr.html");
                Assert.Contains("12345678ABC", rawText);
            }
        }

        [Fact]
        public void Issue655ConvertToHexadecimalStrategy()
        {
            var hex_0x0006 = IntegrationHelpers.GetDocumentPath("hex_0x0006.pdf");

            var pageXmlTextExporter = new HOcrTextExporter(
                DefaultWordExtractor.Instance,
                RecursiveXYCut.Instance,
                invalidCharacterStrategy: InvalidCharStrategy.ConvertToHexadecimal);

            Assert.Equal(InvalidCharStrategy.ConvertToHexadecimal, pageXmlTextExporter.InvalidCharStrategy);

            using (var document = PdfDocument.Open(hex_0x0006))
            {
                var page = document.GetPage(1);

                // Convert page to text
                string xml = pageXmlTextExporter.Get(page, useHocrjs: true);

                // Save text to an xml file
                File.WriteAllText("issue655.hex.hocr.html", xml);

                string rawText = File.ReadAllText("issue655.hex.hocr.html");
                Assert.Contains("10x0623450x066780x06ABC", rawText);
            }
        }

        [Fact]
        public void Issue655CustomStrategy()
        {
            var hex_0x0006 = IntegrationHelpers.GetDocumentPath("hex_0x0006.pdf");

            var pageXmlTextExporter = new HOcrTextExporter(
                DefaultWordExtractor.Instance,
                RecursiveXYCut.Instance, 1.0, "\t",
                new Func<string, string>(s =>
                {
                    // Adapted from https://stackoverflow.com/a/17735649
                    if (string.IsNullOrEmpty(s))
                    {
                        return s;
                    }

                    int length = s.Length;
                    StringBuilder stringBuilder = new StringBuilder(length);
                    for (int i = 0; i < length; ++i)
                    {
                        if (XmlConvert.IsXmlChar(s[i]))
                        {
                            stringBuilder.Append(s[i]);
                        }
                        else
                        {
                            stringBuilder.Append("!?");
                        }
                    }

                    return stringBuilder.ToString();
                }));

            Assert.Equal(InvalidCharStrategy.Custom, pageXmlTextExporter.InvalidCharStrategy);

            using (var document = PdfDocument.Open(hex_0x0006))
            {
                var page = document.GetPage(1);

                // Convert page to text
                string xml = pageXmlTextExporter.Get(page, useHocrjs: true);

                // Save text to an xml file
                File.WriteAllText("issue655.custom.hocr.html", xml);

                string rawText = File.ReadAllText("issue655.custom.hocr.html");
                Assert.Contains("1!?2345!?678!?ABC", rawText);
            }
        }
    }
}
