namespace UglyToad.PdfPig.PdfFonts.Simple
{    
    using System.Collections.Generic;
    using System.Diagnostics.CodeAnalysis;
    using Cmap;
    using Composite;
    using Core;
    using Fonts;
    using Fonts.Encodings;
    using Tokens;

    internal class Type3Font : IType3Font
    {
        private readonly PdfRectangle boundingBox;
        private readonly TransformationMatrix fontMatrix;
        private readonly double ascent;
        private readonly double descent;
        private readonly Encoding encoding;
        private readonly int firstChar;
        private readonly int lastChar;
        private readonly double[] widths;
        private readonly ToUnicodeCMap toUnicodeCMap;
        private readonly IReadOnlyDictionary<string, StreamToken>? charProcs;
        private readonly Dictionary<int, CharacterBoundingBox> boundingBoxCache = new();
        private readonly Dictionary<int, string?> unicodeFromNameCache = new();

        /// <summary>
        /// Type 3 fonts are usually unnamed.
        /// </summary>
        public NameToken Name { get; }

        public bool IsVertical { get; } = false;

        public FontDetails Details { get; }

        /// <inheritdoc/>
        public DictionaryToken? Type3Resources { get; }

        public Type3Font(NameToken name, PdfRectangle boundingBox, TransformationMatrix fontMatrix,
            Encoding encoding, int firstChar, int lastChar, double[] widths,
            CMap toUnicodeCMap, IReadOnlyDictionary<string, StreamToken>? charProcs,
            DictionaryToken? resources)
        {
            Name = name;

            this.boundingBox = boundingBox;
            this.fontMatrix = fontMatrix;
            this.encoding = encoding;
            this.firstChar = firstChar;
            this.lastChar = lastChar;
            this.widths = widths;
            this.toUnicodeCMap = new ToUnicodeCMap(toUnicodeCMap);
            this.charProcs = charProcs;
            Type3Resources = resources;
            Details = FontDetails.GetDefault(name?.Data);

            // Assumption is ZapfDingbats is not possible here. We need to change the behaviour if not the case
            System.Diagnostics.Debug.Assert(!(encoding is ZapfDingbatsEncoding || Details.Name.Contains("ZapfDingbats")));
            descent = ComputeDescent();
            ascent = ComputeAscent();
        }

        private double ComputeDescent()
        {
            return 0;
        }

        private double ComputeAscent()
        {
            return fontMatrix.TransformY(boundingBox.Top);
        }

        public int ReadCharacterCode(IInputBytes bytes, out int codeLength)
        {
            codeLength = 1;
            return bytes.CurrentByte;
        }

        public bool TryGetUnicode(int characterCode, [NotNullWhen(true)] out string? value)
        {
            value = null;

            if (toUnicodeCMap.CanMapToUnicode && toUnicodeCMap.TryGet(characterCode, out value))
            {
                return true;
            }

            if (encoding is null)
            {
                return false;
            }

            if (unicodeFromNameCache.TryGetValue(characterCode, out value))
            {
                return value is not null;
            }

            var name = encoding.GetName(characterCode);

            // Type 3 glyph names are only keys into CharProcs (ISO 32000-1:2008, 9.6.6.3), so the number in
            // a "cNNN" name is not a Unicode value and the cNNN rule of GlyphList does not apply. Producers
            // use these names as the character code in hexadecimal (/C43 for 0x43, 'C') or as a counter in
            // order of first use (/c1, /c2, ...). When no method yields a Unicode value the reader may choose
            // one (9.10.2): the character code is used.
            if (HasCNumberComponent(name))
            {
                value = ((char)characterCode).ToString();
            }
            else
            {
                TryGetUnicodeFromGlyphName(name, out value);
            }

            unicodeFromNameCache[characterCode] = value;

            return value is not null;
        }

        /// <summary>
        /// Resolves a glyph name to Unicode using the Adobe Glyph List (ISO 32000-1:2008, 9.10.2).
        /// A name that maps to an empty string, such as /df_14_ or /Century_Expanded33 whose components
        /// are all unknown, is unresolved, so the character code is used instead.
        /// </summary>
        private static bool TryGetUnicodeFromGlyphName(string name, [NotNullWhen(true)] out string? value)
        {
            value = null;

            if (string.IsNullOrEmpty(name) || name == GlyphList.NotDefined)
            {
                return false;
            }

            string? result;
            try
            {
                result = GlyphList.AdobeGlyphList.NameToUnicode(name);
            }
            catch
            {
                // Malformed names, e.g. uniD800.
                return false;
            }

            if (string.IsNullOrEmpty(result))
            {
                return false;
            }

            value = result;
            return true;
        }

        // AGL: only the part before the first period is relevant, then components are split on underscores.
        private static string[] GetGlyphNameComponents(string name)
        {
            var dot = name.IndexOf('.');
            var baseName = dot > 0 ? name.Substring(0, dot) : name;
            return baseName.Split('_');
        }

