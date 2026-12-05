namespace UglyToad.PdfPig.Tests.Integration;

using PdfPig.Core;
using PdfPig.CrossReference;
using PdfPig.Parser.FileStructure;
using PdfPig.Tokens;
using PdfPig.Writer;

public class DocumentRevisionTests
{
    [Fact]
    public void HybridUpdateIncludesItsSupplementalXrefStream()
    {
        using var document = PdfDocument.Open(IntegrationHelpers.GetDocumentPath("bold-italic.pdf"));
        Assert.Collection(document.Structure.Revisions,
            original =>
            {
                Assert.Equal(99880, Assert.Single(original.CrossReferenceParts).Offset);
                Assert.Equal(100735, original.EofEndOffset);
                Assert.Equal(100737, original.EndOffset);
            },
            update =>
            {
                Assert.Collection(update.CrossReferenceParts,
                    table =>
                    {
                        Assert.Equal(CrossReferenceType.Table, table.Type);
                        Assert.Equal(100737, table.Offset);
                        Assert.Equal(99551, table.TiedToXrefAtOffset);
                    },
                    stream =>
                    {
                        Assert.Equal(CrossReferenceType.Stream, stream.Type);
                        Assert.Equal(99551, stream.Offset);
                    });
                Assert.Equal(100917, update.EofEndOffset);
                Assert.Equal(update.EofEndOffset, update.EndOffset);
            });
    }

    [Theory]
    [InlineData("annotation-comments.pdf", 13342, 2)]
    [InlineData("Single Page Non Latin - from acrobat distiller.pdf", 29911, 3)]
    public void LinearizedDocumentWithAnIncrementalUpdateHasTwoRevisions(string name, long mainXref, int originalParts)
    {
        var original = File.ReadAllBytes(IntegrationHelpers.GetDocumentPath(name));
        using var document = PdfDocument.Open(original);
        var builder = new PdfIncrementalUpdateBuilder(document);
        var added = builder.AddObject(new StringToken("Added in the second revision"));
        var updated = builder.Build();

        using var stream = new MemoryStream(updated);
        using var reopened = PdfDocument.Open(stream);
        Assert.Collection(reopened.Structure.Revisions,
            first =>
            {
                Assert.Equal(originalParts, first.CrossReferenceParts.Count);
                Assert.Equal(116, first.CrossReferenceParts[0].Offset);
                Assert.Equal(mainXref, first.CrossReferenceParts.Last().Offset);
                Assert.Equal(original.Length - 2, first.EofEndOffset);
                Assert.Equal(original.Length, first.EndOffset);
            },
            second =>
            {
                var part = Assert.Single(second.CrossReferenceParts);
                Assert.True(part.ObjectOffsets.ContainsKey(added.Data));
                Assert.Equal(116, part.Previous);
                Assert.Equal(updated.Length, second.EofEndOffset);
                Assert.Equal(updated.Length, second.EndOffset);
            });
    }

    [Fact]
    public void UpdateStartingImmediatelyAfterEofPreservesThePreviousRevisionEnd()
    {
        using var document = PdfDocument.Open(IntegrationHelpers.GetDocumentPath("OPEN.RABBIT.ENGLISH.LOP.pdf"));

        var first = document.Structure.Revisions[0];
        Assert.Equal(143286, first.EofEndOffset);
        Assert.Equal(143286, first.EndOffset);
    }

    [Fact]
    public void MissingHistoricalEofOnlyLeavesThatRevisionUnconfirmed()
    {
        var bytes = File.ReadAllBytes(IntegrationHelpers.GetDocumentPath("bold-italic.pdf"));
        var firstEof = bytes.AsSpan().IndexOf("%%EOF"u8);
        "%%END"u8.CopyTo(bytes.AsSpan(firstEof));

        using var document = PdfDocument.Open(bytes);
        Assert.Collection(document.Structure.Revisions,
            first =>
            {
                Assert.Null(first.EofEndOffset);
                Assert.Null(first.EndOffset);
            },
            last => Assert.Equal(bytes.Length, last.EndOffset));
    }

