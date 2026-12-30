namespace UglyToad.PdfPig.PdfFonts
{
    using System;
    using System.Collections.Generic;
    using Logging;
    using Parser.Handlers;
    using Tokenization.Scanner;
    using Tokens;
    using Util;

    internal class FontFactory : IFontFactory
    {
        private readonly ILog log;
        private readonly IPdfTokenScanner pdfScanner;
        private readonly IReadOnlyDictionary<NameToken, IFontHandler> handlers;

        public FontFactory(ILog log, IPdfTokenScanner pdfScanner, Type0FontHandler type0FontHandler, TrueTypeFontHandler trueTypeFontHandler,
            Type1FontHandler type1FontHandler, Type3FontHandler type3FontHandler)
        {
            this.log = log;
            this.pdfScanner = pdfScanner;
            handlers = new Dictionary<NameToken, IFontHandler>
            {
                {NameToken.Type0, type0FontHandler},
                {NameToken.TrueType,  trueTypeFontHandler},
                {NameToken.Type1, type1FontHandler},
                {NameToken.MmType1, type1FontHandler},
                {NameToken.Type3, type3FontHandler}
            };
        }

        public IFont Get(DictionaryToken dictionary)
        {
            var type = dictionary.GetNameOrDefault(NameToken.Type);

            if (type != null && !type.Equals(NameToken.Font))
            {
                var message = "The font dictionary did not have type 'Font'. " + dictionary;

                log?.Error(message);
            }

            dictionary = WithBaseFontAsName(dictionary);

            var subtype = dictionary.GetNameOrDefault(NameToken.Subtype);

            if (subtype != null && handlers.TryGetValue(subtype, out var handler))
            {
                return handler.Generate(dictionary);
            }

            // Try simple font recovery:
            NameToken[] orderedFallbacks = [NameToken.Type1, NameToken.TrueType];
            foreach (var fallback in orderedFallbacks)
            {
                if (!handlers.TryGetValue(fallback, out handler))
                {
                    continue;
                }

                try
                {
                    return handler.Generate(dictionary);
                }
                catch (Exception ex)
                {
                    log?.Error($"Tried to parse font as fallback type: {fallback}", ex);
                }
            }

            throw new NotImplementedException($"Parsing not implemented for fonts of type: {subtype}, please submit a pull request or an issue.");
        }

        /// <summary>
        /// The /BaseFont must be a name but some producers write it as a string. PDFBox and pdf.js accept that too.
        /// </summary>
        private DictionaryToken WithBaseFontAsName(DictionaryToken dictionary)
        {
            if (dictionary.TryGet(NameToken.BaseFont, pdfScanner, out HexToken? hex))
            {
                return dictionary.With(NameToken.BaseFont, NameToken.Create(hex.Data));
            }

            if (dictionary.TryGet(NameToken.BaseFont, pdfScanner, out StringToken? text))
            {
                return dictionary.With(NameToken.BaseFont, NameToken.Create(text.Data));
            }

            return dictionary;
        }
    }

}

