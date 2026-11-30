namespace UglyToad.PdfPig
{
    using System;
    using Content;
    using Core;
    using CrossReference;
    using Filters;
    using System.Linq;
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
        /// The original save and its incremental updates, oldest first. An empty list means the
        /// revision history could not be established from the cross-reference chain.
        /// Individual revisions can have an unconfirmed end offset.
        /// </summary>
        public IReadOnlyList<PdfRevision> Revisions { get; }
        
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
            CrossReferenceTable xrefTable,
            IReadOnlyList<PdfRevision> revisions)
        {
            Trailer = trailer ?? throw new ArgumentNullException(nameof(trailer));
            Catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
            TokenScanner = scanner ?? throw new ArgumentNullException(nameof(scanner));
            FilterProvider = filterProvider ?? throw new ArgumentNullException(nameof(filterProvider));
            CrossReferenceTable = xrefTable ?? throw new ArgumentNullException(nameof(xrefTable));
            Revisions = revisions;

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