    [Fact]
    public void EarlierStartxrefMustPointToItsExactXref()
    {
        var bytes = File.ReadAllBytes(IntegrationHelpers.GetDocumentPath("bold-italic.pdf"));
        var offset = bytes.AsSpan().IndexOf("startxref"u8) + "startxref"u8.Length;
        var entry = bytes.AsSpan(offset).IndexOf("99880"u8);
        Assert.InRange(entry, 0, 2);
        "99881"u8.CopyTo(bytes.AsSpan(offset + entry));

        using var document = PdfDocument.Open(bytes);
        Assert.Collection(document.Structure.Revisions,
            first =>
            {
                Assert.Equal(99880, Assert.Single(first.CrossReferenceParts).Offset);
                Assert.Null(first.EofEndOffset);
                Assert.Null(first.EndOffset);
            },
            last => Assert.Equal(bytes.Length, last.EndOffset));
    }

    [Fact]
    public void LatestFooterMustBeTheStartxrefUsedToOpenTheDocument()
    {
        using var document = PdfDocument.Open(IntegrationHelpers.GetSpecificTestDocumentPath("document_with_failed_fonts.pdf"));
        var revision = Assert.Single(document.Structure.Revisions);
        Assert.Null(revision.EofEndOffset);
        Assert.Null(revision.EndOffset);
    }

    [Fact]
    public void InexactHybridSectionsLeaveTheBoundaryUnconfirmed()
    {
        using var document = PdfDocument.Open(IntegrationHelpers.GetSpecificTestDocumentPath("InvalidCast.pdf"));
        Assert.Null(document.Structure.Revisions[1].EofEndOffset);
        Assert.Null(document.Structure.Revisions[1].EndOffset);
    }

    [Fact]
    public void ForwardLinkOutsideTheOldestPairLeavesRevisionHistoryEmpty()
    {
        using var bytes = new MemoryInputBytes(new byte[32]);
        var offsets = new Dictionary<IndirectReference, XrefLocation>();
        XrefTable[] sections =
        [
            new(10, offsets, DictionaryToken.Empty, 10, XrefOffsetCorrection.None, 0),
            new(20, offsets, DictionaryToken.Empty, 20, XrefOffsetCorrection.None, 0),
            new(5, offsets, DictionaryToken.Empty, 5, XrefOffsetCorrection.None, 0)
        ];
        var parts = sections.Select(CrossReferenceTablePart.FromXrefSection).ToArray();

        Assert.Empty(RevisionParser.Read(bytes, sections, parts, [0, 1, 2], null));
    }

    [Fact]
    public void FooterMustEndBeforeTheNextXrefSection()
    {
        using var bytes = new MemoryInputBytes("xref\nstartxref\n0\n%%EOF\n"u8.ToArray());
        var offsets = new Dictionary<IndirectReference, XrefLocation>();
        var earlier = new XrefTable(0, offsets, DictionaryToken.Empty, 4, XrefOffsetCorrection.None, 0);
        var later = new XrefTable(bytes.Length - 1, offsets, DictionaryToken.Empty, bytes.Length, XrefOffsetCorrection.None, 0);
        var parts = new[] { CrossReferenceTablePart.FromXrefSection(later), CrossReferenceTablePart.FromXrefSection(earlier) };

        var revisions = RevisionParser.Read(bytes, [later, earlier], parts, [0, 1], null);

        Assert.Null(revisions[0].EofEndOffset);
        Assert.Null(revisions[0].EndOffset);
    }

