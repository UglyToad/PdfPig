namespace UglyToad.PdfPig
{
    using Core;
    using Tokens;

    /// <summary>
    /// A resolved entry and its origin within a dictionary tree.
    /// </summary>
    public readonly struct PdfTreeValue
    {
        /// <summary>The resolved value.</summary>
        public IToken Token { get; }

        /// <summary>The node whose dictionary defines the entry, including when the entry is inherited.</summary>
        public PdfTreeNode Source { get; }

        /// <summary>The final indirect object containing the value, or null for an inline value.</summary>
        public IndirectReference? Reference { get; }

        internal PdfTreeValue(IToken token, PdfTreeNode source, IndirectReference? reference)
        {
            Token = token;
            Source = source;
            Reference = reference;
        }
    }
}
