namespace UglyToad.PdfPig.Tests.Writer
{
    using PdfPig.Content;
    using PdfPig.Core;
    using PdfPig.Tokens;
    using PdfPig.Writer;

    public class PdfPageBuilderJpegTests
    {
        [Theory]
        [InlineData(0xC0)]
        [InlineData(0xC1)]
        [InlineData(0xC2)]
        public void AddsBaselineExtendedSequentialAndProgressiveJpeg(byte startOfFrame)
        {
            var image = AddJpegAndReadImage(CreateJpeg(startOfFrame, components: 3));

            Assert.Equal(20, image.WidthInSamples);
            Assert.Equal(10, image.HeightInSamples);
            Assert.Equal(8, image.BitsPerComponent);
        }

        [Theory]
        [InlineData(0xC0)]
        [InlineData(0xC1)]
        [InlineData(0xC2)]
        public void RejectsJpegWithTwelveBits(byte startOfFrame)
        {
            var exception = Assert.Throws<InvalidOperationException>(() => AddJpegAndReadImage(CreateJpeg(startOfFrame, components: 3, precision: 12)));

            Assert.Contains("got 12", exception.Message);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(2)]
        public void CmykJpegWithAdobeMarkerIsInverted(byte transform)
        {
            var image = AddJpegAndReadImage(CreateJpeg(0xC0, components: 4, CreateApp14("Adobe", 12, transform)));

            Assert.True(image.ImageDictionary.TryGet(NameToken.Decode, out ArrayToken decode));
            Assert.Equal([1, 0, 1, 0, 1, 0, 1, 0], decode.Data.OfType<NumericToken>().Select(x => x.Int));
        }

        [Theory]
        [InlineData(0)]
        [InlineData(2)]
        public void CallerCanKeepTheValuesOfCmykJpegWithAdobeMarker(byte transform)
        {
            var jpeg = CreateJpeg(0xC0, components: 4, CreateApp14("Adobe", 12, transform));

            using var builder = new PdfDocumentBuilder();
            var page = builder.AddPage(PageSize.A4);
            page.AddJpeg(jpeg, new PdfRectangle(0, 0, 20, 10), invertAdobeCmyk: false);
            page.AddJpeg(new MemoryStream(jpeg), new PdfRectangle(0, 0, 20, 10), invertAdobeCmyk: false);

            using var document = PdfDocument.Open(builder.Build());
            var images = document.GetPage(1).GetImages().ToArray();

            Assert.Equal(2, images.Length);
            Assert.All(images, x => Assert.False(x.ImageDictionary.ContainsKey(NameToken.Decode)));
        }

        [Theory]
        [InlineData(1, "Adobe", 12)]
        [InlineData(3, "Adobe", 12)]
        [InlineData(4, null, 0)]
        [InlineData(4, "Other", 12)]
        [InlineData(4, "Adobe", 5)]
        public void OtherJpegIsNotInverted(byte components, string app14Name, int app14Length)
        {
            var segment = app14Name is null ? [] : CreateApp14(app14Name, app14Length, transform: 0);
            var image = AddJpegAndReadImage(CreateJpeg(0xC0, components, segment));

            Assert.False(image.ImageDictionary.ContainsKey(NameToken.Decode));
        }

        /// <summary>
        /// An APP14 segment with <paramref name="length"/> bytes of data. An Adobe marker has 12 and ends with the transform.
        /// </summary>
        private static byte[] CreateApp14(string name, int length, byte transform)
        {
            var segment = new byte[4 + length];
            segment[0] = 0xFF;
            segment[1] = 0xEE;
            segment[3] = (byte)(2 + length);
            System.Text.Encoding.ASCII.GetBytes(name).CopyTo(segment, 4);
            if (length == 12)
            {
                segment[15] = transform;
            }

            return segment;
        }

        /// <summary>
        /// The headers of a JPEG of 20 by 10 pixels, without image data.
        /// </summary>
        private static byte[] CreateJpeg(byte startOfFrame, byte components, byte[] segment = null, byte precision = 8)
        {
            var jpeg = new List<byte> { 0xFF, 0xD8 };
            jpeg.AddRange(segment ?? []);
            jpeg.AddRange(new byte[] { 0xFF, startOfFrame, 0, (byte)(8 + (3 * components)), precision, 0, 10, 0, 20, components });
            for (byte i = 1; i <= components; i++)
            {
                jpeg.AddRange(new byte[] { i, 0x11, 0 });
            }

            jpeg.AddRange(new byte[] { 0xFF, 0xD9 });
            return jpeg.ToArray();
        }

        private static IPdfImage AddJpegAndReadImage(byte[] jpeg)
        {
            using var builder = new PdfDocumentBuilder();
            builder.AddPage(PageSize.A4).AddJpeg(jpeg, new PdfRectangle(0, 0, 20, 10));

            using var document = PdfDocument.Open(builder.Build());
            return Assert.Single(document.GetPage(1).GetImages());
        }
    }
}
