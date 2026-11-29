namespace UglyToad.PdfPig.Writer
{
    using System;
    using System.Collections.Generic;
    using Filters;
    using Tokens;

    internal static class DataCompressor
    {
        /// <summary>
        /// Compresses the bytes, without copying them on .NET.
        /// </summary>
        public static byte[] CompressBytes(ReadOnlyMemory<byte> bytes) => FlateFilter.Encode(bytes);

        public static StreamToken CompressToStream(byte[] bytes)
        {
            var compressed = CompressBytes(bytes);
            var stream = new StreamToken(new DictionaryToken(new Dictionary<NameToken, IToken>
            {
                { NameToken.Length, new NumericToken(compressed.Length) },
                { NameToken.Length1, new NumericToken(bytes.Length) },
                { NameToken.Filter, new ArrayToken(new []{ NameToken.FlateDecode }) }
            }), compressed);

            return stream;
        }
    }
}
