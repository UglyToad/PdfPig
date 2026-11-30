namespace UglyToad.PdfPig.Tests.Integration
{
    using UglyToad.PdfPig.Core;
    using UglyToad.PdfPig.Tokens;

    public class PdfTreeTests
    {
        private static readonly PdfTreeRules Rules = new PdfTreeRules(_ => NameToken.Kids, [NameToken.V]);

        [Fact]
        public void TraversesBreadthFirstAndUsesFirstAcceptedPathForSharedChildren()
        {
            using var document = OpenTree(
                "<< /Kids 5 0 R /V (root) /T (root name) >>",
                "[6 0 R 7 0 R 6 0 R]",
                "<< /Kids [8 0 R] /V (left) >>",
                "<< /Kids [8 0 R 9 0 R] >>",
                "<< /Kids [4 0 R] >>",
                "<< >>");
            var nodes = document.Structure.EnumerateTree(Root, Rules).ToArray();

            Assert.Equal(new long?[] { 4, 6, 7, 8, 9 }, nodes.Select(n => n.Reference?.ObjectNumber));
            Assert.Equal(new[] { true, true, true, true, false }, nodes.Select(n => n.HasChildren));
            Assert.True(nodes[3].TryGetValue(NameToken.V, out var left));
            Assert.Equal("left", Assert.IsType<StringToken>(left.Token).Data);
            Assert.Same(nodes[1], left.Source);
            Assert.Null(left.Reference);
            Assert.False(nodes[3].TryGetValue(NameToken.T, out _));
            Assert.False(nodes[3].Dictionary.ContainsKey(NameToken.V));

            var subtree = nodes[1].EnumerateSubtree().ToArray();
            Assert.Equal(new long?[] { 6, 8 }, subtree.Select(n => n.Reference?.ObjectNumber));
            Assert.True(nodes[2].EnumerateSubtree().First().TryGetValue(NameToken.V, out var inherited));
            Assert.Same(nodes[0], inherited.Source);
            var fresh = document.Structure.EnumerateTree(nodes[2].Dictionary, Rules).First();
            Assert.False(fresh.TryGetValue(NameToken.V, out _));
        }

        [Fact]
        public void StartingFromAResolvedDictionaryOrObjectVisitsTheRootOnce()
        {
            using var document = OpenTree("<< /Kids [4 0 R] >>");
            var obj = document.Structure.GetObject(Root.Data);
            var direct = Assert.Single(document.Structure.EnumerateTree(obj.Data, Rules));
            var indirect = Assert.Single(document.Structure.EnumerateTree(obj, Rules));
            Assert.True(direct.HasChildren);
            Assert.Null(direct.Reference);
            Assert.Equal(Root.Data, indirect.Reference);
        }

        [Fact]
        public void ResolvesAliasesAndKeepsIndependentInlineNodes()
        {
            using var document = OpenTree("<< /Kids [5 0 R 6 0 R << /V 7 0 R >> << /V 7 0 R >>] >>",
                "6 0 R", "<< /V 7 0 R >>", "8 0 R", "<< /Type /Example >>");
            var nodes = document.Structure.EnumerateTree(Root, Rules).Skip(1).ToArray();

            Assert.Equal(3, nodes.Length);
            Assert.Equal(6, nodes[0].Reference?.ObjectNumber);
            Assert.Null(nodes[1].Reference);
            Assert.Null(nodes[2].Reference);
            foreach (var node in nodes)
            {
                Assert.True(node.TryGetValue(NameToken.V, out var value));
                Assert.IsType<DictionaryToken>(value.Token);
                Assert.Equal(8, value.Reference?.ObjectNumber);
                Assert.Same(node, value.Source);
            }
        }

        [Fact]
        public void AppliesCustomRulesToLocalDictionariesAndKeepsArrayOrder()
        {
            var rules = new PdfTreeRules(d => d.ContainsKey(NameToken.Fields) ? NameToken.Fields : NameToken.Kids,
                isChild: (_, parent, child, _) => parent.ContainsKey(NameToken.Fields) || child.ContainsKey(NameToken.T));
            using var document = OpenTree("<< /Fields [5 0 R] >>",
                "<< /Kids [<< >> << /T (last) >>] >>");
            var nodes = document.Structure.EnumerateTree(Root, rules).ToArray();

            Assert.Equal(3, nodes.Length);
            Assert.True(nodes[2].TryGetValue(NameToken.T, out var name));
            Assert.Equal("last", Assert.IsType<StringToken>(name.Token).Data);
            Assert.False(nodes[2].HasChildren);
        }

        [Theory]
        [InlineData("<< /Kids 17 >>")]
        [InlineData("<< /Kids [42] >>")]
        [InlineData("<< /Kids [99 0 R] >>")]
        [InlineData("<< /Kids 5 0 R >>")]
        public void ReportsMalformedChildArraysAndReferences(string root)
        {
            using var document = OpenTree(root, "5 0 R");
            Assert.Throws<PdfDocumentFormatException>(() => document.Structure.EnumerateTree(Root, Rules).ToArray());
        }

        [Fact]
        public void MissingOrNullLocalValueInheritsAndAbsentChildrenMakeALeaf()
        {
            using var document = OpenTree("<< /V (root) /Kids [5 0 R] >>", "<< /V null /Kids null >>");
            var leaf = document.Structure.EnumerateTree(Root, Rules).Last();
            Assert.False(leaf.HasChildren);
            Assert.True(leaf.TryGetValue(NameToken.V, out var value));
            Assert.Equal(4, value.Source.Reference?.ObjectNumber);
        }

        [Fact]
        public void AcroFormKeepsTerminalFieldsAndTheOriginsOfSharedValues()
        {
            using var document = OpenTree(
                "<< /Fields 5 0 R >>",
                "[6 0 R 11 0 R]",
                "<< /FT 12 0 R /T (group) /V << /Type /Sig >> /Kids [7 0 R 8 0 R 9 0 R 10 0 R] >>",
                "<< /T (A) >>",
                "<< /Subtype /Widget /T (B) >>",
                "<< /Subtype /Widget /V 13 0 R >>",
                "<< /Subtype /Widget /FT /Tx >>",
                "<< /FT /Sig /V << /Type /Sig >> /Kids [14 0 R 15 0 R] >>",
                "/Sig",
                "<< /Type /Sig >>",
                "<< /Subtype /Widget /Parent 11 0 R >>",
                "<< /Subtype 16 0 R >>",
                "/Widget");
            var nodes = document.Structure.EnumerateTree(Root, PdfTreeRules.AcroForm).ToArray();
            Assert.Equal(new long?[] { 4, 6, 11, 7, 8, 9, 10 }, nodes.Select(n => n.Reference?.ObjectNumber));
            var signatures = nodes.Where(n => !n.HasChildren &&
                n.TryGetValue(NameToken.Ft, out var type) && NameToken.Sig.Equals(type.Token)).ToArray();
            Assert.Equal(new long?[] { 11, 7, 8, 9 }, signatures.Select(n => n.Reference?.ObjectNumber));

            var values = signatures.Select(n =>
            {
                Assert.True(n.TryGetValue(NameToken.V, out var value));
                return value;
            }).ToArray();
            Assert.Equal(new long?[] { 11, 6, 6, 13 },
                values.Select(v => (v.Reference ?? v.Source.Reference)?.ObjectNumber));
            Assert.False(signatures[3].TryGetValue(NameToken.T, out _));
        }

        [Fact]
        public void AcroFormInheritsTextAttributesAndKeepsNamesAndActionsLocal()
        {
            using var document = OpenTree("<< /Fields [5 0 R] /DA (default) >>",
                "<< /FT /Tx /Ff 1 /DV (text) /MaxLen 12 /Q 2 /T (parent) /AA << >> /Kids [6 0 R] >>",
                "<< /Ff 2 >>");
            var leaf = document.Structure.EnumerateTree(Root, PdfTreeRules.AcroForm).Last();
            foreach (var key in new[] { NameToken.Ft, NameToken.Dv, NameToken.MaxLen, NameToken.Q })
            {
                Assert.True(leaf.TryGetValue(key, out var value));
                Assert.Equal(5, value.Source.Reference?.ObjectNumber);
            }

            Assert.True(leaf.TryGetValue(NameToken.Da, out var appearance));
            Assert.Equal(4, appearance.Source.Reference?.ObjectNumber);
            Assert.True(leaf.TryGetValue(NameToken.Ff, out var flags));
            Assert.Same(leaf, flags.Source);
            Assert.False(leaf.TryGetValue(NameToken.T, out _));
            Assert.False(leaf.TryGetValue(NameToken.Aa, out _));
        }

        [Theory]
        [InlineData("<< /Fields [<< /FT /Tx >>] >>")]
        [InlineData("<< /Fields [5 0 R] >>")]
        public void AcroFormRequiresIndirectFieldEntries(string root)
        {
            using var document = OpenTree(root, "<< /Kids [<< /Subtype /Widget >>] >>");
            Assert.Throws<PdfDocumentFormatException>(() =>
                document.Structure.EnumerateTree(Root, PdfTreeRules.AcroForm).ToArray());
        }

        private static IndirectReferenceToken Root => new IndirectReferenceToken(new IndirectReference(4, 0));

        private static PdfDocument OpenTree(params string[] objects)
        {
            return PdfDocument.Open(TestPdfBuilder.BuildPdf([
                "<< /Type /Catalog /Pages 2 0 R /AcroForm 4 0 R >>",
                "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
                "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] >>",
                .. objects]));
        }
    }
}
