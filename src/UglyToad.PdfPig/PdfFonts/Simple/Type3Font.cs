namespace UglyToad.PdfPig.PdfFonts.Simple
{    
    using System;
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
        private readonly bool cNumberNamesAreCharacterCodes;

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
            cNumberNamesAreCharacterCodes = ComputeCNumberNamesAreCharacterCodes(encoding);
        }

        /// <summary>
        /// Producers use "cNNN" glyph names in two opposite ways. Some re-encode a subset so that the
        /// character codes become a sequential index (1, 2, 3...) and keep the original character in
        /// the name (/c80 /c117 /c98 for "Pub"). Others keep the original character codes and number the
        /// glyph names in order of first use (/c1 /c2 /c3). The first case is recognised by the codes
        /// carrying cNNN names forming a contiguous run of at least two codes starting at 0 or 1; only
        /// then is the number in the name taken as the character.
        /// </summary>
        private static bool ComputeCNumberNamesAreCharacterCodes(Encoding? encoding)
        {
            if (encoding is null)
            {
                return false;
            }

            var count = 0;
            var min = int.MaxValue;
            var max = int.MinValue;
            foreach (var pair in encoding.CodeToNameMap)
            {
                if (!IsCNumberGlyphName(pair.Value))
                {
                    continue;
                }

                count++;
                min = Math.Min(min, pair.Key);
                max = Math.Max(max, pair.Key);
            }

            // A single code is no evidence of a sequential index.
            return count >= 2 && min <= 1 && max - min + 1 == count;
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

            try
            {
                var name = encoding.GetName(characterCode);
                value = TryGetUnicodeFromGlyphName(name, cNumberNamesAreCharacterCodes);
            }
            catch
            {
                value = null;
                return false;
            }

            return value is not null;
        }

        /// <summary>
        /// Resolves a Type 3 glyph name to Unicode using the Adobe Glyph List
        /// (ISO 32000-1:2008, 9.10.2). Type 3 glyph names are only keys into
        /// CharProcs (9.6.6.3) and carry no Unicode meaning of their own, so the
        /// non-standard "cNNN" decimal rule applied by GlyphList is not used here:
        /// such names are reported as unresolved. Per 9.10.2, when no method yields
        /// a Unicode value the reader may choose one; PdfPig then falls back to the
        /// character code.
        /// The exception is a font whose character codes are a sequential index, see
        /// <see cref="ComputeCNumberNamesAreCharacterCodes"/>.
        /// </summary>
        internal static string? TryGetUnicodeFromGlyphName(string? name, bool cNumberNamesAreCharacterCodes)
        {
            if (string.IsNullOrEmpty(name) || name == GlyphList.NotDefined)
            {
                return null;
            }

            var hasCNumberComponent = HasCNumberComponent(name!);

            if (hasCNumberComponent && !cNumberNamesAreCharacterCodes)
            {
                return null;
            }

            var result = GlyphList.AdobeGlyphList.NameToUnicode(name);
            if (string.IsNullOrEmpty(result))
            {
                return null;
            }

            // Names such as c0 or c31 would map to C0 control characters, which are not text.
            if (hasCNumberComponent && result!.Length == 1 && result[0] < ' ')
            {
                return null;
            }

            return result;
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

        // True when every component of the glyph name is a cNNN name, e.g. c98, c98.sc or c102_c105.
        private static bool IsCNumberGlyphName(string? name)
        {
            if (string.IsNullOrEmpty(name))
            {
                return false;
            }

            foreach (var component in GetGlyphNameComponents(name!))
            {
                if (!IsCNumberName(component))
                {
                    return false;
                }
            }

            return true;
        }

        // Matches "c" or "C" followed by decimal digits, e.g. c1 or C117.
        private static bool IsCNumberName(string component)
        {
            if (component.Length < 2 || (component[0] != 'c' && component[0] != 'C'))
            {
                return false;
            }

            for (var i = 1; i < component.Length; i++)
            {
                if (component[i] < '0' || component[i] > '9')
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
