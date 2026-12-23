namespace UglyToad.PdfPig
{
    using System;
    using System.Collections.Generic;
    using Content;
    using Core;
    using CrossReference;
    using Filters;
    using Parser.Parts;
    using System.Linq;
    using Tokenization.Scanner;
    using Tokens;

    /// <summary>
    /// Provides access to explore and retrieve the underlying PDF objects from the document.
    /// </summary>
    public class Structure
    {
        private readonly IInputBytes inputBytes;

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
            IInputBytes inputBytes,
            IReadOnlyList<PdfRevision> revisions)
        {
            this.inputBytes = inputBytes;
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

        /// <summary>
        /// Locate the original bytes of a value in this particular occurrence of an object's dictionary.
        /// Each name selects an entry in a directly nested dictionary. A final indirect reference
        /// selects the bytes of the reference itself.
        /// </summary>
        /// <param name="owner">The object containing the first dictionary, obtained from this document.</param>
        /// <param name="path">One or more dictionary keys, in order from the owner to the value.</param>
        /// <returns>Absolute start (inclusive) and end (exclusive) offsets, or null when no range can be established.</returns>
        public (long Start, long End)? LocateDictionaryValue(ObjectToken owner, params NameToken[] path)
        {
            if (owner is null)
            {
                throw new ArgumentNullException(nameof(owner));
            }

            return LocateDictionaryValue(owner.Number, owner.Position, path);
        }

        /// <summary>
        /// Locate a dictionary value in the object occurrence identified by its reference and location.
        /// An earlier cross-reference part can identify an older occurrence of the same reference.
        /// </summary>
        /// <param name="owner">The expected object number and generation.</param>
        /// <param name="location">The owner's absolute file position or object stream location in this document.</param>
        /// <param name="path">One or more direct dictionary keys. Intermediate references are never followed.</param>
        /// <returns>
        /// Absolute start (inclusive) and end (exclusive) offsets, including delimiters.
        /// Object stream members and missing, ambiguous or malformed paths return null.
        /// </returns>
        public (long Start, long End)? LocateDictionaryValue(IndirectReference owner, XrefLocation location, params NameToken[] path)
        {
            if (path is null)
            {
                throw new ArgumentNullException(nameof(path));
            }

            if (path.Length == 0 || Array.IndexOf(path, null) >= 0)
            {
                throw new ArgumentException("Provide at least one dictionary key and no null keys.", nameof(path));
            }

            if (location.Type != XrefEntryType.File || location.Value1 < 0 || location.Value1 >= inputBytes.Length)
            {
                return null;
            }

            var position = inputBytes.CurrentOffset;
            try
            {
                inputBytes.Seek(location.Value1);
                return new DictionaryValueLocator(inputBytes, TokenScanner.StackDepthGuard, path).Locate(owner);
            }
            finally
            {
                inputBytes.Seek(position);
            }
        }
    }
}
