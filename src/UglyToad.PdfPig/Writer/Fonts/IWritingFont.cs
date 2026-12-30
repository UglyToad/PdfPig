namespace UglyToad.PdfPig.Writer.Fonts
{
    using System.Collections.Generic;
    using Core;
    using Tokens;

    internal interface IWritingFont
    {
        bool HasWidths { get; }

        string Name { get; }

        /// <summary>
        /// Gets the bounding box of the glyph for a Unicode code point, which may be outside the Basic Multilingual Plane.
        /// </summary>
        bool TryGetBoundingBox(int codePoint, out PdfRectangle boundingBox);

        /// <summary>
        /// Gets the advance width of the glyph for a Unicode code point, which may be outside the Basic Multilingual Plane.
        /// </summary>
        bool TryGetAdvanceWidth(int codePoint, out double width);

        TransformationMatrix GetFontMatrix();

        IndirectReferenceToken WriteFont(IPdfStreamWriter writer, IndirectReferenceToken? reservedIndirect = null);

        /// <summary>
        /// Adds the character code which selects the glyph for the character to the bytes of a string shown by a text operator.
        /// </summary>
        void AppendCharacterCode(int codePoint, List<byte> textBytes);
    }
}