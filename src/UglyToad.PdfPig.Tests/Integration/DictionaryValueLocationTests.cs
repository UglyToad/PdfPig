namespace UglyToad.PdfPig.Tests.Integration;

using System.Text;
using PdfPig.Core;
using PdfPig.Tokens;
using PdfPig.Writer;

public class DictionaryValueLocationTests
{
    private static readonly IndirectReference Field = new IndirectReference(4, 0);
    private static readonly IndirectReference Signature = new IndirectReference(5, 0);

    private static byte[] BuildPdf(string field, string signature = "null") => IntegrationHelpers.BuildPdf(
        "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [4 0 R] >> >>",
        "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
        "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] >>",
        field, signature);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void LocatesContentsInItsOwnSignatureObject(bool streamInput)
    {
        const string contents = "<00 FF\n0>";
        var pdf = BuildPdf("<< /FT /Sig /V 5 0 R >>",
            $"<< /Type /Sig /Other [<< /Contents {contents} >>] % /Contents <0000>\n" +
            $"/Con#74ents% padding\n{contents}/Reason (test) >>");
        using var stream = new MemoryStream(pdf);
        using var document = streamInput ? PdfDocument.Open(stream) : PdfDocument.Open(pdf);
        var structure = document.Structure;
        var owner = structure.GetObject(Signature);
        var position = structure.TokenScanner.CurrentPosition;

        var location = structure.LocateDictionaryValue(owner, NameToken.Contents);

        var expected = Encoding.ASCII.GetString(pdf).LastIndexOf(contents, StringComparison.Ordinal);
        Assert.Equal(((long)expected, (long)expected + contents.Length), location);
        Assert.Equal(position, structure.TokenScanner.CurrentPosition);
        var field = structure.GetObject(Field);
        Assert.Equal("5 0 R", Slice(pdf, structure.LocateDictionaryValue(field, NameToken.V)));
        Assert.Null(structure.LocateDictionaryValue(field, NameToken.V, NameToken.Contents));
    }

    [Fact]
    public void LocatesInheritedInlineValueInDeclaringField()
    {
        const string contents = @"(literal \(bytes\) (nested) \\)";
        var pdf = BuildPdf($"<< /FT /Sig /Kids [5 0 R] /V << /Contents {contents} >> >>",
            "<< /Parent 4 0 R /T (child) >>");
        using var document = PdfDocument.Open(pdf);
        var structure = document.Structure;
        var child = structure.GetObject(Signature);
        Assert.True(((DictionaryToken)child.Data).TryGet(NameToken.Parent, out IndirectReferenceToken reference));
        var parent = structure.GetObject(reference.Data);

        Assert.Null(structure.LocateDictionaryValue(child, NameToken.V, NameToken.Contents));
        Assert.Equal(contents, Slice(pdf, structure.LocateDictionaryValue(parent, NameToken.V, NameToken.Contents)));
    }

    [Fact]
    public void DistinguishesTwoOccurrencesOfTheSameReference()
    {
        var original = BuildPdf("<< /FT /Sig /V 5 0 R >>", "<< /Contents (same) >>");
        using var first = PdfDocument.Open(original);
        var update = new PdfIncrementalUpdateBuilder(first);
        update.ReplaceObject(Signature, first.Structure.GetObject(Signature).Data);
        var pdf = update.Build();
        using var document = PdfDocument.Open(pdf);
        var structure = document.Structure;
        var parts = structure.CrossReferenceTable.Parts;

        var current = structure.LocateDictionaryValue(structure.GetObject(Signature), NameToken.Contents);
        var previous = structure.LocateDictionaryValue(Signature, parts[1].ObjectOffsets[Signature], NameToken.Contents);

        Assert.Equal("(same)", Slice(pdf, current));
        Assert.Equal("(same)", Slice(pdf, previous));
        Assert.True(previous.Value.End <= original.Length);
        Assert.True(current.Value.Start >= original.Length);
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("[1 2 3 << /A (x) >> []]")]
    [InlineData("<< /A [1 0 R] >>")]
    [InlineData("(one(two)\n/three)")]
    [InlineData(@"(a\)b)")]
    [InlineData(@"(\()")]
    [InlineData("/A#20Name")]
    [InlineData("5 % comment\n 0 R")]
    [InlineData("-0.5")]
    [InlineData("+12")]
    [InlineData("0")]
    [InlineData("true")]
    [InlineData("false")]
    [InlineData("null")]
    public void IncludesOnlyTheValueAndItsDelimiters(string value)
    {
        var pdf = BuildPdf($"<< /V % leading comment\n {value}% trailing comment\n >>");
        using var document = PdfDocument.Open(pdf);
        var structure = document.Structure;
        var owner = structure.CrossReferenceTable.ObjectOffsets[Field];
        Assert.Equal(value, Slice(pdf, structure.LocateDictionaryValue(Field, owner, NameToken.V)));
    }

