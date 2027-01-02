namespace UglyToad.PdfPig.Tests.Integration
{
    using Logging;
    using static IntegrationHelpers;

    public class FontNameInWarningTests
    {
        [Theory]
        [InlineData(127, "")]
        [InlineData(128, "...")]
        [InlineData(10_000, "...")]
        public void ShortensTheNameOfAFontWithoutUnicodeValues(int length, string end)
        {
            var log = new WarningLog();
            var pdf = BuildPage("<0101> Tj",
                $"<< /Type /Font /Subtype /Type1 /BaseFont /{new string('F', length)} /FirstChar 1 /LastChar 1 /Widths [500] /FontDescriptor 6 0 R /Encoding << /Differences [1 /zz] >> >>");

            using var document = PdfDocument.Open(pdf, new ParsingOptions { Logger = log });

            Assert.Equal(2, document.GetPage(1).Letters.Count);

            var message = $"We could not find the corresponding character with code 1 in font /{new string('F', 127)}{end}.";
            Assert.Equal([message, message], log.Warnings);
        }

        [Theory]
        [InlineData("(a) Tj")]
        [InlineData("[(a)] TJ")]
        public void ShortensTheNameOfAMissingFont(string operation)
        {
            var log = new WarningLog();
            var pdf = BuildPage($"/{new string('F', 128)} 12 Tf {operation} /Missing 12 Tf {operation}", "<< >>");

            using var document = PdfDocument.Open(pdf, new ParsingOptions { Logger = log, SkipMissingFonts = true });

            Assert.Empty(document.GetPage(1).Letters);

            Assert.Equal(2, log.Warnings.Count);
            Assert.StartsWith($"Skipping a missing font with name /{new string('F', 127)}... since", log.Warnings[0]);
            Assert.StartsWith("Skipping a missing font with name /Missing since", log.Warnings[1]);
        }

        private static byte[] BuildPage(string text, string font)
        {
            var content = $"BT /F1 12 Tf {text} ET";

            return BuildPdf(
                "<< /Type /Catalog /Pages 2 0 R >>",
                "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
                "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /Resources << /Font << /F1 5 0 R >> >> /Contents 4 0 R >>",
                $"<< /Length {content.Length} >>\nstream\n{content}\nendstream",
                font,
                "<< /Type /FontDescriptor /FontName /F /Flags 32 /FontBBox [0 0 1000 1000] /ItalicAngle 0 /Ascent 800 /Descent -200 /CapHeight 700 /StemV 80 >>");
        }

        private sealed class WarningLog : ILog
        {
            public List<string> Warnings { get; } = [];

            public void Warn(string message) => Warnings.Add(message);

            public void Debug(string message)
            {
            }

            public void Debug(string message, Exception ex)
            {
            }

            public void Error(string message)
            {
            }

            public void Error(string message, Exception ex)
            {
            }
        }
    }
}
