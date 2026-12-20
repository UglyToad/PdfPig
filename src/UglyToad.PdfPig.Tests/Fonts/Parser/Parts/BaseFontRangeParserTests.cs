namespace UglyToad.PdfPig.Tests.Fonts.Parser.Parts
{
    using PdfFonts.Cmap;
    using PdfPig.Fonts;
    using PdfFonts.Parser.Parts;
    using PdfPig.Tokens;

    public class BaseFontRangeParserTests
    {
        private readonly BaseFontRangeParser parser = new BaseFontRangeParser();

        [Fact]
        public void CanParseWithArray()
        {
            var input = StringBytesTestConverter.Scanner("<0003> <0004> [<0020> <0041>]");

            var builder = new CharacterMapBuilder();

            parser.Parse(new NumericToken(1), input.scanner, builder);

            Assert.Equal(2, builder.BaseFontCharacterMap.Count);

            Assert.Equal(" ", builder.BaseFontCharacterMap[3]);
            Assert.Equal("A", builder.BaseFontCharacterMap[4]);
        }

        [Fact]
        public void CanParseWithHex()
        {
            var input = StringBytesTestConverter.Scanner("<8141> <8147> <8141>");

            var builder = new CharacterMapBuilder();

            parser.Parse(new NumericToken(1), input.scanner, builder);

            Assert.Equal(7, builder.BaseFontCharacterMap.Count);

            Assert.Equal("腁", builder.BaseFontCharacterMap[33089]);
            Assert.Equal(char.ConvertFromUtf32(33090), builder.BaseFontCharacterMap[33090]);
        }

        [Fact]
        public void CanParseTwoRowsWithDifferentFormat()
        {
            var input = StringBytesTestConverter.Scanner(@"<0019> <001B> <3C>
<0001> <0003> [/happy /feet /penguin]");

            var builder = new CharacterMapBuilder();

            parser.Parse(new NumericToken(2), input.scanner, builder);

            Assert.Equal(6, builder.BaseFontCharacterMap.Count);

            Assert.Equal("happy", builder.BaseFontCharacterMap[1]);
            Assert.Equal("feet", builder.BaseFontCharacterMap[2]);
            Assert.Equal("penguin", builder.BaseFontCharacterMap[3]);

            Assert.Equal("<", builder.BaseFontCharacterMap[25]);
        }

        [Fact]
        public void CanParseFullTwoByteIdentityRange()
        {
            var input = StringBytesTestConverter.Scanner("<0000> <FFFF> <0000>");

            var builder = new CharacterMapBuilder();

            parser.Parse(new NumericToken(1), input.scanner, builder);

            Assert.Equal(65536, builder.BaseFontCharacterMap.Count);
            Assert.Equal("￿", builder.BaseFontCharacterMap[0xFFFF]);
        }

        [Fact]
        public void CanParseRangesThatCarryIntoHigherBytes()
        {
            var input = StringBytesTestConverter.Scanner("<00FFFF> <010001> <0041> <41> <43> <00FE>");

            var builder = new CharacterMapBuilder();

            parser.Parse(new NumericToken(2), input.scanner, builder);

            Assert.Equal(6, builder.BaseFontCharacterMap.Count);

            Assert.Equal("A", builder.BaseFontCharacterMap[0x00FFFF]);
            Assert.Equal("B", builder.BaseFontCharacterMap[0x010000]);
            Assert.Equal("C", builder.BaseFontCharacterMap[0x010001]);

            Assert.Equal("þ", builder.BaseFontCharacterMap[0x41]);
            Assert.Equal("ÿ", builder.BaseFontCharacterMap[0x42]);
            Assert.Equal("Ā", builder.BaseFontCharacterMap[0x43]);
        }

        [Fact]
        public void CanParseADestinationThatCarriesThroughManyBytes()
        {
            // <00 FF FF ... FF> of 512 bytes, the longest destination allowed. Carrying into its first byte used to recurse
            // once per byte.
            const int length = 512;
            var input = StringBytesTestConverter.Scanner("<41> <42> <00" + new string('F', 2 * (length - 1)) + ">");

            var builder = new CharacterMapBuilder();

            parser.Parse(new NumericToken(1), input.scanner, builder);

            Assert.Equal(2, builder.BaseFontCharacterMap.Count);

            var second = builder.BaseFontCharacterMap[0x42];
            Assert.Equal(length / 2, second.Length);
            Assert.Equal('Ā', second[0]);
            Assert.Equal('\u0000', second[second.Length - 1]);
        }

        [Fact]
        public void SkipsRangesWithCodesLongerThanFourBytes()
        {
            // Ranges whose low code, high code or both are 5 bytes long, with a hex and with an array destination,
            // and a range of 4-byte codes.
            var input = StringBytesTestConverter.Scanner(
                "<0000000041> <0000000043> <0058> <46> <0000000047> <0058> <0000000048> <49> <0058> " +
                "<0000000049> <000000004A> [<0058> <0059>] <00000044> <00000045> <0061>");

            var builder = new CharacterMapBuilder();

            parser.Parse(new NumericToken(5), input.scanner, builder);

            Assert.Equal(2, builder.BaseFontCharacterMap.Count);
            Assert.Equal("a", builder.BaseFontCharacterMap[0x44]);
            Assert.Equal("b", builder.BaseFontCharacterMap[0x45]);
        }

        [Fact]
        public void SkipsRangesWithDestinationsLongerThan512Bytes()
        {
            // The whole budget of range codes, each of which would store its own copy of a 513-byte destination, then a
            // range with a short destination.
            var input = StringBytesTestConverter.Scanner(
                "<00000000> <0001FFFF> <" + new string('0', 2 * 513) + "> <41> <42> <0061>");

            var builder = new CharacterMapBuilder();

            parser.Parse(new NumericToken(2), input.scanner, builder);

            Assert.Equal(2, builder.BaseFontCharacterMap.Count);
            Assert.Equal("a", builder.BaseFontCharacterMap[0x41]);
            Assert.Equal("b", builder.BaseFontCharacterMap[0x42]);
        }

        [Theory]
        [InlineData("<00000000> <FFFFFFFF> <0041>", 1)]
        // Each range fits on its own, together they exceed the per CMap budget.
        [InlineData("<00010000> <0001FFFF> <0041> <00020000> <0002FFFF> <0041> <00030000> <0003FFFF> <0041>", 3)]
        public void ThrowsWhenRangesExpandTooFar(string ranges, int count)
        {
            var input = StringBytesTestConverter.Scanner(ranges);

            var builder = new CharacterMapBuilder();

            Assert.Throws<InvalidFontFormatException>(() => parser.Parse(new NumericToken(count), input.scanner, builder));
        }
    }
}
