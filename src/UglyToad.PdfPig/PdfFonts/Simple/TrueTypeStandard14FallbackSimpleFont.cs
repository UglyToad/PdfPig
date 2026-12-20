namespace UglyToad.PdfPig.PdfFonts.Simple
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics.CodeAnalysis;
    using System.Linq;
    using Core;
    using Fonts;
    using Fonts.AdobeFontMetrics;
    using Fonts.Encodings;
    using Fonts.SystemFonts;
    using Fonts.TrueType;
    using Tokens;

    /// <summary>
    /// Some TrueType fonts use both the Standard 14 descriptor and the TrueType font from disk.
    /// </summary>
    internal sealed class TrueTypeStandard14FallbackSimpleFont : IFont
    {
        private static readonly TransformationMatrix DefaultTransformation =
            TransformationMatrix.FromValues(1 / 1000.0, 0, 0, 1 / 1000.0, 0, 0);

        private readonly TransformationMatrix fontMatrix;
        private readonly double ascent;
        private readonly double descent;
        private readonly AdobeFontMetrics fontMetrics;
        private readonly Encoding encoding;
        private readonly TrueTypeFont font;
        private readonly MetricOverrides overrides;
        private readonly SubstituteFont? substitute;
        private readonly bool isZapfDingbats;
        private readonly Dictionary<int, string?> unicodeFromNameCache = new Dictionary<int, string?>();
        private readonly Dictionary<int, CharacterBoundingBox> boundingBoxCache = new Dictionary<int, CharacterBoundingBox>();

        public NameToken? Name { get; }

        public bool IsVertical { get; } = false;

        public FontDetails Details { get; set; }

        public TrueTypeStandard14FallbackSimpleFont(NameToken name, AdobeFontMetrics fontMetrics, Encoding encoding, TrueTypeFont font,
            MetricOverrides overrides, SubstituteFont? substitute = null)
        {
            this.fontMetrics = fontMetrics;
            this.encoding = encoding ?? throw new ArgumentNullException(nameof(encoding));
            this.font = font;
            this.overrides = overrides;
            this.substitute = substitute;
            Name = name;
            Details = fontMetrics is null ? FontDetails.GetDefault(Name?.Data) : new FontDetails(Name?.Data,
                fontMetrics.Weight == "Bold",
                fontMetrics.Weight == "Bold" ? 700 : FontDetails.DefaultWeight,
                fontMetrics.ItalicAngle != 0);

            isZapfDingbats = encoding is ZapfDingbatsEncoding
                             || string.Equals(fontMetrics?.FontName, "ZapfDingbats", StringComparison.Ordinal);

            // Set font matrix
            if (this.font?.TableRegister.HeaderTable is not null)
            {
                var scale = (double)this.font.GetUnitsPerEm();
                fontMatrix = TransformationMatrix.FromValues(1.0 / scale, 0, 0, 1.0 / scale, 0, 0);
            }
            else
            {
                fontMatrix = DefaultTransformation;
            }

            descent = ComputeDescent();
            ascent = ComputeAscent();
        }

        private double ComputeDescent()
        {
            if (fontMetrics is not null)
            {
                return GetFontMatrix().TransformY(fontMetrics.Descender);
            }

            return GetFontMatrix().TransformY(font.TableRegister.HorizontalHeaderTable.Descent);
        }

        private double ComputeAscent()
        {
            if (fontMetrics is not null)
            {
                return GetFontMatrix().TransformY(fontMetrics.Ascender);
            }

            return GetFontMatrix().TransformY(font.TableRegister.HorizontalHeaderTable.Ascent);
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

            // If the font is a simple font that uses one of the predefined encodings MacRomanEncoding, MacExpertEncoding, or WinAnsiEncoding...

            //  Map the character code to a character name.
            var encodedCharacterName = encoding.GetName(characterCode);

            // Look up the character name in the Adobe Glyph List, or first the ZapfDingbats one for ZapfDingbats.
            try
            {
                value = isZapfDingbats ? GlyphList.ZapfDingbats.NameToUnicode(encodedCharacterName) : null;
                value ??= GlyphList.AdobeGlyphList.NameToUnicode(encodedCharacterName);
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
            if (!boundingBoxCache.TryGetValue(characterCode, out var result))
            {
                result = ComputeBoundingBox(characterCode);
                boundingBoxCache[characterCode] = result;
            }

            return result;
        }

        private CharacterBoundingBox ComputeBoundingBox(int characterCode)
        {
            var width = 0.0;

            var fontMatrix = GetFontMatrix();

            if (font != null && font.TryGetBoundingBox(characterCode, out var bounds))
            {
                bounds = fontMatrix.Transform(bounds);

                if (overrides?.TryGetWidth(characterCode, out width) != true)
                {
                    var encodedName = encoding.GetName(characterCode);
                    if (fontMetrics.CharacterMetrics.TryGetValue(encodedName, out var fontMetricsForGlyph))
                    {
                        width = DefaultTransformation.TransformX(fontMetricsForGlyph.Width.X);
                    }
                    else
                    {
                        width = bounds.Width;
                    }
                }
                else
                {
                    width = DefaultTransformation.TransformX(width);
                }

                return new CharacterBoundingBox(bounds, width);
            }

            var name = encoding.GetName(characterCode);
            if (!fontMetrics.CharacterMetrics.TryGetValue(name, out var metrics))
            {
                return new CharacterBoundingBox(new PdfRectangle(), 0);
            }

            if (overrides?.TryGetWidth(characterCode, out width) != true)
            {
                width = fontMatrix.TransformX(metrics.Width.X);
            }
            else
            {
                width = DefaultTransformation.TransformX(width);
            }

            bounds = fontMatrix.Transform(metrics.BoundingBox);

            return new CharacterBoundingBox(bounds, width);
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
            if (substitute is not null)
            {
                return substitute.TryGetPath(encoding.GetName(characterCode), in fontMatrix, out path);
            }

            if (font is null)
            {
                return false;
            }
            return font.TryGetPath(characterCode, out path);
        }

        /// <inheritdoc/>
        public bool TryGetNormalisedPath(int characterCode, [NotNullWhen(true)] out IReadOnlyList<PdfSubpath>? path)
        {
            if (substitute is not null)
            {
                return substitute.TryGetNormalisedPath(encoding.GetName(characterCode), out path);
            }

            if (!TryGetPath(characterCode, out path))
            {
                return false;
            }

            path = GetFontMatrix().Transform(path).ToArray();
            return true;
        }

        /// <inheritdoc/>
        /// <remarks>
        /// The TrueType program here is a system fallback loaded from disk, not a program embedded in the PDF,
        /// so a glyph index into it means nothing to a consumer holding the PDF's font bytes.
        /// </remarks>
        public bool TryGetGlyphIndex(int characterCode, out int glyphIndex)
        {
            glyphIndex = 0;
            return false;
        }

        public class MetricOverrides
        {
            public int? FirstCharacterCode { get; }

            public IReadOnlyList<double>? Widths { get; }

            public bool HasOverriddenMetrics { get; }

            public MetricOverrides(int? firstCharacterCode, IReadOnlyList<double>? widths)
            {
                FirstCharacterCode = firstCharacterCode;
                Widths = widths;
                HasOverriddenMetrics = FirstCharacterCode.HasValue && Widths != null
                    && Widths.Count > 0;
            }

            public bool TryGetWidth(int characterCode, out double width)
            {
                width = 0;

                if (!HasOverriddenMetrics || !FirstCharacterCode.HasValue)
                {
                    return false;
                }

                var index = characterCode - FirstCharacterCode.Value;

                if (index < 0 || index >= Widths!.Count)
                {
                    return false;
                }

                width = Widths[index];

                return true;
            }
        }
    }
}