namespace UglyToad.PdfPig.Tests.Images
{
    using System.IO.Compression;
    using System.Text;

    /// <summary>
    /// A minimal PNG encoder for tests, independent of the library code. It supports every color type, bit depth
    /// and both interlace methods, and cycles through all five filter types row by row.
    /// </summary>
    internal static class TestPngEncoder
    {
        public const byte Gray = 0;
        public const byte Rgb = 2;
        public const byte Palette = 3;
        public const byte GrayAlpha = 4;
        public const byte Rgba = 6;

        // Adam7: start row, start column, row increment, column increment.
        private static readonly int[][] Passes =
        [
            [0, 0, 8, 8],
            [0, 4, 8, 8],
            [4, 0, 8, 4],
            [0, 2, 4, 4],
            [2, 0, 4, 2],
            [0, 1, 2, 2],
            [1, 0, 2, 1]
        ];

        public static int SamplesPerPixel(byte colorType) => colorType switch
        {
            Gray => 1,
            Rgb => 3,
            Palette => 1,
            GrayAlpha => 2,
            Rgba => 4,
            _ => throw new ArgumentOutOfRangeException(nameof(colorType))
        };

        /// <summary>
        /// Encode a PNG.
        /// </summary>
        /// <param name="width">Width in pixels.</param>
        /// <param name="height">Height in pixels.</param>
        /// <param name="bitDepth">Bit depth of each sample.</param>
        /// <param name="colorType">PNG color type.</param>
        /// <param name="samples">Row-major samples, <see cref="SamplesPerPixel"/> values for each pixel.</param>
        /// <param name="interlaced">Whether to use Adam7.</param>
        /// <param name="plte">The PLTE chunk data, if any.</param>
        /// <param name="trns">The tRNS chunk data, if any.</param>
        public static byte[] Encode(int width, int height, byte bitDepth, byte colorType, int[] samples, bool interlaced, byte[] plte = null, byte[] trns = null)
        {
            var spp = SamplesPerPixel(colorType);
            if (samples.Length != width * height * spp)
            {
                throw new ArgumentException("Wrong number of samples.", nameof(samples));
            }

            var raw = new MemoryStream();
            var rowCounter = 0;

            if (!interlaced)
            {
                WriteImage(raw, width, height, bitDepth, spp, (x, y, s) => samples[(y * width + x) * spp + s], ref rowCounter);
            }
            else
            {
                foreach (var pass in Passes)
                {
                    var passWidth = (width - pass[1] + pass[3] - 1) / pass[3];
                    var passHeight = (height - pass[0] + pass[2] - 1) / pass[2];
                    if (passWidth <= 0 || passHeight <= 0)
                    {
                        continue;
                    }

                    WriteImage(raw, passWidth, passHeight, bitDepth, spp,
                        (x, y, s) => samples[((pass[0] + y * pass[2]) * width + pass[1] + x * pass[3]) * spp + s],
                        ref rowCounter);
                }
            }

            var output = new MemoryStream();
            output.Write([137, 80, 78, 71, 13, 10, 26, 10], 0, 8);

            var ihdr = new byte[13];
            WriteInt(ihdr, 0, width);
            WriteInt(ihdr, 4, height);
            ihdr[8] = bitDepth;
            ihdr[9] = colorType;
            ihdr[12] = (byte)(interlaced ? 1 : 0);
            WriteChunk(output, "IHDR", ihdr);

            if (plte != null)
            {
                WriteChunk(output, "PLTE", plte);
            }

            if (trns != null)
            {
                WriteChunk(output, "tRNS", trns);
            }

            WriteChunk(output, "IDAT", ZlibCompress(raw.ToArray()));
            WriteChunk(output, "IEND", []);

            return output.ToArray();
        }

        private static void WriteImage(Stream raw, int width, int height, byte bitDepth, int spp, Func<int, int, int, int> sample, ref int rowCounter)
        {
            var bitsPerPixel = bitDepth * spp;
            var rowBytes = (width * bitsPerPixel + 7) / 8;
            var bpp = Math.Max(1, bitsPerPixel / 8);

            var previous = new byte[rowBytes];
            for (var y = 0; y < height; y++)
            {
                var row = new byte[rowBytes];
                var bit = 0;
                for (var x = 0; x < width; x++)
                {
                    for (var s = 0; s < spp; s++)
                    {
                        var value = sample(x, y, s);
                        if (bitDepth == 16)
                        {
                            row[bit / 8] = (byte)(value >> 8);
                            row[bit / 8 + 1] = (byte)value;
                        }
                        else
                        {
                            row[bit / 8] |= (byte)(value << (8 - bitDepth - (bit % 8)));
                        }

                        bit += bitDepth;
                    }
                }

                var filter = (byte)(rowCounter++ % 5);
                raw.WriteByte(filter);
                for (var i = 0; i < rowBytes; i++)
                {
                    int left = i >= bpp ? row[i - bpp] : 0;
                    int above = y > 0 ? previous[i] : 0;
                    int aboveLeft = y > 0 && i >= bpp ? previous[i - bpp] : 0;
                    var predictor = filter switch
                    {
                        0 => 0,
                        1 => left,
                        2 => above,
                        3 => (left + above) / 2,
                        _ => Paeth(left, above, aboveLeft)
                    };

                    raw.WriteByte((byte)(row[i] - predictor));
                }

                previous = row;
            }
        }

        private static int Paeth(int a, int b, int c)
        {
            var p = a + b - c;
            var pa = Math.Abs(p - a);
            var pb = Math.Abs(p - b);
            var pc = Math.Abs(p - c);
            if (pa <= pb && pa <= pc)
            {
                return a;
            }

            return pb <= pc ? b : c;
        }

        private static byte[] ZlibCompress(byte[] data)
        {
            var output = new MemoryStream();
            output.WriteByte(0x78);
            output.WriteByte(0x9C);
            using (var deflate = new DeflateStream(output, CompressionLevel.Optimal, true))
            {
                deflate.Write(data, 0, data.Length);
            }

            uint a = 1, b = 0;
            foreach (var d in data)
            {
                a = (a + d) % 65521;
                b = (b + a) % 65521;
            }

            var adler = new byte[4];
            WriteInt(adler, 0, (int)((b << 16) | a));
            output.Write(adler, 0, 4);
            return output.ToArray();
        }

        private static void WriteChunk(Stream output, string name, byte[] data)
        {
            var length = new byte[4];
            WriteInt(length, 0, data.Length);
            output.Write(length, 0, 4);

            var nameBytes = Encoding.ASCII.GetBytes(name);
            output.Write(nameBytes, 0, 4);
            output.Write(data, 0, data.Length);

            var crc = 0xFFFFFFFFu;
            foreach (var d in nameBytes.Concat(data))
            {
                crc ^= d;
                for (var k = 0; k < 8; k++)
                {
                    crc = (crc & 1) != 0 ? 0xEDB88320u ^ (crc >> 1) : crc >> 1;
                }
            }

            var crcBytes = new byte[4];
            WriteInt(crcBytes, 0, (int)(crc ^ 0xFFFFFFFFu));
            output.Write(crcBytes, 0, 4);
        }

        private static void WriteInt(byte[] buffer, int offset, int value)
        {
            buffer[offset] = (byte)(value >> 24);
            buffer[offset + 1] = (byte)(value >> 16);
            buffer[offset + 2] = (byte)(value >> 8);
            buffer[offset + 3] = (byte)value;
        }
    }
}
