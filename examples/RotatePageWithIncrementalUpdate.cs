namespace UglyToad.Examples
{
    using System;
    using System.IO;
    using PdfPig;
    using PdfPig.Tokens;
    using PdfPig.Writer;

    internal static class RotatePageWithIncrementalUpdate
    {
        public static void Run(string filePath)
        {
            using var document = PdfDocument.Open(filePath);

            // The node of a page in the page tree has the reference of the page object, without reading the page.
            var node = document.Structure.Catalog.GetPageNode(1);

            // A page without its own /Rotate inherits it from the nodes above it.
            var rotation = 0;
            for (var current = node; current is not null; current = current.Parent)
            {
                if (current.NodeDictionary.TryGet(NameToken.Rotate, document.Structure.TokenScanner, out NumericToken? value))
                {
                    rotation = value.Int;
                    break;
                }
            }

            // The original bytes stay unchanged, the update only appends the replaced page object.
            var builder = new PdfIncrementalUpdateBuilder(document);
            builder.ReplaceObject(node.Reference, node.NodeDictionary.With(NameToken.Rotate, new NumericToken((rotation + 90) % 360)));

            var fileBytes = builder.Build();

            try
            {
                var location = AppDomain.CurrentDomain.BaseDirectory;
                var output = Path.Combine(location, "outputWithRotatedPage.pdf");
                File.WriteAllBytes(output, fileBytes);
                Console.WriteLine($"File output to: {output}");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Failed to write output to file due to error: {ex}.");
            }
        }
    }
}
