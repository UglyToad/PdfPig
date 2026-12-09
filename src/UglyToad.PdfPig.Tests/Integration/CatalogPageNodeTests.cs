namespace UglyToad.PdfPig.Tests.Integration
{
    using PdfPig.Core;
    using PdfPig.Tokens;
    using PdfPig.Writer;

    public class CatalogPageNodeTests
    {
        // Pages 1 and 2 are in a nested pages node that sets /Rotate, page 3 is a kid of the root, page 4 is nested again.
        private static readonly byte[] NestedPageTree = IntegrationHelpers.BuildPdf(
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R 6 0 R 7 0 R] /Count 4 >>",
            "<< /Type /Pages /Parent 2 0 R /Kids [4 0 R 5 0 R] /Count 2 /Rotate 90 >>",
            "<< /Type /Page /Parent 3 0 R /MediaBox [0 0 100 100] >>",
            "<< /Type /Page /Parent 3 0 R /MediaBox [0 0 200 200] >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 300 300] >>",
            "<< /Type /Pages /Parent 2 0 R /Kids [8 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 7 0 R /MediaBox [0 0 400 400] >>");

        [Theory]
        [InlineData(1, 4, 3)]
        [InlineData(2, 5, 3)]
        [InlineData(3, 6, 2)]
        [InlineData(4, 8, 7)]
        public void PageNodeHasTheReferenceOfThePageObject(int pageNumber, int objectNumber, int parentObjectNumber)
        {
            using var document = PdfDocument.Open(NestedPageTree);

            var node = document.Structure.Catalog.GetPageNode(pageNumber);

            Assert.True(node.IsPage);
            Assert.Equal(pageNumber, node.PageNumber);
            Assert.Equal(new IndirectReference(objectNumber, 0), node.Reference);
            Assert.Equal(new IndirectReference(parentObjectNumber, 0), node.Parent?.Reference);
        }

        [Fact]
        public void PageReplacedThroughItsNodeIsChangedInTheUpdate()
        {
            byte[] updated;
            using (var document = PdfDocument.Open(NestedPageTree))
            {
                var node = document.Structure.Catalog.GetPageNode(2);
                var inherited = Assert.IsType<NumericToken>(node.Parent?.NodeDictionary.Data[NameToken.Rotate.Data]);

                var builder = new PdfIncrementalUpdateBuilder(document);
                builder.ReplaceObject(node.Reference, node.NodeDictionary.With(NameToken.Rotate, new NumericToken(inherited.Int + 90)));
                updated = builder.Build();
            }

            using var updatedDocument = PdfDocument.Open(updated);
            Assert.Equal(new IndirectReference(5, 0), updatedDocument.Structure.Catalog.GetPageNode(2).Reference);
            Assert.Equal(180, updatedDocument.GetPage(2).Rotation.Value);
            Assert.Equal(90, updatedDocument.GetPage(1).Rotation.Value);
            Assert.Equal(0, updatedDocument.GetPage(3).Rotation.Value);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(5)]
        public void PageNumberOutsideTheDocumentThrows(int pageNumber)
        {
            using var document = PdfDocument.Open(NestedPageTree);

            Assert.Throws<ArgumentOutOfRangeException>(() => document.Structure.Catalog.GetPageNode(pageNumber));
        }
    }
}
