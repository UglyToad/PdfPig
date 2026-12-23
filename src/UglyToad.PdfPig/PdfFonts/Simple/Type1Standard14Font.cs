//// ReSharper disable CompareOfFloatsByEqualityOperator
namespace UglyToad.PdfPig.PdfFonts.Simple
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics.CodeAnalysis;
    using Core;
    using Fonts;
    using Fonts.AdobeFontMetrics;
    using Fonts.Encodings;
    using Fonts.SystemFonts;
    using Tokens;

    /// <summary>
    /// A font using one of the Adobe Standard 14 fonts. Can use a custom encoding.
    /// </summary>
    internal sealed class Type1Standard14Font : IFont
    {
        private readonly AdobeFontMetrics standardFontMetrics;
        private readonly Encoding encoding;
        private readonly bool isZapfDingbats;
        private readonly SubstituteFont? substituteProgram;
        private readonly Dictionary<int, string?> unicodeFromNameCache = new Dictionary<int, string?>();
        private readonly Dictionary<int, CharacterBoundingBox> boundingBoxCache = new Dictionary<int, CharacterBoundingBox>();

        public NameToken Name { get; }

        public bool IsVertical { get; }

        public FontDetails Details { get; }

        private readonly TransformationMatrix fontMatrix = TransformationMatrix.FromValues(0.001, 0, 0, 0.001, 0, 0);
        private readonly double ascent;
        private readonly double descent;

        public Type1Standard14Font(AdobeFontMetrics standardFontMetrics, Encoding? overrideEncoding = null,
            SubstituteFont? substituteProgram = null)
        {
            this.standardFontMetrics = standardFontMetrics ?? throw new ArgumentNullException(nameof(standardFontMetrics));
            this.substituteProgram = substituteProgram;
            encoding = overrideEncoding ?? new AdobeFontMetricsEncoding(standardFontMetrics);

            Name = NameToken.Create(standardFontMetrics.FontName);

            IsVertical = false;
            Details = new FontDetails(Name.Data,
                standardFontMetrics.Weight == "Bold",
                standardFontMetrics.Weight == "Bold" ? 700 : FontDetails.DefaultWeight,
                standardFontMetrics.ItalicAngle != 0);
            isZapfDingbats = encoding is ZapfDingbatsEncoding || Details.Name.Contains("ZapfDingbats");
            descent = ComputeDescent();
            ascent = ComputeAscent();
        }

        private double ComputeDescent()
        {
            if (Math.Abs(standardFontMetrics.Descender) < double.Epsilon)
            {
                return -0.25;
            }

            return fontMatrix.TransformY(standardFontMetrics.Descender);
        }

        private double ComputeAscent()
        {
            if (Math.Abs(standardFontMetrics.Ascender) < double.Epsilon)
            {
                return 0.75;
            }

            return fontMatrix.TransformY(standardFontMetrics.Ascender);
        }

        public int ReadCharacterCode(IInputBytes bytes, out int codeLength)
        {
            codeLength = 1;
            return bytes.CurrentByte;
        }

        public bool TryGetUnicode(int characterCode, [NotNullWhen(true)] out string? value)
        {
            if (unicodeFromNameCache.TryGetValue(characterCode, out value))
            {
                return value is not null;
            }

            var name = encoding.GetName(characterCode);

            if (string.Equals(name, GlyphList.NotDefined, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            try
            {
                if (isZapfDingbats)
                {
                    value = GlyphList.ZapfDingbats.NameToUnicode(name);

                    if (value is not null)
                    {
                        unicodeFromNameCache[characterCode] = value;
                        return true;
                    }
                }

                value = GlyphList.AdobeGlyphList.NameToUnicode(name);
            }
            catch
            {
                value = null;
            }

            unicodeFromNameCache[characterCode] = value;

            return value is not null;
        }

        public CharacterBoundingBox GetBoundingBox(int characterCode)
        {
            if (boundingBoxCache.TryGetValue(characterCode, out var cached))
            {
                return cached;
            }

            var (boundingBox, advanceWidth) = GetBoundingBoxInGlyphSpace(characterCode);

            boundingBox = fontMatrix.Transform(boundingBox);
            advanceWidth = fontMatrix.TransformX(advanceWidth);

            var result = new CharacterBoundingBox(boundingBox, advanceWidth);

            boundingBoxCache[characterCode] = result;

            return result;
        }

        private (PdfRectangle bounds, double advanceWidth) GetBoundingBoxInGlyphSpace(int characterCode)
        {
            var name = encoding.GetName(characterCode);

            if (!standardFontMetrics.CharacterMetrics.TryGetValue(name, out var metrics))
            {
                return (new PdfRectangle(0, 0, 250, 0), 250);
            }

            var x = metrics.Width.X;

            if (metrics.Width.X == 0 && metrics.BoundingBox.Width > 0)
            {
                x = metrics.BoundingBox.Width;
            }

            return (metrics.BoundingBox, x);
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
        /// <para>The outline comes from the substitute registered with <see cref="SystemFontFinder.AddSubstituteFont(Fonts.Standard14Fonts.Standard14Font, byte[][])"/>; without one this returns <see langword="false"/>.</para>
        /// </summary>
        public bool TryGetPath(int characterCode, [NotNullWhen(true)] out IReadOnlyList<PdfSubpath>? path)
        {
            path = null;
            return substituteProgram?.TryGetPath(encoding.GetName(characterCode), in fontMatrix, out path) == true;
        }

        /// <summary>
        /// <inheritdoc/>
        /// <para>The outline comes from the substitute registered with <see cref="SystemFontFinder.AddSubstituteFont(Fonts.Standard14Fonts.Standard14Font, byte[][])"/>; without one this returns <see langword="false"/>.</para>
        /// </summary>
        public bool TryGetNormalisedPath(int characterCode, [NotNullWhen(true)] out IReadOnlyList<PdfSubpath>? path)
        {
            path = null;
            return substituteProgram?.TryGetNormalisedPath(encoding.GetName(characterCode), out path) == true;
        }

        /// <inheritdoc/>
        /// <remarks>Standard 14 fonts have no embedded program - glyphs are drawn from a substitute face.</remarks>
        public bool TryGetGlyphIndex(int characterCode, out int glyphIndex)
        {
            glyphIndex = 0;
            return false;
        }
    }
}
