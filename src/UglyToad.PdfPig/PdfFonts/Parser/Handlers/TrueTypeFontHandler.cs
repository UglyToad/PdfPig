namespace UglyToad.PdfPig.PdfFonts.Parser.Handlers
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Linq;
    using Cmap;
    using Core;
    using Filters;
    using Fonts;
    using Fonts.AdobeFontMetrics;
    using Fonts.Encodings;
    using Fonts.Standard14Fonts;
    using Fonts.SystemFonts;
    using Fonts.TrueType;
    using Fonts.TrueType.Parser;
    using Fonts.TrueType.Tables.CMapSubTables;
    using Logging;
    using PdfPig.Parser.Parts;
    using Simple;
    using Tokenization.Scanner;
    using Tokens;
    using Util;

    internal class TrueTypeFontHandler : IFontHandler
    {
        private readonly ILog log;
        private readonly IPdfTokenScanner pdfScanner;
        private readonly ILookupFilterProvider filterProvider;
        private readonly IEncodingReader encodingReader;
        private readonly ISystemFontFinder systemFontFinder;
        private readonly IFontHandler type1FontHandler;
        private readonly CMapLocalCache cmapLocalCache;

        public TrueTypeFontHandler(
            ILog log,
            IPdfTokenScanner pdfScanner,
            ILookupFilterProvider filterProvider,
            IEncodingReader encodingReader,
            CMapLocalCache cmapLocalCache,
            ISystemFontFinder systemFontFinder,
            IFontHandler type1FontHandler)
        {
            this.log = log;
            this.filterProvider = filterProvider;
            this.encodingReader = encodingReader;
            this.systemFontFinder = systemFontFinder;
            this.type1FontHandler = type1FontHandler;
            this.pdfScanner = pdfScanner;
            this.cmapLocalCache = cmapLocalCache;
        }

        /// <summary>
        /// A non-embedded TrueType font with a descriptor, naming a Standard 14 font that has a registered substitute,
        /// is read as that Standard 14 font, instead of with whichever TrueType font the machine has under that name.
        /// </summary>
        private static bool UseStandard14Substitute(string? baseFontName)
        {
            return SystemFontFinder.TryGetSubstituteFont(baseFontName, out _);
        }

        public IFont Generate(DictionaryToken dictionary)
        {
            int? firstChar = null;
            if (!dictionary.TryGetOptionalTokenDirect(NameToken.FirstChar,
                    pdfScanner,
                    out NumericToken? firstCharacterToken)
                || !dictionary.TryGet<IToken>(NameToken.FontDescriptor, pdfScanner, out _)
                || !dictionary.TryGet(NameToken.Widths, out _))
            {
                var isStandard14 = true;
                if (!dictionary.TryGetOptionalTokenDirect(NameToken.BaseFont, pdfScanner, out NameToken? baseFont))
                {
                    throw new InvalidFontFormatException(
                        $"The provided TrueType font dictionary did not contain a /FirstChar or a /BaseFont entry: {dictionary}.");
                }

                // Can use the AFM descriptor despite not being Type 1!
                var standard14Font = Standard14.GetAdobeFontMetrics(baseFont.Data);

                if (standard14Font is null)
                {
                    if (dictionary.TryGet(NameToken.LastChar, pdfScanner, out NumericToken? lastCharToken)
                        && dictionary.TryGet(NameToken.Widths, pdfScanner, out ArrayToken? widthsArrayLoc))
                    {
                        // If the widths array contains widths for characters 0 - 3 it will contain 4 entries but last char is 3.
                        firstChar = (lastCharToken.Int - widthsArrayLoc.Length) + 1;
                        isStandard14 = false;
                    }
                    else
                    {
                        throw new InvalidFontFormatException(
                            $"The provided TrueType font dictionary did not have a /FirstChar and did not match a Standard 14 font: {dictionary}.");
                    }
                }

                if (isStandard14)
                {
                    // With a substitute the outlines come from it, and the installed font is not read at all, so
                    // bounding boxes come from the Standard 14 metrics and are the same on every machine.
                    SystemFontFinder.TryGetSubstituteFont(baseFont.Data, out var substitute);

                    var fileSystemFont = substitute is null ? systemFontFinder.GetTrueTypeFont(baseFont.Data) : null;

                    var thisEncoding = encodingReader.Read(dictionary, null,
                        Type1FontHandler.GetSymbolicBuiltInEncoding(standard14Font!));

                    if (thisEncoding is null)
                    {
                        thisEncoding = new AdobeFontMetricsEncoding(standard14Font);
                    }

                    double[]? widthsOverride = null;

                    if (dictionary.TryGet(NameToken.FirstChar, pdfScanner, out firstCharacterToken))
                    {
                        firstChar = firstCharacterToken.Int;
                    }

                    if (dictionary.TryGet(NameToken.Widths, pdfScanner, out ArrayToken? widthsArray))
                    {
                        widthsOverride = widthsArray.Data.OfType<NumericToken>()
                            .Select(x => x.Double).ToArray();
                    }

                    return new TrueTypeStandard14FallbackSimpleFont(baseFont,
                        standard14Font!,
                        thisEncoding,
                        fileSystemFont,
                        new TrueTypeStandard14FallbackSimpleFont.MetricOverrides(firstChar, widthsOverride),
                        substitute);
                }
            }

            var firstCharacter = firstChar ?? firstCharacterToken!.Int;

            var widths = FontDictionaryAccessHelper.GetWidths(pdfScanner, dictionary);

            var descriptor = FontDictionaryAccessHelper.GetFontDescriptor(pdfScanner, dictionary);

            if (descriptor.FontFile is null
                && dictionary.TryGet(NameToken.BaseFont, pdfScanner, out NameToken? baseFontName)
                && UseStandard14Substitute(baseFontName.Data))
            {
                return type1FontHandler.Generate(dictionary);
            }

            var font = ParseTrueTypeFont(descriptor, out var actualHandler);

            if (font is null && actualHandler != null)
            {
                return actualHandler.Generate(dictionary);
            }

            var name = FontDictionaryAccessHelper.GetName(pdfScanner, dictionary, descriptor);

            CMap? toUnicodeCMap = null;
            if (dictionary.TryGet(NameToken.ToUnicode, out var toUnicodeObj))
            {
                try
                {
                    var toUnicode = DirectObjectFinder.Get<StreamToken>(toUnicodeObj, pdfScanner);
                    if (toUnicode is null || !cmapLocalCache.TryGet(toUnicode, out toUnicodeCMap))
                    {
                        log.Error("Failed to decode ToUnicode CMap for a TrueType font in file.");
                    }
                }
                catch (Exception ex) when (!ex.IsInputStreamFailure())
                {
                    log.Error("Failed to decode ToUnicode CMap for a TrueType font in file due to an exception.", ex);
                }
            }

            Encoding? encoding = encodingReader.Read(dictionary, descriptor);

            if (encoding is null && font?.TableRegister?.CMapTable != null
                                 && font.TableRegister.PostScriptTable?.GlyphNames != null)
            {
                var postscript = font.TableRegister.PostScriptTable;
                // Mac Roman names only for symbolic fonts without an Encoding, as pdf.js does. For nonsymbolic
                // fonts readers assume WinAnsi or StandardEncoding instead.
                var macRomanCMap = descriptor.Flags.HasFlag(FontDescriptorFlags.Symbolic) ? font.MacRomanCMap : null;
                var cmapSubTables = font.TableRegister.CMapTable.SubTables;

                // Synthesize an encoding
                var fakeEncoding = new Dictionary<int, string>();
                for (var i = 0; i < 256; i++)
                {
                    if (font.TableRegister.CMapTable.TryGetGlyphIndex(i, out var index))
                    {
                        string? macName;
                        string glyphName;
                        if (index >= 0 && index < postscript.GlyphNames.Count)
                        {
                            glyphName = postscript.GlyphNames[index];
                        }
                        else if ((macName = GetMacRomanGlyphName(i, index, macRomanCMap, cmapSubTables)) != null)
                        {
                            // No glyph names (post format 3), but the font's (1,0) subtable says what the code is.
                            // E.g. Docusign subsets: 0x91 is edieresis, not the glyph index.
                            glyphName = macName;
                        }
                        else
                        {
                            glyphName = index.ToString(CultureInfo.InvariantCulture);
                        }

                        fakeEncoding[i] = glyphName;
                    }
                }

                encoding = new BuiltInEncoding(fakeEncoding);
            }

            return new TrueTypeSimpleFont(name, descriptor, toUnicodeCMap, encoding, font, firstCharacter, widths);
        }

        /// <summary>
        /// The Mac Roman name of a character code in a TrueType font without glyph names, or null.
        /// A (1,0) Macintosh Roman subtable is keyed by Mac Roman character codes, so it is the font's own
        /// statement of what a code means. That statement is only used when nothing in the font contradicts it:
        /// the glyph resolved for the code, every (3,0) symbol subtable (code, F000, F100, F200, as drawn) and
        /// every Unicode subtable (the glyph of the character the name stands for) must all be the (1,0) glyph.
        /// <para>
        /// Trade-off: in a font with only a (1,0) and a (3,0) subtable none of these checks can fire, so codes
        /// 0x80-0xFF are read as Mac OS Roman. 9.6.6.4 recommends that layout for symbolic fonts, where the (1,0)
        /// keys are plain bytes; a producer that writes WinAnsi codes into it gets Mac Roman text. pdf.js makes
        /// the same choice for symbolic fonts without an Encoding.
        /// </para>
        /// </summary>
        internal static string? GetMacRomanGlyphName(
            int characterCode,
            int resolvedGlyphIndex,
            ICMapSubTable? macRomanCMap,
            IReadOnlyList<ICMapSubTable> subTables)
        {
            if (macRomanCMap is null || characterCode < 0 || characterCode > 0xFF)
            {
                return null;
            }

            var macGlyph = macRomanCMap.CharacterCodeToGlyphIndex(characterCode);
            if (macGlyph == 0 || macGlyph != resolvedGlyphIndex)
            {
                return null;
            }

            // The (1,0) subtable is keyed by Mac OS Roman codes (PDF 32000-1 9.6.6.4, Table 115).
            if (!MacOsRomanEncoding.Instance.CodeToNameMap.TryGetValue(characterCode, out var name) || name is null)
            {
                return null;
            }

            var unicode = GlyphList.AdobeGlyphList.NameToUnicode(name);
            if (string.IsNullOrEmpty(unicode))
            {
                return null;
            }

            foreach (var subTable in subTables)
            {
                int glyph;
                if (subTable.PlatformId == TrueTypeCMapPlatform.Windows && subTable.EncodingId == 0)
                {
                    glyph = subTable.CharacterCodeToGlyphIndex(characterCode);
                    for (var high = 0xF000; glyph == 0 && high <= 0xF200; high += 0x100)
                    {
                        glyph = subTable.CharacterCodeToGlyphIndex(characterCode + high);
                    }
                }
                else if (subTable.PlatformId == TrueTypeCMapPlatform.Unicode
                         || (subTable.PlatformId == TrueTypeCMapPlatform.Windows
                             && (subTable.EncodingId == 1 || subTable.EncodingId == 10)))
                {
                    glyph = subTable.CharacterCodeToGlyphIndex(char.ConvertToUtf32(unicode, 0));
                }
                else if (subTable.PlatformId == TrueTypeCMapPlatform.Macintosh && subTable.EncodingId == 0)
                {
                    glyph = subTable.CharacterCodeToGlyphIndex(characterCode);
                }
                else
                {
                    // Other encodings (Mac non-Roman, Shift-JIS, ...) key their codes differently.
                    continue;
                }

                if (glyph != 0 && glyph != macGlyph)
                {
                    return null;
                }
            }

            return name;
        }

        private TrueTypeFont? ParseTrueTypeFont(FontDescriptor descriptor, out IFontHandler? actualHandler)
        {
            actualHandler = null;

            if (descriptor.FontFile is null)
            {
                try
                {
                    var ttf = systemFontFinder.GetTrueTypeFont(descriptor.FontName.Data);
                    return ttf;
                }
                catch (Exception ex)
                {
                    log.Error($"Failed finding system font by name: {descriptor.FontName}.", ex);
                }

                return null;
            }

            try
            {
                var fontFileStream = DirectObjectFinder.Get<StreamToken>(descriptor.FontFile.ObjectKey, pdfScanner);

                if (descriptor.FontFile.FileType == DescriptorFontFile.FontFileType.FromSubtype)
                {
                    var shouldThrow = true;

                    if (fontFileStream.StreamDictionary.TryGet(NameToken.Subtype, pdfScanner, out NameToken? subTypeName))
                    {
                        if (subTypeName == NameToken.Type1C)
                        {
                            actualHandler = type1FontHandler;
                            return null;
                        }

                        if (subTypeName == NameToken.OpenType)
                        {
                            shouldThrow = false;
                        }
                    }

                    if (shouldThrow)
                    {
                        throw new InvalidFontFormatException(
                            $"Expected a TrueType font in the TrueType font descriptor, instead it was {descriptor.FontFile.FileType}.");
                    }
                }
                
                var fontFile = fontFileStream.Decode(filterProvider, pdfScanner);
                var font = TrueTypeFontParser.Parse(new TrueTypeDataBytes(new MemoryInputBytes(fontFile)));

                return font;
            }
            catch (Exception ex) when (!ex.IsInputStreamFailure())
            {
                log.Error("Could not parse the TrueType font.", ex);
                return null;
            }
        }
    }
}
