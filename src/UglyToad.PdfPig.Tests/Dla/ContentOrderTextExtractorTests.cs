namespace UglyToad.PdfPig.Tests.Dla
{
    using UglyToad.PdfPig.Content;
    using UglyToad.PdfPig.Core;
    using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;
    using UglyToad.PdfPig.Fonts.Standard14Fonts;
    using UglyToad.PdfPig.Tests.Integration;
    using UglyToad.PdfPig.Writer;

    public class ContentOrderTextExtractorTests
    {
        private const double FontSize = 10;

        [Fact]
        public void TightWordSpacesAreSpaces()
        {
            // TeX shrinks the spaces of a justified line down to about 17% of the font size, and doesn't draw
            // a space glyph, e.g. 'Wheretheprojectionsareparametermatrices' in arXiv 1706.03762.
            var text = GetText((page, font) => AddWords(page, font, ["Where", "the", "projections", "are"], wordGap: 0.17 * FontSize));

            Assert.Equal("Where the projections are", text);
        }

        [Fact]
        public void NormalWordSpacesAreSpaces()
        {
            var text = GetText((page, font) => AddWords(page, font, ["Where", "the", "projections", "are"], wordGap: 0.25 * FontSize));

            Assert.Equal("Where the projections are", text);
        }

        [Fact]
        public void SmallGapsInsideWordsAreNotSpaces()
        {
            var text = GetText((page, font) => AddLetterSpaced(page, font, ["kerning"], letterGap: 0.1 * FontSize, wordGap: 0));

            Assert.Equal("kerning", text);
        }

        [Fact]
        public void LetterSpacedWordsAreNotSplit()
        {
            // Every letter is 18% of the font size from the next one, and the words are a space further apart.
            var text = GetText((page, font) => AddLetterSpaced(page, font, ["ONLINE", "VERSION"], letterGap: 0.18 * FontSize, wordGap: 0.25 * FontSize));

            Assert.Equal("ONLINE VERSION", text);
        }

        [Fact]
        public void LetterSpacedWordsWithKerningAreNotSplit()
        {
            // Letter-spaced text as Chromium prints it: the kerned pairs 'TO', 'TA', 'VA' and 'Ta' are closer
            // than the other letters, so the gap next to them is wider than its narrower neighbour.
            var text = GetText((page, font) => AddLetterSpaced(page, font, ["TOTAL", "VALUE"], letterGap: 0.15 * FontSize, wordGap: 0.25 * FontSize,
                kernedPairs: ["TO", "TA", "VA"], kerning: -0.1 * FontSize));

            Assert.Equal("TOTAL VALUE", text);
        }

        [Fact]
        public void LetterSpacedTwoLetterWordIsNotSplit()
        {
            var text = GetText((page, font) => AddLetterSpaced(page, font, ["NO"], letterGap: 0.15 * FontSize, wordGap: 0));

            Assert.Equal("NO", text);
        }

        [Fact]
        public void TightlyJustifiedPaperHasItsSpaces()
        {
            using (var document = PdfDocument.Open(IntegrationHelpers.GetDocumentPath("journal.pone.0196757")))
            {
                var text = ContentOrderTextExtractor.GetText(document.GetPage(1));

                Assert.Contains("In vitro comparison of three common", text);
                Assert.Contains("To evaluate in vitro the essentials oils from Reunion Island against one archetypal arbovirus,", text);
            }
        }

        [Fact]
        public void TightlySetTableOfContentsHasItsSpaces()
        {
            using (var document = PdfDocument.Open(IntegrationHelpers.GetDocumentPath("MOZILLA-7375-0")))
            {
                var text = ContentOrderTextExtractor.GetText(document.GetPage(5));

                Assert.Contains("Wasatch Emerging Markets Select Fund® Management Discussion", text);
            }
        }

        private static string GetText(Action<PdfPageBuilder, PdfDocumentBuilder.AddedFont> draw)
        {
            var builder = new PdfDocumentBuilder();
            var font = builder.AddStandard14Font(Standard14Font.TimesRoman);
            draw(builder.AddPage(PageSize.A4), font);

            using (var document = PdfDocument.Open(builder.Build()))
            {
                return ContentOrderTextExtractor.GetText(document.GetPage(1));
            }
        }

        private static void AddWords(PdfPageBuilder page, PdfDocumentBuilder.AddedFont font, IReadOnlyList<string> words, double wordGap)
        {
            var x = 50d;
            foreach (var word in words)
            {
                var letters = page.AddText(word, FontSize, new PdfPoint(x, 700), font);
                x = letters[letters.Count - 1].EndBaseLine.X + wordGap;
            }
        }

        private static void AddLetterSpaced(PdfPageBuilder page, PdfDocumentBuilder.AddedFont font, IReadOnlyList<string> words, double letterGap, double wordGap,
            IReadOnlyList<string> kernedPairs = null, double kerning = 0)
        {
            var x = 50d;
            foreach (var word in words)
            {
                for (var i = 0; i < word.Length; i++)
                {
                    if (i > 0 && kernedPairs != null && kernedPairs.Contains(word.Substring(i - 1, 2)))
                    {
                        x += kerning;
                    }

                    var letters = page.AddText(word[i].ToString(), FontSize, new PdfPoint(x, 700), font);
                    x = letters[0].EndBaseLine.X + letterGap;
                }

                x += wordGap;
            }
        }
    }
}
