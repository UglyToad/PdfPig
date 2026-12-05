namespace UglyToad.PdfPig.Tests.IO;

/// <summary>
/// A readable, seekable stream whose read number <c>failingRead</c> throws an <see cref="IOException"/>, as a
/// network-backed stream does when its connection resets. Reads before and after it succeed.
/// </summary>
internal sealed class FailingStream : Stream
{
    private readonly Stream inner;
    private readonly int failingRead;
    private int reads;

    public FailingStream(Stream inner, int failingRead)
    {
        this.inner = inner;
        this.failingRead = failingRead;
    }

    /// <summary>
    /// The exception the failing read threw, or <see langword="null"/> if the stream was not read that many times.
    /// </summary>
    public IOException? Exception { get; private set; }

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
        if (++reads == failingRead)
        {
            Exception = new IOException("The connection was reset.");
            throw Exception;
        }

        return inner.Read(buffer, offset, count);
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
