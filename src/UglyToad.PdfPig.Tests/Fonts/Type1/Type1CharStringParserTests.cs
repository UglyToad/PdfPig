namespace UglyToad.PdfPig.Tests.Fonts.Type1
{
    using UglyToad.PdfPig.Core;
    using UglyToad.PdfPig.Fonts.Type1.CharStrings;
    using UglyToad.PdfPig.Fonts.Type1.CharStrings.Commands;
    using UglyToad.PdfPig.Fonts.Type1.CharStrings.Commands.Arithmetic;
    using Integration;

    public class Type1CharStringParserTests
    {
        [Fact]
        public void CallOtherSubrArgumentCountIsNotUsedToAllocate()
        {
            var context = new Type1BuildCharContext(new Dictionary<int, Type1CharStrings.CommandSequence>(), _ => []);
            context.Stack.Push(1);
            context.Stack.Push(int.MaxValue);
            context.Stack.Push(3);

            // Only one argument is on the stack: an invalid charstring, not a list of int.MaxValue arguments to allocate.
            Assert.Throws<InvalidOperationException>(() => CallOtherSubrCommand.Run(context));
        }

        [Fact]
        public void CorrectBoundingBoxesFlexPoints()
        {
            var pointComparer = new PointComparer(new DoubleComparer(0.001));

            var filePath = IntegrationHelpers.GetDocumentPath("data.pdf");

            using var doc = PdfDocument.Open(filePath);
            var page = doc.GetPage(1);

            var letters = page.Letters;

            // check 'm'
            var m = letters[0];
            Assert.Equal("m", m.Value);
            Assert.Equal(new PdfPoint(253.4458, 658.431), m.BoundingBox.BottomLeft, pointComparer);
            Assert.Equal(new PdfPoint(261.22659, 662.83446), m.BoundingBox.TopRight, pointComparer);

            // check 'p'
            var p = letters[1];
            Assert.Equal("p", p.Value);
            Assert.Equal(new PdfPoint(261.70778, 656.49825), p.BoundingBox.BottomLeft, pointComparer);
            Assert.Equal(new PdfPoint(266.6193, 662.83446), p.BoundingBox.TopRight, pointComparer);
        }

        [Fact]
        public void SelfCallingSubroutineDoesNotOverflowStack()
        {
            // "0 callsubr" inside subroutine 0 calls itself forever.
            byte[] callSubr0 = [139, 10];
            var charStrings = Type1CharStringParser.Parse(
                [new Type1CharstringDecryptedBytes("A", callSubr0, 0)],
                [new Type1CharstringDecryptedBytes(callSubr0, 0)]);

            Assert.False(charStrings.TryGenerate("A", out _));
        }

        [Fact]
        public void FanOutSubroutinesAreCappedPerGlyph()
        {
            // Subr 0 = 100 returns; subr 1 calls subr 0 1,000 times, so the glyph runs over 100,000 subroutine commands.
            var charStrings = Type1CharStringParser.Parse(
                [new Type1CharstringDecryptedBytes("A", [140, 10], 0)],
                [
                    new Type1CharstringDecryptedBytes(Enumerable.Repeat((byte)11, 100).ToArray(), 0),
                    new Type1CharstringDecryptedBytes(Enumerable.Range(0, 1_000).SelectMany(_ => new byte[] { 139, 10 }).ToArray(), 1)
                ]);

            Assert.False(charStrings.TryGenerate("A", out _));
        }

        [Fact]
        public void SelfReferencingSeacDoesNotOverflowStack()
        {
            // "0 0 0 65 65 seac": 'A' (StandardEncoding 65) is built from itself.
            var charStrings = Type1CharStringParser.Parse(
                [new Type1CharstringDecryptedBytes("A", [139, 139, 139, 204, 204, 12, 6], 0)],
                []);

            Assert.False(charStrings.TryGenerate("A", out _));
        }
    }
}
