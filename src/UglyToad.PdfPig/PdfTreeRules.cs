namespace UglyToad.PdfPig
{
    using System;
    using System.Collections.Generic;
    using Core;
    using Parser.Parts;
    using Tokens;

    /// <summary>
    /// Describes the child arrays and inheritable entries of a PDF dictionary tree.
    /// </summary>
    public sealed class PdfTreeRules
    {
        /// <summary>Tests a resolved child dictionary before it inherits any entries.</summary>
        /// <param name="structure">The document structure, for resolving local entries if needed.</param>
        /// <param name="parent">The original parent dictionary.</param>
        /// <param name="candidate">The original child dictionary.</param>
        /// <param name="reference">The final indirect reference to the child, or null for an inline dictionary.</param>
        public delegate bool ChildFilter(Structure structure, DictionaryToken parent, DictionaryToken candidate,
            IndirectReference? reference);

        /// <summary>
        /// Follows the fields of an AcroForm dictionary and their kids. Standalone widget annotations
        /// are excluded. Reads the common inheritable field entries FT, Ff, V and DV, the variable text
        /// entries DA and Q, the text field entry MaxLen, and the button field entry Opt.
        /// Partial field names remain local.
        /// </summary>
        public static PdfTreeRules AcroForm { get; } = new PdfTreeRules(
            dictionary => dictionary.ContainsKey(NameToken.Fields) ? NameToken.Fields : NameToken.Kids,
            [NameToken.Ft, NameToken.Ff, NameToken.V, NameToken.Dv, NameToken.Da, NameToken.Q, NameToken.MaxLen, NameToken.Opt],
            IsFormField, deferParentedFields: true);

        private readonly HashSet<NameToken> inheritableKeys;

        internal Func<DictionaryToken, NameToken?> GetChildrenKey { get; }
        internal ChildFilter? IsChild { get; }
        internal bool DeferParentedFields { get; }

        /// <param name="getChildrenKey">Selects the child array key from the original node dictionary, or null for a leaf.</param>
        /// <param name="inheritableKeys">Entries for which a missing value is looked up in the nearest ancestor.</param>
        /// <param name="isChild">Optional filter applied to each child before it is visited.</param>
        public PdfTreeRules(Func<DictionaryToken, NameToken?> getChildrenKey,
            IEnumerable<NameToken>? inheritableKeys = null, ChildFilter? isChild = null)
            : this(getChildrenKey, inheritableKeys, isChild, deferParentedFields: false)
        {
        }

        internal PdfTreeRules(Func<DictionaryToken, NameToken?> getChildrenKey,
            IEnumerable<NameToken>? inheritableKeys, ChildFilter? isChild, bool deferParentedFields)
        {
            GetChildrenKey = getChildrenKey ?? throw new ArgumentNullException(nameof(getChildrenKey));
            this.inheritableKeys = inheritableKeys is null ? [] : new HashSet<NameToken>(inheritableKeys);
            IsChild = isChild;
            DeferParentedFields = deferParentedFields;
        }

        internal bool IsInheritable(NameToken key) => inheritableKeys.Contains(key);

        private static bool IsFormField(Structure structure, DictionaryToken parent, DictionaryToken candidate,
            IndirectReference? reference)
        {
            if (!reference.HasValue)
            {
                throw new PdfDocumentFormatException("An AcroForm field array must contain indirect references.");
            }

            // Fields contains root fields. Kids can also contain a field's separate widget annotations.
            if (parent.ContainsKey(NameToken.Fields) || candidate.ContainsKey(NameToken.T) ||
                candidate.ContainsKey(NameToken.Ft) || candidate.ContainsKey(NameToken.V))
            {
                return true;
            }

            return !candidate.TryGet(NameToken.Subtype, out var subtype) ||
                !NameToken.Widget.Equals(DirectObjectFinder.Resolve(subtype, structure.TokenScanner, out _));
        }
    }
}
