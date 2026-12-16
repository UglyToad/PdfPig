namespace UglyToad.PdfPig.Filters
{
    using System;
    using System.Collections.Generic;
    using Core;
    using Parser.Parts;
    using Tokenization.Scanner;
    using Tokens;
    using UglyToad.PdfPig.Util;

    internal class FilterProviderWithLookup : ILookupFilterProvider
    {
        private readonly IFilterProvider inner;

        public FilterProviderWithLookup(IFilterProvider inner)
        {
            this.inner = inner;
        }

        public IReadOnlyList<IFilter> GetFilters(DictionaryToken dictionary)
            => inner.GetFilters(dictionary);

        public IReadOnlyList<IFilter> GetNamedFilters(IReadOnlyList<NameToken> names)
            => inner.GetNamedFilters(names);

        public IReadOnlyList<IFilter> GetAllFilters()
            => inner.GetAllFilters();

        public IReadOnlyList<IFilter> GetFilters(DictionaryToken dictionary, IPdfTokenScanner scanner)
        {
            if (dictionary is null)
            {
                throw new ArgumentNullException(nameof(dictionary));
            }

            var token = dictionary.GetObjectOrDefault(NameToken.Filter, NameToken.F);
            if (token is null)
            {
                return Array.Empty<IFilter>();
            }

            // Look an indirect filter up once, then check its type. The lookup can decode an object stream whose filter is
            // again in an object stream, so a lookup per expected type would double the work at each level.
            var resolved = token;
            if (token is IndirectReferenceToken reference && DirectObjectFinder.TryGetDirect(reference, scanner, out var indirectToken))
            {
                resolved = indirectToken;
            }

            switch (resolved)
            {
                case ArrayToken filters:
                    var result = new NameToken[filters.Data.Count];
                    for (var i = 0; i < filters.Data.Count; i++)
                    {
                        var filterToken = filters.Data[i];
                        var filterName = (NameToken)filterToken;
                        result[i] = filterName;
                    }

                    return GetNamedFilters(result);
                case NameToken name:
                    return GetNamedFilters(new[] {name});
                default:
                    throw new PdfDocumentFormatException($"The filter for the stream was not a valid object. Expected name or array, instead got: {token}.");
            }
        }
    }
}