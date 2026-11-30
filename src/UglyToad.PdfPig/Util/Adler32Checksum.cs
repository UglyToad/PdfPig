namespace UglyToad.PdfPig.Util
{
    using System;

    /// <summary>
    /// Used to calculate the Adler-32 checksum used for ZLIB data in accordance with 
    /// RFC 1950: ZLIB Compressed Data Format Specification.
    /// </summary>
    public static class Adler32Checksum
    {
        // Both sums (s1 and s2) are done modulo 65521.
        private const uint AdlerModulus = 65521;

        // s2 cannot overflow within this many bytes, so the sums are reduced once per block (NMAX in zlib's adler32.c).
        private const int MaximumBlockLength = 5552;

        /// <summary>
        /// Calculate the Adler-32 checksum for some data.
        /// </summary>
        public static int Calculate(ReadOnlySpan<byte> data)
        {
            return unchecked((int)Update(1, data));
        }

        /// <summary>
        /// Continues the Adler-32 checksum of earlier data with more data. The checksum of no data is 1.
        /// </summary>
        internal static uint Update(uint checksum, ReadOnlySpan<byte> data)
        {
            // s1 is the sum of all bytes.
            var s1 = checksum & 0xFFFF;

            // s2 is the sum of all s1 values.
            var s2 = checksum >> 16;

            while (data.Length > 0)
            {
                var block = data.Slice(0, Math.Min(data.Length, MaximumBlockLength));

                foreach (var b in block)
                {
                    s1 += b;
                    s2 += s1;
                }

                s1 %= AdlerModulus;
                s2 %= AdlerModulus;
                data = data.Slice(block.Length);
            }

            // The Adler-32 checksum is stored as s2*65536 + s1.
            return s2 * 65536 + s1;
        }
    }
}
