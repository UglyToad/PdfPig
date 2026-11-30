namespace UglyToad.PdfPig
{
    using System;
    using System.Collections.Generic;
    using Core;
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

        private readonly HashSet<NameToken> inheritableKeys;

        internal Func<DictionaryToken, NameToken?> GetChildrenKey { get; }
        internal ChildFilter? IsChild { get; }

        /// <param name="getChildrenKey">Selects the child array key from the original node dictionary, or null for a leaf.</param>
        /// <param name="inheritableKeys">Entries for which a missing value is looked up in the nearest ancestor.</param>
        /// <param name="isChild">Optional filter applied to each child before it is visited.</param>
        public PdfTreeRules(Func<DictionaryToken, NameToken?> getChildrenKey,
            IEnumerable<NameToken>? inheritableKeys = null, ChildFilter? isChild = null)
        {
            GetChildrenKey = getChildrenKey ?? throw new ArgumentNullException(nameof(getChildrenKey));
            this.inheritableKeys = inheritableKeys is null ? [] : new HashSet<NameToken>(inheritableKeys);
            IsChild = isChild;
        }

        internal bool IsInheritable(NameToken key) => inheritableKeys.Contains(key);
    }
}