    [Theory]
    [InlineData("<< /V (first) /V (second) >>")]
    [InlineData("<< /Other (no V) >>")]
    [InlineData("<< /V <0x> >>")]
    [InlineData("<< /V <0x /W 1 >>")]
    [InlineData("<< /V (one(two)\r\n/three) >>")]
    [InlineData("<< /V (one\\)\r/three) >>")]
    [InlineData("<< /V (unclosed >>")]
    [InlineData("<< /V [1 2 >>")]
    [InlineData("<< /V 1")]
    [InlineData("<< /V () >> 2")]
    [InlineData("[ << /V (inside array) >> ]")]
    public void MissingAmbiguousOrMalformedValuesHaveNoRange(string dictionary)
    {
        var pdf = BuildPdf(dictionary);
        using var document = PdfDocument.Open(pdf);
        var structure = document.Structure;
        var offset = structure.CrossReferenceTable.ObjectOffsets[Field];
        var position = structure.TokenScanner.CurrentPosition;
        var location = structure.LocateDictionaryValue(Field, offset, NameToken.V);
        Assert.Null(location);
        Assert.Equal(position, structure.TokenScanner.CurrentPosition);
    }

    [Fact]
    public void RequiresTheExactOwnerHeaderAndAValidPath()
    {
        using var document = PdfDocument.Open(BuildPdf("<< /V 1 >>"));
        var structure = document.Structure;
        var field = structure.GetObject(Field);
        Assert.Null(structure.LocateDictionaryValue(Signature, field.Position, NameToken.V));
        Assert.Null(structure.LocateDictionaryValue(new IndirectReference(4, 1), field.Position, NameToken.V));
        Assert.Null(structure.LocateDictionaryValue(Field, XrefLocation.File(field.Position.Value1 - 1), NameToken.V));
        Assert.Null(structure.LocateDictionaryValue(Field, XrefLocation.File(long.MaxValue), NameToken.V));
        Assert.Throws<ArgumentException>(() => structure.LocateDictionaryValue(field));
        Assert.Throws<ArgumentException>(() => structure.LocateDictionaryValue(field, NameToken.V, null));
        Assert.Throws<ArgumentNullException>(() => structure.LocateDictionaryValue(field, null));
        Assert.Throws<ArgumentNullException>(() => structure.LocateDictionaryValue(null, NameToken.V));
    }

    [Fact]
    public void RejectsAnOffsetInTheMiddleOfAnObjectNumber()
    {
        var pdf = IntegrationHelpers.BuildPdf([
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] >>",
            .. Enumerable.Repeat("null", 10),
            "<< /V (value) >>"]);
        using var document = PdfDocument.Open(pdf);
        var structure = document.Structure;
        var offset = structure.GetObject(new IndirectReference(14, 0)).Position.Value1;

        Assert.Null(structure.LocateDictionaryValue(Field, XrefLocation.File(offset + 1), NameToken.V));
    }

    [Fact]
    public void ObjectStreamMembersHaveNoIndividualFileRange()
    {
        using var document = PdfDocument.Open(IntegrationHelpers.GetDocumentPath("Single Page Simple - from google drive.pdf"));
        var structure = document.Structure;
        var entry = structure.CrossReferenceTable.ObjectOffsets.First(x => x.Value.Type == XrefEntryType.ObjectStream);
        var location = structure.LocateDictionaryValue(structure.GetObject(entry.Key), NameToken.Type);
        Assert.Null(location);
    }

    [Fact]
    public void ReadsEntriesInAStreamDictionary()
    {
        const string data = "/V (payload)";
        var pdf = BuildPdf($"<< /V (dictionary) /Length {data.Length} >>\nstream\n{data}\nendstream");
        using var document = PdfDocument.Open(pdf);
        var owner = document.Structure.GetObject(Field);
        Assert.IsType<StreamToken>(owner.Data);
        Assert.Equal("(dictionary)", Slice(pdf, document.Structure.LocateDictionaryValue(owner, NameToken.V)));
    }

    [Fact]
    public void RestoresPositionWhenTheConfiguredDepthIsExceeded()
    {
        const int limit = 16;
        var pdf = BuildPdf($"<< /V {new string('[', limit)} 1 {new string(']', limit)} >>");
        using var document = PdfDocument.Open(pdf, new ParsingOptions { MaxStackDepth = limit });
        var structure = document.Structure;
        var position = structure.TokenScanner.CurrentPosition;
        Assert.Throws<PdfDocumentStackDepthException>(() =>
            structure.LocateDictionaryValue(Field, structure.CrossReferenceTable.ObjectOffsets[Field], NameToken.V));
        Assert.Equal(position, structure.TokenScanner.CurrentPosition);
        var catalog = structure.GetObject(new IndirectReference(1, 0));
        Assert.Equal("/Catalog", Slice(pdf, structure.LocateDictionaryValue(catalog, NameToken.Type)));
    }

    private static string Slice(byte[] bytes, (long Start, long End)? location)
    {
        Assert.True(location.HasValue);
        var (start, end) = location.Value;
        return Encoding.ASCII.GetString(bytes, (int)start, (int)(end - start));
    }
}
