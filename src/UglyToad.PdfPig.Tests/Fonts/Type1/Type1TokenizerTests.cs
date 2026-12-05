namespace UglyToad.PdfPig.Tests.Fonts.Type1
{
    using System.Text;
    using PdfPig.Core;
    using PdfPig.Fonts.Type1.Parser;

    public class Type1TokenizerTests
    {
        [Theory]
        [InlineData("123", "123")]
        [InlineData("-7", "-7")]
        [InlineData("1.25", "1.25")]
        [InlineData("1.5E5", "1.5E5")]
        [InlineData("1.5E-5", "1.5E-5")]
        public void NumberAtEndOfInputIsReadOnce(string input, string expected)
        {
            var tokenizer = new Type1Tokenizer(new MemoryInputBytes(Encoding.ASCII.GetBytes(input)));

            Assert.Equal(expected, tokenizer.CurrentToken.Text);
            Assert.Null(tokenizer.GetNext());
        }

        [Theory]
        [InlineData(@"(\251)", "©")]
        [InlineData(@"(\1)", "\u0001")]
        [InlineData(@"(\12a)", "\na")]
        [InlineData(@"(\18)", "\u00018")]
        [InlineData(@"(a\)b)", "a)b")]
        public void ReadsEscapesInString(string input, string expected)
        {
            var tokenizer = new Type1Tokenizer(new MemoryInputBytes(Encoding.ASCII.GetBytes(input)));

            Assert.Equal(Type1Token.TokenType.String, tokenizer.CurrentToken.Type);
            Assert.Equal(expected, tokenizer.CurrentToken.Text);
            Assert.Null(tokenizer.GetNext());
        }

        [Theory]
        [InlineData(@"(a\")]
        [InlineData(@"(a\1")]
        [InlineData(@"(a\12")]
        public void StringEndingInEscapeAtEndOfInputIsNotRead(string input)
        {
            var tokenizer = new Type1Tokenizer(new MemoryInputBytes(Encoding.ASCII.GetBytes(input)));

            Assert.Null(tokenizer.CurrentToken);
        }

        [Fact]
        public void CharStringLongerThanInputIsCutAtEndOfInput()
        {
            var tokenizer = new Type1Tokenizer(new MemoryInputBytes(Encoding.ASCII.GetBytes("2000000000 RD ab")));

            var charString = Assert.IsType<Type1DataToken>(tokenizer.GetNext());

            Assert.Equal("ab", Encoding.ASCII.GetString(charString.Data.ToArray()));
        }
    }
}
