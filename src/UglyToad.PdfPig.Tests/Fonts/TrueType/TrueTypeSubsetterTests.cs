namespace UglyToad.PdfPig.Tests.Fonts.TrueType
{
    using PdfPig.Core;
    using PdfPig.Fonts.TrueType;
    using PdfPig.Fonts.TrueType.Parser;
    using PdfPig.Fonts.TrueType.Subsetting;

    public class TrueTypeSubsetterTests
    {
        [Fact]
        public void SubsetOfMoreThan256CharactersKeepsTheGlyphOfEachCharacter()
        {
            var fontBytes = TrueTypeTestHelper.GetFileBytes("Roboto-Regular");
            var font = Parse(fontBytes);

            // Basic Latin, Latin-1 Supplement and Latin Extended-A, without control characters.
            var characters = Enumerable.Range(0x21, 94)
                .Concat(Enumerable.Range(0xA0, 224))
                .Select(x => (char)x)
                .ToArray();

            var subset = Parse(TrueTypeSubsetter.Subset(fontBytes, new TrueTypeSubsetEncoding(characters)));

            for (var i = 0; i < characters.Length; i++)
            {
                // Glyph 0 is .notdef, the characters follow in order.
                var glyphIndex = i + 1;

                Assert.True(font.TryGetPath(characters[i], out var expectedPath));
                Assert.True(subset.TryGetPath(glyphIndex, _ => glyphIndex, out var actualPath));
                Assert.Equal(expectedPath.SelectMany(x => x.Commands), actualPath.SelectMany(x => x.Commands));

                Assert.True(font.TryGetAdvanceWidth(characters[i], out var expectedWidth));
                Assert.True(subset.TryGetAdvanceWidth(glyphIndex, _ => glyphIndex, out var actualWidth));
                Assert.Equal(expectedWidth, actualWidth);
            }
        }

        [Fact]
        public void SubsetKeepsTheMetricsOfGlyphsAfterTheLastHorizontalMetric()
        {
            // A subset of Roboto-Regular with only the digits. They share an advance width, so the hmtx table has full
            // metrics for .notdef and zero only, and left side bearings for the other digits.
            var fontBytes = TrueTypeTestHelper.GetFileBytes("Roboto-Regular-Subset-Digits");
            var font = Parse(fontBytes);

            var characters = "0123456789".ToCharArray();

            var subset = Parse(TrueTypeSubsetter.Subset(fontBytes, new TrueTypeSubsetEncoding(characters)));
            var expectedMetrics = font.TableRegister.HorizontalMetricsTable;
            var actualMetrics = subset.TableRegister.HorizontalMetricsTable;

            for (var i = 0; i < characters.Length; i++)
            {
                var glyphIndex = i + 1;
                var originalGlyphIndex = font.WindowsUnicodeCMap.CharacterCodeToGlyphIndex(characters[i]);

                Assert.True(font.TryGetAdvanceWidth(characters[i], out var expectedWidth));
                Assert.True(subset.TryGetAdvanceWidth(glyphIndex, _ => glyphIndex, out var actualWidth));
                Assert.Equal(expectedWidth, actualWidth);

                var expectedLeftSideBearing = originalGlyphIndex < expectedMetrics.HorizontalMetrics.Count
                    ? expectedMetrics.HorizontalMetrics[originalGlyphIndex].LeftSideBearing
                    : expectedMetrics.AdditionalLeftSideBearings[originalGlyphIndex - expectedMetrics.HorizontalMetrics.Count];
                Assert.Equal(expectedLeftSideBearing, actualMetrics.HorizontalMetrics[glyphIndex].LeftSideBearing);
            }
        }

        [Fact]
        public void SubsetKeepsTheLastByteOfCompositeGlyphs()
        {
            // A subset of Roboto-Regular without hinting, so its composite glyphs end with the offset of their last component.
            var fontBytes = TrueTypeTestHelper.GetFileBytes("Roboto-Regular-Subset-NoHinting");
            var font = Parse(fontBytes);

            var characters = new[] { '\u00C2', '\u00E9' };

            var subset = Parse(TrueTypeSubsetter.Subset(fontBytes, new TrueTypeSubsetEncoding(characters)));

            for (var i = 0; i < characters.Length; i++)
            {
                var glyphIndex = i + 1;

                Assert.True(font.TryGetPath(characters[i], out var expectedPath));
                Assert.True(subset.TryGetPath(glyphIndex, _ => glyphIndex, out var actualPath));
                Assert.Equal(expectedPath.SelectMany(x => x.Commands), actualPath.SelectMany(x => x.Commands));
            }
        }

        [Fact]
        public void SubsetKeepsTheGlyphOfACodePointOutsideTheBasicMultilingualPlane()
        {
            // The font maps U+20BB7 to the glyph of '7' in its (3, 10) format 12 cmap subtable only.
            var fontBytes = TrueTypeTestHelper.GetFileBytes("Roboto-Regular-Subset-Digits-Supplementary");
            var font = Parse(fontBytes);

            var codePoints = new[] { '1', 0x20BB7 };

            var encoding = new TrueTypeSubsetEncoding(codePoints);
            Assert.Equal(new[] { '1', '\uFFFD' }, encoding.Characters);

            var subset = Parse(TrueTypeSubsetter.Subset(fontBytes, encoding));

            Assert.True(font.TryGetPath('1', out var expectedOne));
            Assert.True(subset.TryGetPath(1, _ => 1, out var actualOne));
            Assert.Equal(expectedOne.SelectMany(x => x.Commands), actualOne.SelectMany(x => x.Commands));

            Assert.True(font.TryGetPath('7', out var expectedSeven));
            Assert.True(subset.TryGetPath(2, _ => 2, out var actualSupplementary));
            Assert.Equal(expectedSeven.SelectMany(x => x.Commands), actualSupplementary.SelectMany(x => x.Commands));
        }

        private static TrueTypeFont Parse(byte[] fontBytes)
        {
            return TrueTypeFontParser.Parse(new TrueTypeDataBytes(new MemoryInputBytes(fontBytes)));
        }
    }
}