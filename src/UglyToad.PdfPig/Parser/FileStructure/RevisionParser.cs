namespace UglyToad.PdfPig.Parser.FileStructure;

using Core;
using CrossReference;
using Tokens;

internal static class RevisionParser
{
    public static IReadOnlyList<PdfRevision> Read(IInputBytes bytes, IReadOnlyList<IXrefSection> sections,
        CrossReferenceTablePart[] parts, IReadOnlyList<int> primarySections, long? latestStartXref)
    {
        var revisions = new List<PdfRevision>(primarySections.Count);
        var upperBound = bytes.Length;
        for (var i = 0; i < primarySections.Count; i++)
        {
            var first = primarySections[i];
            var lastPrimary = first;
            var primary = sections[first];
            // The first-page xref in a linearized PDF points forward to the main xref.
            // The footer after the main xref points back to the first-page xref.
            if (i + 1 < primarySections.Count && sections[primarySections[i + 1]].Offset > primary.Offset)
            {
                if (i + 2 != primarySections.Count)
                {
                    return []; // A forward link elsewhere cannot establish the order of saves.
                }

                lastPrimary = primarySections[++i];
            }

            var next = i + 1 < primarySections.Count ? primarySections[i + 1] : sections.Count;
            var finalSection = sections[lastPrimary];
            var expectedStartXref = first == 0 ? latestStartXref : null;
            var boundary = ReadBoundary(bytes, finalSection, primary.Offset, expectedStartXref, upperBound);
            if (boundary.HasValue && !HasExactSections(bytes, sections, first, next, boundary.Value.eofEnd))
            {
                boundary = null;
            }

            var revisionParts = new CrossReferenceTablePart[next - first];
            Array.Copy(parts, first, revisionParts, 0, revisionParts.Length);
            revisions.Add(new PdfRevision(Array.AsReadOnly(revisionParts), boundary?.eofEnd, boundary?.end));
            upperBound = primary.Offset;
        }

        revisions.Reverse();
        return revisions.AsReadOnly();
    }

    private static bool HasExactSections(IInputBytes bytes, IReadOnlyList<IXrefSection> sections,
        int first, int end, long eofEnd)
    {
        for (var i = first; i < end; i++)
        {
            var section = sections[i];
            if (section.CorrectionType != XrefOffsetCorrection.None || section.Dictionary is null || section.DictionaryEnd >= eofEnd)
            {
                return false;
            }

            // The normal reader also accepts leading whitespace at the declared offset.
            bytes.Seek(section.Offset);
            if (section is XrefTable table)
            {
                if (!Consume(bytes, "xref"u8) || bytes.Peek() is not byte separator || !ReadHelper.IsWhitespace(separator))
                {
                    return false;
                }

                if (table.GetXRefStm() is long supplement &&
                    (i + 1 == end || sections[i + 1] is not XrefStream || sections[i + 1].Offset != supplement))
                {
                    return false;
                }
            }
            else if (bytes.Peek() is not byte digit || !ReadHelper.IsDigit(digit))
            {
                return false;
            }
        }

        return true;
    }

    private static (long eofEnd, long end)? ReadBoundary(IInputBytes bytes, IXrefSection section,
        long xrefOffset, long? expectedStartXref, long upperBound)
    {
        bytes.Seek(section.DictionaryEnd);
        if (!SkipTrivia(bytes, upperBound) || (section is XrefStream stream && !SkipStreamObject(bytes, stream, upperBound)))
        {
            return null;
        }

        if ((expectedStartXref.HasValue && bytes.CurrentOffset != expectedStartXref.Value) ||
            !Consume(bytes, "startxref"u8) || !ConsumeLineEnd(bytes) || !ConsumeOffset(bytes, xrefOffset) ||
            !ConsumeLineEnd(bytes) || !Consume(bytes, "%%EOF"u8))
        {
            return null;
        }

        var eofEnd = bytes.CurrentOffset;
        if (!ConsumeEol(bytes) && bytes.Peek().HasValue)
        {
            return null;
        }

        return bytes.CurrentOffset <= upperBound ? (eofEnd, bytes.CurrentOffset) : null;
    }

    private static bool SkipStreamObject(IInputBytes bytes, XrefStream stream, long upperBound)
    {
        // A tolerant search for endstream can recover xref entries. Only a declared stream
        // extent lets us locate a footer without interpreting bytes inside the stream as syntax.
        if (!Consume(bytes, "stream"u8) || !ConsumeEol(bytes) ||
            !stream.Dictionary.TryGet(NameToken.Length, out NumericToken length) ||
            length.HasDecimalPlaces || length.Double < 0 || length.Double >= long.MaxValue ||
            length.Long > upperBound - bytes.CurrentOffset)
        {
            return false;
        }

        bytes.Seek(bytes.CurrentOffset + length.Long);
        ConsumeEol(bytes);
        return Consume(bytes, "endstream"u8) && SkipTrivia(bytes, upperBound, requireSeparator: true) &&
               Consume(bytes, "endobj"u8) && SkipTrivia(bytes, upperBound, requireSeparator: true);
    }

    private static bool ConsumeOffset(IInputBytes bytes, long expected)
    {
        if (bytes.Peek() == '+')
        {
            bytes.MoveNext();
        }

        var start = bytes.CurrentOffset;
        long value = 0;
        while (bytes.Peek() is byte c && ReadHelper.IsDigit(c))
        {
            var digit = c - '0';
            if (value > (long.MaxValue - digit) / 10)
            {
                return false;
            }

            value = value * 10 + digit;
            bytes.MoveNext();
        }

        return bytes.CurrentOffset > start && value == expected;
    }

    private static bool SkipTrivia(IInputBytes bytes, long upperBound, bool requireSeparator = false)
    {
        var start = bytes.CurrentOffset;
        while (bytes.CurrentOffset < upperBound && bytes.Peek() is byte c)
        {
            if (ReadHelper.IsWhitespace(c))
            {
                bytes.MoveNext();
            }
            else if (c == '%')
            {
                var eofMarker = "%%EOF"u8;
                var couldBeEof = upperBound - bytes.CurrentOffset > eofMarker.Length;
                bytes.MoveNext();
                if (couldBeEof && ReadHelper.IsString(bytes, eofMarker))
                {
                    return false;
                }

                while (bytes.CurrentOffset < upperBound && bytes.MoveNext() && !ReadHelper.IsEndOfLine(bytes.CurrentByte))
                {
                }
            }
            else
            {
                return !requireSeparator || bytes.CurrentOffset != start;
            }
        }

        return false;
    }

    private static bool ConsumeEol(IInputBytes bytes)
    {
        if (bytes.Peek() == '\r')
        {
            bytes.MoveNext();
            if (bytes.Peek() == '\n')
            {
                bytes.MoveNext();
            }

            return true;
        }

        return bytes.Peek() == '\n' && bytes.MoveNext();
    }

    private static bool ConsumeLineEnd(IInputBytes bytes)
    {
        while (bytes.Peek() is (byte)' ' or (byte)'\t')
        {
            bytes.MoveNext();
        }

        return ConsumeEol(bytes);
    }

    private static bool Consume(IInputBytes bytes, ReadOnlySpan<byte> value)
    {
        foreach (var c in value)
        {
            if (!bytes.MoveNext() || bytes.CurrentByte != c)
            {
                return false;
            }
        }

        return true;
    }
}
