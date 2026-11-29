namespace UglyToad.PdfPig.Tests.Fonts.CompactFontFormat
{
    using System.Diagnostics;
    using PdfPig.Fonts.CompactFontFormat;
    using PdfPig.Fonts.CompactFontFormat.Charsets;
    using PdfPig.Fonts.CompactFontFormat.CharStrings;

    public class Type2CharStringParserTests
    {
        private const string Tika2121LegacySerifBookLetterBHex =
            "F7 1A 8A A9 F7 BC A8 F7 93 A6 12 F7 13 DA F7 67 EA 63 E8 13 F8 F8 94 F8 84 15 D6 55 AE 6F 97 1E " +
            "98 6E 67 90 47 1B 6E 3C 89 6C 67 56 79 0C 22 85 88 8A 7E 81 8E 8A 98 C2 96 7E 31 8C 1F 8C 3F 8C " +
            "73 70 1A 5D 07 49 8B FB 10 85 4E 1E 86 5B 7A 82 64 88 08 77 89 89 8B 81 1A 7E 8F 8B 9B 1E 97 A8 " +
            "8D CC BC CA 9F 0C 22 13 F4 E3 BB 95 AC BE 1F BB A9 AD C5 C4 1A A6 82 CA 49 B2 1E 5A A7 5A 8E 6C " +
            "8D 08 13 F8 BE 9A EF A7 F3 1A FB C6 FB 22 15 F7 2C 8B DF 8F 94 1E 95 90 A5 8B 9C 1B BD F7 01 8B " +
            "FB 12 22 44 73 52 1F 13 F4 F7 4B FB 42 15 FB 26 FB 1E 86 5C 54 79 96 B0 86 1E 86 AB 8C F7 3D 8C " +
            "BA 08 F7 10 8C F7 22 8C FB 27 1A 0E";

        private static readonly CompactFontFormatSubroutinesSelector EmptySubroutinesSelector =
            new CompactFontFormatSubroutinesSelector(null, null);

        [Fact]
        public void ParsesTika2121LegacySerifBookFontLetterBCorrectly()
        {
            var input = StringToByteArray(Tika2121LegacySerifBookLetterBHex);

            var result = Type2CharStringParser.Parse(
                [new ReadOnlyMemory<byte>(input)],
                EmptySubroutinesSelector,
                NameCharset.Instance);

            var sequence = Assert.Single(result.CharStrings).Value;
        }

        [Fact]
        public void SubroutineValuesAndCommandsAreFlattenedIntoTheCharString()
        {
            // Subr 0 = "10 20 rmoveto return 99" (bytes after return are not executed);
            // charstring = "-107 callsubr return endchar" (bias 107 -> subr 0; a return outside a subroutine is ignored).
            var subroutines = new CompactFontFormatSubroutinesSelector(CompactFontFormatIndex.None,
                new CompactFontFormatIndex([[149, 159, 21, 11, 238]]));

            var result = Type2CharStringParser.Parse([new ReadOnlyMemory<byte>([32, 10, 11, 14])], subroutines, NameCharset.Instance);

            var sequence = Assert.Single(result.CharStrings).Value;
            Assert.Equal(new[] { 10f, 20f }, sequence.Values);
            Assert.Equal(new[] { (byte)21, (byte)14 }, sequence.CommandIdentifiers.Select(x => x.CommandId));
        }

        [Fact]
        public void SelfCallingSubroutineIsRejected()
        {
            // Subr 0 = "-107 callsubr" calls itself forever.
            var subroutines = new CompactFontFormatSubroutinesSelector(CompactFontFormatIndex.None,
                new CompactFontFormatIndex([[32, 10]]));

            Assert.Throws<InvalidOperationException>(() =>
                Type2CharStringParser.Parse([new ReadOnlyMemory<byte>([32, 10, 14])], subroutines, NameCharset.Instance));
        }

        [Fact]
        public void FanOutSubroutinesAreCappedAcrossTheWholeFont()
        {
            // Subr 0 = 1,000 zeros; subr 1 calls subr 0 33,000 times, so each glyph expands to 33M values.
            // Two glyphs fit under the 64M font budget; the third goes over.
            var subroutines = new CompactFontFormatSubroutinesSelector(CompactFontFormatIndex.None,
                new CompactFontFormatIndex([
                    Enumerable.Repeat((byte)139, 1_000).ToArray(),
                    Enumerable.Range(0, 33_000).SelectMany(_ => new byte[] { 32, 10 }).ToArray()
                ]));
            var glyph = new ReadOnlyMemory<byte>([33, 10, 14]);

            var ex = Assert.Throws<InvalidOperationException>(() =>
                Type2CharStringParser.Parse([glyph, glyph, glyph], subroutines, NameCharset.Instance));
            Assert.Contains("values and commands", ex.Message);
        }

        [Fact]
        public void HintmaskAfterLongGlyphSkipsItsMaskBytesQuickly()
        {
            // "0 0 0 0 hstemhm" (2 stems), 50,000 x "0 rlineto", then "hintmask 0xC0 endchar": 2 stems need 1 mask byte.
            // Counting the stems used to scan every value against every command, about 10 s at this size.
            const int lines = 50_000;
            var glyph = new byte[] { 139, 139, 139, 139, 18 }
                .Concat(Enumerable.Range(0, lines).SelectMany(_ => new byte[] { 139, 5 }))
                .Concat(new byte[] { 19, 0xC0, 14 })
                .ToArray();

            var stopwatch = Stopwatch.StartNew();
            var result = Type2CharStringParser.Parse([new ReadOnlyMemory<byte>(glyph)], EmptySubroutinesSelector, NameCharset.Instance);
            stopwatch.Stop();

            // The mask byte is neither read as a number nor skips past endchar.
            var sequence = Assert.Single(result.CharStrings).Value;
            Assert.Equal(4 + lines, sequence.Values.Count);
            Assert.Equal(1 + lines + 2, sequence.CommandIdentifiers.Count);
            Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(2), $"Parsing took {stopwatch.Elapsed}.");
        }

        [Fact]
        public void HintmaskNeverSkipsBackwards()
        {
            // The callsubrs pop operands pushed before rmoveto, so the numbers end 46 behind its index. That made the mask
            // byte count -2: the parser stepped back onto the callsubr bytes until the operands ran out.
            var subroutines = new CompactFontFormatSubroutinesSelector(CompactFontFormatIndex.None,
                new CompactFontFormatIndex([[11]]));
            var glyph = Enumerable.Repeat((byte)32, 47) // 47 x -107
                .Concat(new byte[] { 21 }) // rmoveto
                .Concat(Enumerable.Repeat((byte)10, 46)) // 46 x callsubr (subr 0 just returns)
                .Concat(new byte[] { 19, 14 }) // hintmask endchar
                .ToArray();

            var result = Type2CharStringParser.Parse([new ReadOnlyMemory<byte>(glyph)], subroutines, NameCharset.Instance);

            var sequence = Assert.Single(result.CharStrings).Value;
            Assert.Equal(new[] { (byte)21, (byte)19, (byte)14 }, sequence.CommandIdentifiers.Select(x => x.CommandId));
        }

        public static byte[] StringToByteArray(string hex)
        {
            hex = hex.Replace(" ", string.Empty);

            var result = new byte[hex.Length / 2];
            for (var i = 0; i < hex.Length; i += 2)
            {
                result[i / 2] = Convert.ToByte(hex.Substring(i, 2), 16);
            }

            return result;
        }

        private class NameCharset : ICompactFontFormatCharset
        {
            public static readonly NameCharset Instance = new NameCharset();

            public bool IsCidCharset { get; } = false;

            private NameCharset()
            {
            }

            public string GetNameByGlyphId(int glyphId)
                => "A";

            public string GetNameByStringId(int stringId)
                => "A";

            public int GetStringIdByGlyphId(int glyphId)
                => 1;

            public int GetGlyphIdByName(string characterName)
                => 1;
        }
    }
}
