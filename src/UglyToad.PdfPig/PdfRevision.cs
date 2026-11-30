namespace UglyToad.PdfPig;

using CrossReference;

/// <summary>The original save of a PDF or one of its incremental updates.</summary>
public sealed class PdfRevision
{
    /// <summary>The cross-reference sections belonging to this save, starting with the section addressed by startxref.</summary>
    public IReadOnlyList<CrossReferenceTablePart> CrossReferenceParts { get; }

    /// <summary>The absolute byte offset immediately after %%EOF, or null if the boundary could not be confirmed.</summary>
    public long? EofEndOffset { get; }

    /// <summary>
    /// The absolute byte offset after the single optional CR, LF or CRLF following %%EOF.
    /// Equals <see cref="EofEndOffset"/> when there is no line ending, and is null when the boundary is unconfirmed.
    /// When a save ends with CR and the next update starts with LF, the two bytes look like a CRLF.
    /// In that case the end of the original save is one byte before this offset.
    /// </summary>
    public long? EndOffset { get; }

    internal PdfRevision(IReadOnlyList<CrossReferenceTablePart> parts, long? eofEndOffset, long? endOffset)
    {
        CrossReferenceParts = parts;
        EofEndOffset = eofEndOffset;
        EndOffset = endOffset;
    }
}
