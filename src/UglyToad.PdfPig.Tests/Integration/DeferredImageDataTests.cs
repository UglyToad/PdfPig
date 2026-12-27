namespace UglyToad.PdfPig.Tests.Integration;

using System.Runtime.InteropServices;
using PdfPig.Core;

public class DeferredImageDataTests
{
    private const int Length = 128 * 128;

    private static byte[] BuildPdf()
    {
        const string content = "q 40 0 0 30 5 6 cm /Im Do Q";
        return IntegrationHelpers.BuildPdf(
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] " +
            "/Resources << /XObject << /Im 5 0 R >> >> /Contents 4 0 R >>",
            $"<< /Length {content.Length} >>\nstream\n{content}\nendstream",
            "<< /Type /XObject /Subtype /Image /Width 128 /Height 128 /BitsPerComponent 8 " +
            $"/ColorSpace /DeviceGray /Length 6 0 R >>\nstream\n{new string('a', Length)}\nendstream",
            Length.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ReadsImageBytesOnceAndPreservesPosition(bool defer)
    {
        using var stream = new CountingStream(BuildPdf());
        using var document = PdfDocument.Open(stream, new ParsingOptions { DeferImageData = defer });
        var image = Assert.Single(Assert.Single(document.GetPages()).GetImages());

        Assert.Equal(new PdfRectangle(5, 6, 45, 36), image.BoundingBox);
        Assert.Equal(128, image.WidthInSamples);
        Assert.Equal(128, image.HeightInSamples);
        Assert.Equal(Length, image.RawMemory.Length);
        Assert.Equal(defer ? 0 : 1, stream.ImageReads);

        var position = stream.Position;
        // FlateFilter can wrap the compressed bytes without copying when the array is available.
        Assert.True(MemoryMarshal.TryGetArray<byte>(image.RawMemory, out var segment));
        Assert.Equal(Length, segment.Count);
        Assert.True(segment.AsSpan().Overlaps(image.RawBytes));
        Assert.Equal((byte)'a', image.RawBytes[0]);
        Assert.True(image.TryGetBytesAsMemory(out var decoded));
        Assert.Equal((byte)'a', decoded.Span[Length - 1]);
        Assert.Equal(1, stream.ImageReads);
        Assert.Equal(position, stream.Position);
    }

    [Fact]
    public void CanReadDeferredImagesOutOfOrder()
    {
        var path = IntegrationHelpers.GetDocumentPath("Single Page Images - from libre office.pdf");
        using var eager = PdfDocument.Open(path);
        using var deferred = PdfDocument.Open(path, new ParsingOptions { DeferImageData = true });
        var expected = eager.GetPage(1).GetImages().ToArray();
        var actual = deferred.GetPage(1).GetImages().ToArray();

        Assert.Equal(3, actual.Length);
        for (var i = actual.Length - 1; i >= 0; i--)
        {
            Assert.Equal(expected[i].BoundingBox, actual[i].BoundingBox);
            Assert.Equal(expected[i].TryGetBytesAsMemory(out var bytes), actual[i].TryGetBytesAsMemory(out var decoded));
            Assert.True(bytes.Span.SequenceEqual(decoded.Span));
            Assert.True(expected[i].RawBytes.SequenceEqual(actual[i].RawBytes));
        }
    }

    private sealed class CountingStream(byte[] bytes) : MemoryStream(bytes)
    {
        public int ImageReads { get; private set; }

        public override int Read(byte[] buffer, int offset, int count)
        {
            if (count == DeferredImageDataTests.Length)
            {
                ImageReads++;
            }

            return base.Read(buffer, offset, count);
        }
    }
}