        // True when any component of the glyph name is a cNNN name, e.g. c65, c65.alt or a_c66.
        private static bool HasCNumberComponent(string name)
        {
            foreach (var component in GetGlyphNameComponents(name))
            {
                if (IsCNumberName(component))
                {
                    return true;
                }
            }

            return false;
        }

        // Matches "c" or "C" followed by decimal or hexadecimal digits, e.g. c1, C117 or C2f.
        // No Adobe Glyph List name has this form.
        private static bool IsCNumberName(string component)
        {
            if (component.Length < 2 || (component[0] != 'c' && component[0] != 'C'))
            {
                return false;
            }

            for (var i = 1; i < component.Length; i++)
            {
                var c = component[i];
                var isHexDigit = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');
                if (!isHexDigit)
                {
                    return false;
                }
            }

            return true;
        }

        private double GetWidth(int characterCode)
        {
            var widthIndex = characterCode - firstChar;

            if (widthIndex >= 0 && widthIndex < widths.Length)
            {
                return widths[widthIndex];
            }
            
            return boundingBox.Width;
        }

        public CharacterBoundingBox GetBoundingBox(int characterCode)
        {
            if (boundingBoxCache.TryGetValue(characterCode, out var cached))
            {
                return cached;
            }

            var characterBoundingBox = GetBoundingBoxInGlyphSpace(characterCode);

            characterBoundingBox = fontMatrix.Transform(characterBoundingBox);

            var width = fontMatrix.TransformX(GetWidth(characterCode));

            var result = new CharacterBoundingBox(characterBoundingBox, width);
            boundingBoxCache[characterCode] = result;
            return result;
        }

        private PdfRectangle GetBoundingBoxInGlyphSpace(int characterCode)
        {
            if (characterCode < firstChar || characterCode > lastChar)
            {
                // The code is outside the Widths array range. This is legal: a content
                // stream may show codes (e.g. space, 32) that the font does not define a
                // glyph for. Such codes have no glyph to paint (no CharProc), so report an
                // empty bounding box rather than throwing. The advance width still comes
                // from GetWidth, which falls back to the FontBBox width for these codes.
                return new PdfRectangle(0, 0, boundingBox.Right, 0);
            }

            // The CharProc's d1 operator would declare a precise per-glyph
            // bbox, but parsing it requires running the CharProc stream which
            // this class does not do. Use the font-level FontBBox as the
            // upper bound for any glyph in this font.
            double width = GetWidth(characterCode);

            double left = boundingBox.Left;
            double right = boundingBox.Right;

            // If the advance width exceeds the FontBBox right edge (common
            // for d0 charprocs that only declare an advance), widen the
            // rectangle so paint up to the advance edge is covered.
            if (width > right)
            {
                right = width;
            }

            if (left > 0)
            {
                left = 0;
            }

            return new PdfRectangle(left, boundingBox.Bottom, right, boundingBox.Top);
        }

        public TransformationMatrix GetFontMatrix()
        {
            return fontMatrix;
        }

        public double GetDescent()
        {
            return descent;
        }

        public double GetAscent()
        {
            return ascent;
        }

        /// <summary>
        /// <inheritdoc/>
        /// <para>Type 3 fonts do not use vector paths. Always returns <c>false</c>.</para>
        /// </summary>
        public bool TryGetPath(int characterCode, [NotNullWhen(true)] out IReadOnlyList<PdfSubpath>? path)
        {
            path = null;
            return false;
        }

        /// <inheritdoc/>
        public bool TryGetCharProc(int characterCode, [NotNullWhen(true)] out StreamToken? charProcStream)
        {
            charProcStream = null;
            if (charProcs is null || encoding is null)
            {
                return false;
            }

            string name;
            try
            {
                name = encoding.GetName(characterCode);
            }
            catch
            {
                return false;
            }

            if (string.IsNullOrEmpty(name))
            {
                return false;
            }

            return charProcs.TryGetValue(name, out charProcStream);
        }

        /// <summary>
        /// <inheritdoc/>
        /// <para>Type 3 fonts do not use vector paths. Always returns <c>false</c>.</para>
        /// </summary>
        public bool TryGetNormalisedPath(int characterCode, [NotNullWhen(true)] out IReadOnlyList<PdfSubpath>? path)
        {
            return TryGetPath(characterCode, out path);
        }

        /// <summary>
        /// <inheritdoc/>
        /// <para>Type 3 glyphs are content streams (CharProcs), not indexed outlines. Always returns <c>false</c>.</para>
        /// </summary>
        public bool TryGetGlyphIndex(int characterCode, out int glyphIndex)
        {
            glyphIndex = 0;
            return false;
        }
    }
}
