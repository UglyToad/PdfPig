namespace UglyToad.PdfPig.Fonts.TrueType.Subsetting
{
    using System.Collections.Generic;
    using System.Linq;

    /// <summary>
    /// A new encoding to create for the subsetted TrueType file.
    /// </summary>
    public class TrueTypeSubsetEncoding
    {
        /// <summary>
        /// The characters to include in the subset in order where index is the character code.
        /// </summary>
        /// <remarks>
        /// A code point outside the Basic Multilingual Plane appears here as U+FFFD; <see cref="CodePoints"/> holds it whole.
        /// </remarks>
        public IReadOnlyList<char> Characters { get; }

        /// <summary>
        /// The Unicode code points to include in the subset in order where index is the character code. Unlike
        /// <see cref="Characters"/> these can be outside the Basic Multilingual Plane.
        /// </summary>
        public IReadOnlyList<int> CodePoints { get; }

        /// <summary>
        /// Create a new <see cref="TrueTypeSubsetEncoding"/>.
        /// </summary>
        public TrueTypeSubsetEncoding(IReadOnlyList<char> characters)
        {
            Characters = characters;
            CodePoints = characters.Select(x => (int)x).ToArray();
        }

        /// <summary>
        /// Create a new <see cref="TrueTypeSubsetEncoding"/> from Unicode code points, which can be outside the Basic
        /// Multilingual Plane.
        /// </summary>
        public TrueTypeSubsetEncoding(IReadOnlyList<int> codePoints)
        {
            CodePoints = codePoints;
            Characters = codePoints.Select(x => x <= char.MaxValue ? (char)x : '\uFFFD').ToArray();
        }
    }
}