    [Fact]
    public void LocallyCorrectedXrefOffsetLeavesTheBoundaryUnconfirmed()
    {
        var bytes = File.ReadAllBytes(IntegrationHelpers.GetDocumentPath("data.pdf"));
        var declaredOffset = bytes.AsSpan().LastIndexOf("27833"u8);
        "27835"u8.CopyTo(bytes.AsSpan(declaredOffset));

        using var document = PdfDocument.Open(bytes);
        var revision = Assert.Single(document.Structure.Revisions);
        Assert.Equal(27833, Assert.Single(revision.CrossReferenceParts).Offset);
        Assert.Null(revision.EofEndOffset);
        Assert.Null(revision.EndOffset);
    }

    [Fact]
    public void RecoveredXrefStreamLengthLeavesTheBoundaryUnconfirmed()
    {
        var bytes = File.ReadAllBytes(IntegrationHelpers.GetDocumentPath("bookmarks-with-accented-characters.pdf"));
        var lengthEntry = bytes.AsSpan().LastIndexOf("/Length 123"u8);
        "/Length 120"u8.CopyTo(bytes.AsSpan(lengthEntry));

        using var document = PdfDocument.Open(bytes);
        var revision = Assert.Single(document.Structure.Revisions);
        Assert.Equal(CrossReferenceType.Stream, Assert.Single(revision.CrossReferenceParts).Type);
        Assert.Null(revision.EofEndOffset);
        Assert.Null(revision.EndOffset);
    }

    [Fact]
    public void ProducerCommentCanPrecedeStartxref()
    {
        var bytes = File.ReadAllBytes(IntegrationHelpers.GetDocumentPath("issue_1330.pdf"));
        using var document = PdfDocument.Open(bytes);
        var revision = Assert.Single(document.Structure.Revisions);
        Assert.Equal(bytes.Length - 1, revision.EofEndOffset);
        Assert.Equal(bytes.Length, revision.EndOffset);
    }

    [Theory]
    [InlineData("", 0)]
    [InlineData("\n", 1)]
    [InlineData("\r", 1)]
    [InlineData("\r\n\r\n", 2)]
    public void EndOffsetIncludesOnlyOneOptionalLineEnding(string suffix, int eolLength)
    {
        var original = File.ReadAllBytes(IntegrationHelpers.GetDocumentPath("data.pdf"));
        var eofEnd = original.Length - 1; // data.pdf ends in %%EOF followed by LF.
        var bytes = original.Take(eofEnd).Concat(System.Text.Encoding.ASCII.GetBytes(suffix)).ToArray();

        using var document = PdfDocument.Open(bytes);
        var revision = Assert.Single(document.Structure.Revisions);
        Assert.Equal(eofEnd, revision.EofEndOffset);
        Assert.Equal(eofEnd + eolLength, revision.EndOffset);
    }

    [Theory]
    [InlineData("")]
    [InlineData("\r")]
    public void AnUpdateStartingWithLfCanContributeToThePreviousRevisionsLineEnding(string suffix)
    {
        var bytes = File.ReadAllBytes(IntegrationHelpers.GetDocumentPath("data.pdf"));
        var eofEnd = bytes.Length - 1;
        Assert.Equal((byte)'\n', bytes[eofEnd]);
        var original = bytes.Take(eofEnd).Concat(System.Text.Encoding.ASCII.GetBytes(suffix)).ToArray();
        using var document = PdfDocument.Open(original);
        var revision = Assert.Single(document.Structure.Revisions);
        Assert.Equal(eofEnd, revision.EofEndOffset);
        Assert.Equal(original.Length, revision.EndOffset);

        var builder = new PdfIncrementalUpdateBuilder(document);
        builder.AddObject(new StringToken("Added in the second revision"));
        var updated = builder.Build();
        using var reopened = PdfDocument.Open(updated);

        Assert.Equal((byte)'\n', updated[original.Length]);
        Assert.Collection(reopened.Structure.Revisions,
            first =>
            {
                Assert.Equal(eofEnd, first.EofEndOffset);
                Assert.Equal(original.Length + 1, first.EndOffset);
            },
            last => Assert.Equal(updated.Length, last.EndOffset));
    }
}
