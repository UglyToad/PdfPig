namespace UglyToad.PdfPig.Writer.Fonts
{
    using System;

    internal static class SimpleFontCharacter
    {
        /// <summary>
        /// The UTF-16 character of a code point a simple font writes. A simple font writes only the Basic Multilingual Plane.
        /// </summary>
        public static char Of(int codePoint)
        {
            ThrowIfNotWritable(codePoint);

            return (char)codePoint;
        }

        /// <summary>
        /// Throw, suggesting a composite font, for a code point a simple font cannot write.
        /// </summary>
        public static void ThrowIfNotWritable(int codePoint)
        {
            if (codePoint < 0 || codePoint > char.MaxValue)
            {
                throw new InvalidOperationException($"A simple font cannot write the character U+{codePoint:X}, which is outside the Basic Multilingual Plane." +
                                                    $" Use {nameof(PdfDocumentBuilder.AddCompositeTrueTypeFont)} to add the font as a composite font.");
            }
        }
    }
}
