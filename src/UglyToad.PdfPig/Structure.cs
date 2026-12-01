namespace UglyToad.PdfPig
{
    using System;
    using System.Collections.Generic;
    using Content;
    using Core;
    using CrossReference;
    using Filters;
    using System.Linq;
    using Parser.Parts;
    using Tokenization.Scanner;
    using Tokens;

    /// <summary>
    /// Provides access to explore and retrieve the underlying PDF objects from the document.
    /// </summary>
    public class Structure
    {
        /// <summary>
        /// The root of the document's hierarchy providing access to the page tree as well as other information.
        /// </summary>
        public Catalog Catalog { get; }
        
        /// <summary>
        /// The xref table of the document. Contains objects from all parsed xref tables.
        /// </summary>
        public CrossReferenceTable CrossReferenceTable { get; }
        
        /// <summary>
        /// The trailer dictionary of the document. Contains most bottom trailer
        /// </summary>
        public TrailerDictionary Trailer { get; }
        
        /// <summary>
        /// The offset of the most recent cross-reference table or stream, the one startxref points to.
        /// An incremental update refers to it in its Prev entry.
        /// </summary>
        public long XrefOffset { get; }

        /// <summary>
        /// Provides access to tokenization capabilities for objects by object number.
        /// This is the document-level token scanner used to dereference indirect object references.
        /// </summary>
        public IPdfTokenScanner TokenScanner { get; }

        /// <summary>
        /// Provides access to the filter provider this document was parsed with.
        /// </summary>
        public ILookupFilterProvider FilterProvider { get; }

        internal Structure(
            Catalog catalog,
            IPdfTokenScanner scanner,
            ILookupFilterProvider filterProvider,
            TrailerDictionary trailer,
            CrossReferenceTable xrefTable)
        {
            Trailer = trailer ?? throw new ArgumentNullException(nameof(trailer));
            Catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
            TokenScanner = scanner ?? throw new ArgumentNullException(nameof(scanner));
            FilterProvider = filterProvider ?? throw new ArgumentNullException(nameof(filterProvider));
            CrossReferenceTable = xrefTable ?? throw new ArgumentNullException(nameof(xrefTable));

            if (CrossReferenceTable.Parts.Count > 0)
            {
                // The parts are listed from startxref along the Prev entries, the most recent first,
                // or in file order if a brute-force search found them.
                XrefOffset = CrossReferenceTable.IsBruteForced
                    ? CrossReferenceTable.Parts.Last().Offset
                    : CrossReferenceTable.Parts[0].Offset;
            }
        }

        /// <summary>
        /// Enumerates a dictionary, dictionary object or reference to one, including the root, in breadth-first order.
        /// Children retain array order. Shared indirect nodes and inline entries of shared indirect arrays use the
        /// first accepted path. Rules with deferParentedFields enabled (including AcroForm) defer Fields entries
        /// with a Parent entry until after the ordinary traversal. A PDF null or undefined root yields no nodes.
        /// Inheritance starts at the supplied root. To retain the
        /// context of a previously visited node, use <see cref="PdfTreeNode.EnumerateSubtree"/>.
        /// Enumerate and read values while the document is open.
        /// </summary>
        public IEnumerable<PdfTreeNode> EnumerateTree(IToken root, PdfTreeRules rules)
        {
            if (root is null)
            {
                throw new ArgumentNullException(nameof(root));
            }
            if (rules is null)
            {
                throw new ArgumentNullException(nameof(rules));
            }

            var resolved = DirectObjectFinder.Resolve(root, TokenScanner, out var reference);
            return resolved switch
            {
                NullToken => Array.Empty<PdfTreeNode>(),
                DictionaryToken dictionary => new PdfTreeNode(this, rules, dictionary, reference).EnumerateSubtree(),
                _ => throw new PdfDocumentFormatException("Expected a dictionary as a tree node.")
            };
        }

        /// <summary>
        /// Retrieve the tokenized object with the specified object reference number.
        /// </summary>
        /// <param name="reference">The object reference number.</param>
        /// <returns>The tokenized PDF object from the file.</returns>
        public ObjectToken GetObject(IndirectReference reference)
        {
            return TokenScanner.Get(reference) ?? throw new InvalidOperationException($"Could not find the object with reference: {reference}.");
        }
    }
}
