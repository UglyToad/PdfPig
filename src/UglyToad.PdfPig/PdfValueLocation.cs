namespace UglyToad.PdfPig;

/// <summary>
/// The location of a dictionary value in the original PDF file.
/// </summary>
public readonly struct PdfValueLocation
{
    /// <summary>
    /// The inclusive start and exclusive end in bytes, including the value's delimiters.
    /// Null if the owner is in an object stream or the path could not be located unambiguously.
    /// </summary>
    public (long Start, long End)? ByteRange { get; }

    /// <summary>
    /// Whether the supplied owner is stored inside an object stream. Its values have no individual file range.
    /// </summary>
    public bool IsInObjectStream { get; }

    internal static readonly PdfValueLocation InObjectStream = new PdfValueLocation(null, true);

    internal PdfValueLocation((long Start, long End)? byteRange, bool isInObjectStream = false)
    {
        ByteRange = byteRange;
        IsInObjectStream = isInObjectStream;
    }
}
