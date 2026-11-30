namespace UglyToad.PdfPig.Tests.Util
{
    using PdfPig.Util;

    public class Adler32ChecksumTests
    {
        // The expected values are from zlib's adler32.

        [Fact]
        public void CalculatesTheChecksumOfTheExampleFromWikipedia()
        {
            Assert.Equal(0x11E60398, Adler32Checksum.Calculate("Wikipedia"u8));
        }

        [Fact]
        public void TheChecksumOfNoDataIsOne()
        {
            Assert.Equal(1, Adler32Checksum.Calculate(ReadOnlySpan<byte>.Empty));
        }

        [Theory]
        [InlineData(100, 0xA7C7639D)]
        [InlineData(5552, 0xF18F9B8C)]
        [InlineData(5553, 0x8E299C8B)]
        [InlineData(100_000, 0x149A302C)]
        public void CalculatesTheChecksumOfBytesWithTheHighestValue(int length, uint expected)
        {
            var data = Enumerable.Repeat((byte)0xFF, length).ToArray();

            Assert.Equal(unchecked((int)expected), Adler32Checksum.Calculate(data));
        }

        [Fact]
        public void SumsDoNotOverflowFromTheHighestStartingValues()
        {
            // Both sums at 65520, then more of the highest byte than one block may hold.
            var data = Enumerable.Repeat((byte)0xFF, 5553).ToArray();

            Assert.Equal(0x62C69C89u, Adler32Checksum.Update(0xFFF0FFF0, data));
        }

        [Theory]
        [InlineData(0)]
        [InlineData(1)]
        [InlineData(5551)]
        [InlineData(5552)]
        [InlineData(5553)]
        [InlineData(20_000)]
        public void ContinuingTheChecksumGivesTheChecksumOfAllTheData(int split)
        {
            var data = Enumerable.Range(0, 20_000).Select(x => (byte)(x % 251)).ToArray();

            var first = Adler32Checksum.Update(1, data.AsSpan(0, split));

            Assert.Equal(0x44140D23u, Adler32Checksum.Update(first, data.AsSpan(split)));
        }
    }
}
