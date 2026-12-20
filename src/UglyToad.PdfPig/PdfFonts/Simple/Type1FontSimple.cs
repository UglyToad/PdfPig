namespace UglyToad.PdfPig.PdfFonts.Simple
{
    using System.Collections.Generic;
    using System.Diagnostics.CodeAnalysis;
    using System.Linq;
    using Cmap;
    using Composite;
    using Core;
    using Fonts;
    using Fonts.AdobeFontMetrics;
    using Fonts.CompactFontFormat;
    using Fonts.Encodings;
    using Fonts.SystemFonts;
    using Fonts.Type1;
    using Tokens;

    /// <summary>
    /// A font based on the Adobe Type 1 font format.
    /// </summary>
    internal sealed class Type1FontSimple : IFont
    {
        private static readonly TransformationMatrix DefaultTransformationMatrix = TransformationMatrix.FromValues(0.001, 0, 0, 0.001, 0, 0);

        private readonly Dictionary<int, CharacterBoundingBox> cachedBoundingBoxes = new Dictionary<int, CharacterBoundingBox>();
        private readonly Dictionary<int, string?> unicodeFromNameCache = new Dictionary<int, string?>();

        private readonly int firstChar;

        private readonly int lastChar;

        private readonly double[] widths;

        private readonly FontDescriptor fontDescriptor;

        private readonly Encoding? encoding;

        private readonly Union<Type1Font, CompactFontFormatFontCollection>? fontProgram;

        private readonly AdobeFontMetrics? standard14Metrics;

        // Only set when there is no font program and the font is a Standard 14 font. Used for outlines only.
        private readonly SubstituteFont? substituteProgram;
        private readonly Encoding? substituteEncoding;

        private readonly ToUnicodeCMap toUnicodeCMap;

        private readonly TransformationMatrix fontMatrix;
        private readonly double ascent;
        private readonly double descent;
        
        private readonly bool isZapfDingbats;

        public NameToken Name { get; }

        public bool IsVertical { get; } = false;

        public FontDetails Details { get; }

        public Type1FontSimple(
            NameToken name,
            int firstChar,
            int lastChar,
            double[] widths,
            FontDescriptor fontDescriptor,
            Encoding encoding,
            CMap toUnicodeCMap,
            Union<Type1Font, CompactFontFormatFontCollection> fontProgram,
            AdobeFontMetrics? standard14Metrics = null,
            SubstituteFont? substituteProgram = null)
        {
            this.firstChar = firstChar;
            this.lastChar = lastChar;
            this.widths = widths;
            this.fontDescriptor = fontDescriptor;
            this.encoding = encoding;
            this.fontProgram = fontProgram;
            this.standard14Metrics = standard14Metrics;

            if (fontProgram is null && standard14Metrics is not null && substituteProgram is not null)
            {
                this.substituteProgram = substituteProgram;
                // Without a /Encoding the glyph names come from the Standard 14 font's built-in encoding.
                substituteEncoding = encoding ?? new AdobeFontMetricsEncoding(standard14Metrics);
            }
            this.toUnicodeCMap = new ToUnicodeCMap(toUnicodeCMap);

            var matrix = DefaultTransformationMatrix;

            if (fontProgram is not null)
            {
                if (fontProgram.TryGetFirst(out var t1Font))
                {
                    matrix = t1Font.FontMatrix;
                }
                else if (fontProgram.TryGetSecond(out var cffFont))
                {
                    matrix = cffFont.GetFirstTransformationMatrix();
                }
            }

            fontMatrix = matrix;

            Name = name;
            Details = fontDescriptor?.ToDetails(name?.Data)
                      ?? FontDetails.GetDefault(name?.Data);
            isZapfDingbats = encoding is ZapfDingbatsEncoding || Details.Name.Contains("ZapfDingbats");
            descent = ComputeDescent();
            ascent = ComputeAscent();
        }

        private double ComputeDescent()
        {
            if (Math.Abs(fontDescriptor.Descent) > double.Epsilon)
            {
                return fontMatrix.TransformY(fontDescriptor.Descent);
            }

            /*
               // BobLd: Should 'fontProgram' be used
              if (fontProgram is not null)
              {
                  if (fontProgram.TryGetFirst(out var t1))
                  {

                  }

                  if (fontProgram.TryGetSecond(out var cffCol))
                  {

                  }
              }
              */

            return -0.25;
        }

        private double ComputeAscent()
        {
            if (Math.Abs(fontDescriptor.Ascent) > double.Epsilon)
            {
                return fontMatrix.TransformY(fontDescriptor.Ascent);
            }

            /*
             // BobLd: Should 'fontProgram' be used
            if (fontProgram is not null)
            {
                if (fontProgram.TryGetFirst(out var t1))
                {

                }

                if (fontProgram.TryGetSecond(out var cffCol))
                {

                }
            }
            */

            return 0.75;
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
                try
                {
                    value = char.ConvertFromUtf32(characterCode);
                    return true;
                }
                catch
                {
                    if (fontProgram == null)
                    {
                        return false;
                    }

                    var containsEncoding = false;
                    if (fontProgram.TryGetFirst(out var t1Font))
                    {
                        containsEncoding = t1Font.Encoding.TryGetValue(characterCode, out value);
                    }

                    return containsEncoding;
                }
            }

            if (unicodeFromNameCache.TryGetValue(characterCode, out value))
            {
                return value is not null;
            }

            var name = encoding.GetName(characterCode);

            try
            {
                value = NameToUnicode(name);
            }
            catch
            {
                value = null;
            }

            unicodeFromNameCache[characterCode] = value;

            return value is not null;
        }

        private string? NameToUnicode(string name)
        {
            if (isZapfDingbats)
            {
                string value = GlyphList.ZapfDingbats.NameToUnicode(name);
                if (value is not null)
                {
                    return value;
                }
            }

            return GlyphList.AdobeGlyphList.NameToUnicode(name);
        }

        public string UnicodeCodePointToName(int unicodeValue)
        {
            if (isZapfDingbats)
            {
                string value = GlyphList.ZapfDingbats.UnicodeCodePointToName(unicodeValue);
                if (value is not null)
                {
                    return value;
                }
            }

            return GlyphList.AdobeGlyphList.UnicodeCodePointToName(unicodeValue);
        }

        public CharacterBoundingBox GetBoundingBox(int characterCode)
        {
            if (cachedBoundingBoxes.TryGetValue(characterCode, out var box))
            {
                return box;
            }

            var boundingBox = GetBoundingBoxInGlyphSpace(characterCode);

            var matrix = fontMatrix;

            boundingBox = matrix.Transform(boundingBox);

            var width = GetWidth(characterCode, boundingBox);

            var result = new CharacterBoundingBox(boundingBox, width / 1000.0);

            cachedBoundingBoxes[characterCode] = result;

            return result;
        }

        private double GetWidth(int characterCode, PdfRectangle boundingBox)
        {
            var widthIndex = characterCode - firstChar;

            if (widthIndex >= 0 && widthIndex < widths.Length)
            {
                return widths[widthIndex];
            }

            if (fontDescriptor?.MissingWidth != null)
            {
                return fontDescriptor.MissingWidth;
            }

            return boundingBox.Width;
        }

        private PdfRectangle GetBoundingBoxInGlyphSpace(int characterCode)
        {
            if (fontProgram == null)
            {
                var name = encoding is not null
                    ? encoding.GetName(characterCode)
                    : UnicodeCodePointToName(characterCode);

                if (standard14Metrics?.CharacterMetrics.TryGetValue(name, out var metrics) == true)
                {
                    return metrics.BoundingBox;
                }

                return GetFallbackBoundingBox(characterCode);
            }

            if (characterCode < firstChar || characterCode > lastChar)
            {
                return new PdfRectangle(0, 0, 250, 0);
            }

            PdfRectangle? rect = null;
            if (fontProgram.TryGetFirst(out var t1Font))
            {
                string name;
                if (encoding is not null)
                {
                    name = encoding.GetName(characterCode);
                }
                else
                {
                    name = UnicodeCodePointToName(characterCode);
                }
                
                rect = t1Font.GetCharacterBoundingBox(name);
            }
            else if (fontProgram.TryGetSecond(out var cffFont))
            {
                var first = cffFont.FirstFont;
                string characterName;
                if (encoding is not null)
                {
                    characterName = encoding.GetName(characterCode);
                }
                else
                {
                    characterName = cffFont.GetCharacterName(characterCode, false);
                }

                rect = first.GetCharacterBoundingBox(characterName);
            }

            if (!rect.HasValue)
            {
                return new PdfRectangle(0, 0, widths[characterCode - firstChar], 0);
            }

            // ReSharper disable once PossibleInvalidOperationException
            return rect.Value;
        }

        private PdfRectangle GetFallbackBoundingBox(int characterCode)
        {
            var widthIndex = characterCode - firstChar;
            var width = widthIndex >= 0 && widthIndex < widths.Length
                ? widths[widthIndex]
                : fontDescriptor.MissingWidth;
            var bottom = Math.Abs(fontDescriptor.Descent) > double.Epsilon ? fontDescriptor.Descent : -250;
            var top = Math.Abs(fontDescriptor.Ascent) > double.Epsilon ? fontDescriptor.Ascent : 750;

            return new PdfRectangle(0, bottom, width, top);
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

        /// <inheritdoc/>
        public bool TryGetPath(int characterCode, [NotNullWhen(true)] out IReadOnlyList<PdfSubpath>? path)
        {
            path = null;

            if (substituteProgram is not null)
            {
                return substituteProgram.TryGetPath(substituteEncoding!.GetName(characterCode), in fontMatrix, out path);
            }

            IReadOnlyList<PdfSubpath>? tempPath = null;
            if (characterCode < firstChar || characterCode > lastChar)
            {
                return false;
            }

            if (fontProgram is null)
            {
                return false;
            }

            if (fontProgram.TryGetFirst(out var t1Font))
            {
                string name;
                if (encoding is not null)
                {
                    name = encoding.GetName(characterCode);
                }
                else
                {
                    name = UnicodeCodePointToName(characterCode);
                }
                
                tempPath = t1Font.GetCharacterPath(name);
            }
            else if (fontProgram.TryGetSecond(out var cffFont))
            {
                var first = cffFont.FirstFont;
                string characterName;
                if (encoding is not null)
                {
                    characterName = encoding.GetName(characterCode);
                }
                else
                {
                    characterName = cffFont.GetCharacterName(characterCode, false);
                }

                tempPath = first.GetCharacterPath(characterName);
            }

            if (tempPath is not null)
            {
                path = tempPath;
                return true;
            }

            return false;
        }

        /// <inheritdoc/>
        public bool TryGetNormalisedPath(int characterCode, [NotNullWhen(true)] out IReadOnlyList<PdfSubpath>? path)
        {
            if (substituteProgram is not null)
            {
                return substituteProgram.TryGetNormalisedPath(substituteEncoding!.GetName(characterCode), out path);
            }

            if (TryGetPath(characterCode, out path))
            {
                path = fontMatrix.Transform(path).ToArray();
                return true;
            }
            return false;
        }

        /// <inheritdoc/>
        /// <remarks>
        /// Only CFF-backed (FontFile3 / Type1C) programs have glyph indices; the index is the glyph's position in the
        /// CharStrings INDEX per the charset. A classic Type 1 program (FontFile) addresses glyphs by name and has no
        /// canonical index, so this returns <see langword="false"/> for it - consumers converting Type 1 to another
        /// container define their own order and should map by name.
        /// </remarks>
        public bool TryGetGlyphIndex(int characterCode, out int glyphIndex)
        {
            glyphIndex = 0;

            if (fontProgram is null || characterCode < firstChar || characterCode > lastChar)
            {
                return false;
            }

            if (!fontProgram.TryGetSecond(out var cffFont))
            {
                return false;
            }

            // Same name resolution as TryGetPath for the CFF branch.
            string characterName = encoding is not null
                ? encoding.GetName(characterCode)
                : cffFont.GetCharacterName(characterCode, false);

            if (string.IsNullOrEmpty(characterName))
            {
                return false;
            }

            return cffFont.TryGetGlyphIndexByName(characterName, out glyphIndex);
        }
    }
}
