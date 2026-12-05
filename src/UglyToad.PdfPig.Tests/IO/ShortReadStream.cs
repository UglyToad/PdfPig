namespace UglyToad.PdfPig.Tests.IO;

/// <summary>
/// A readable, seekable stream that returns at most <c>maxBytesPerRead</c> bytes from each call to Read.
/// <see cref="Stream.Read(byte[], int, int)"/> may return fewer bytes than requested before the end of the
/// stream, and buffered or network streams do, for example at the boundary of their internal buffer.
/// </summary>
internal sealed class ShortReadStream : Stream
{
    private readonly Stream inner;
    private readonly int maxBytesPerRead;

    public ShortReadStream(Stream inner, int maxBytesPerRead)
    {
        this.inner = inner;
        this.maxBytesPerRead = maxBytesPerRead;
    }

    public override bool CanRead => true;

    public override bool CanSeek => true;

    public override bool CanWrite => false;

    public override long Length => inner.Length;

    public override long Position
    {
        get => inner.Position;
        set => inner.Position = value;
    }

    public override int Read(byte[] buffer, int offset, int count)
    {
        return inner.Read(buffer, offset, Math.Min(count, maxBytesPerRead));
    }

    public override long Seek(long offset, SeekOrigin origin)
    {
        return inner.Seek(offset, origin);
    }

    public override void Flush()
    {
    }

    public override void SetLength(long value)
    {
        throw new NotSupportedException();
    }

    public override void Write(byte[] buffer, int offset, int count)
    {
        throw new NotSupportedException();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            inner.Dispose();
        }

        base.Dispose(disposing);
    }
}
