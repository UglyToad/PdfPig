namespace UglyToad.PdfPig.Images.Png
{
    using System;

    internal static class Decoder
    {
        public static (byte bytesPerPixel, byte samplesPerPixel) GetBytesAndSamplesPerPixel(ImageHeader header)
        {
            var bitDepthCorrected = (header.BitDepth + 7) / 8;

            var samplesPerPixel = SamplesPerPixel(header);

            return ((byte)(samplesPerPixel * bitDepthCorrected), samplesPerPixel);
        }

        /// <summary>
        /// The number of bytes in a row of <paramref name="width"/> pixels, without the filter type byte.
        /// </summary>
        public static int BytesPerScanline(ImageHeader header, int width, byte samplesPerPixel)
        {
            // Samples below 8 bits are packed, and each row starts on a byte boundary.
            return (int)((((long)width * header.BitDepth * samplesPerPixel) + 7) / 8);
        }

        /// <summary>
        /// Reverses the filters and the interlacing. In the result, each row of the image is a filter type byte and then
        /// the packed samples, for both interlace methods.
        /// </summary>
        public static byte[] Decode(byte[] decompressedData, ImageHeader header, byte bytesPerPixel, byte samplesPerPixel)
        {
            switch (header.InterlaceMethod)
            {
                case InterlaceMethod.None:
                    {
                        var bytesPerScanline = BytesPerScanline(header, header.Width, samplesPerPixel);

                        var currentRowStartByteAbsolute = 1;
                        for (var rowIndex = 0; rowIndex < header.Height; rowIndex++)
                        {
                            var filterType = (FilterType)decompressedData[currentRowStartByteAbsolute - 1];

                            var previousRowStartByteAbsolute = (rowIndex) + (bytesPerScanline * (rowIndex - 1));

                            var end = currentRowStartByteAbsolute + bytesPerScanline;
                            for (var currentByteAbsolute = currentRowStartByteAbsolute; currentByteAbsolute < end; currentByteAbsolute++)
                            {
                                ReverseFilter(decompressedData, filterType, previousRowStartByteAbsolute, currentRowStartByteAbsolute, currentByteAbsolute, currentByteAbsolute - currentRowStartByteAbsolute, bytesPerPixel);
                            }

                            currentRowStartByteAbsolute += bytesPerScanline + 1;
                        }

                        return decompressedData;
                    }
                case InterlaceMethod.Adam7:
                    {
                        var bitsPerPixel = header.BitDepth * samplesPerPixel;
                        var newBytesPerRow = BytesPerScanline(header, header.Width, samplesPerPixel) + 1;

                        // The rows of the passes never need fewer bytes than the rows of the image.
                        if ((long)header.Height * newBytesPerRow > decompressedData.Length)
                        {
                            throw new InvalidOperationException($"The image data is too short, found {decompressedData.Length} bytes: {header}.");
                        }

                        var newBytes = new byte[header.Height * newBytesPerRow];
                        var i = 0;
                        // 7 passes
                        for (var pass = 0; pass < 7; pass++)
                        {
                            var numberOfScanlines = Adam7.GetNumberOfScanlinesInPass(header, pass);
                            var numberOfPixelsPerScanline = Adam7.GetPixelsPerScanlineInPass(header, pass);

                            if (numberOfScanlines <= 0 || numberOfPixelsPerScanline <= 0)
                            {
                                continue;
                            }

                            var bytesPerScanline = BytesPerScanline(header, numberOfPixelsPerScanline, samplesPerPixel);

                            // Each pass is filtered as a separate image, so its first row has no row above (a negative start).
                            var previousStartRowByteAbsolute = -bytesPerScanline;

                            for (var scanlineIndex = 0; scanlineIndex < numberOfScanlines; scanlineIndex++)
                            {
                                var filterType = (FilterType)decompressedData[i++];
                                var rowStartByte = i;

                                for (var byteIndex = 0; byteIndex < bytesPerScanline; byteIndex++)
                                {
                                    ReverseFilter(decompressedData, filterType, previousStartRowByteAbsolute, rowStartByte, i, byteIndex, bytesPerPixel);
                                    i++;
                                }

                                for (var j = 0; j < numberOfPixelsPerScanline; j++)
                                {
                                    var pixelIndex = Adam7.GetPixelIndexForScanlineInPass(header, pass, scanlineIndex, j);
                                    var newRowStart = (newBytesPerRow * pixelIndex.y) + 1;

                                    if (bitsPerPixel < 8)
                                    {
                                        var sourceBit = j * bitsPerPixel;
                                        var targetBit = pixelIndex.x * bitsPerPixel;
                                        var sample = (decompressedData[rowStartByte + (sourceBit / 8)] >> (8 - bitsPerPixel - (sourceBit % 8))) & ((1 << bitsPerPixel) - 1);
                                        newBytes[newRowStart + (targetBit / 8)] |= (byte)(sample << (8 - bitsPerPixel - (targetBit % 8)));
                                    }
                                    else
                                    {
                                        Array.Copy(decompressedData, rowStartByte + (j * bytesPerPixel), newBytes, newRowStart + (pixelIndex.x * bytesPerPixel), bytesPerPixel);
                                    }
                                }

                                previousStartRowByteAbsolute = rowStartByte;
                            }
                        }

                        return newBytes;
                    }
                default:
                    throw new ArgumentOutOfRangeException($"Invalid interlace method: {header.InterlaceMethod}.");
            }
        }
        
        private static byte SamplesPerPixel(ImageHeader header)
        {
            switch (header.ColorType)
            {
                case ColorType.None:
                    return 1;
                case ColorType.PaletteUsed:
                case ColorType.PaletteUsed | ColorType.ColorUsed:
                    return 1;
                case ColorType.ColorUsed:
                    return 3;
                case ColorType.AlphaChannelUsed:
                    return 2;
                case ColorType.ColorUsed | ColorType.AlphaChannelUsed:
                    return 4;
                default:
                    return 0;
            }
        }

        private static void ReverseFilter(byte[] data, FilterType type, int previousRowStartByteAbsolute, int rowStartByteAbsolute, int byteAbsolute, int rowByteIndex, int bytesPerPixel)
        {
            byte GetLeftByteValue()
            {
                var leftIndex = rowByteIndex - bytesPerPixel;
                var leftValue = leftIndex >= 0 ? data[rowStartByteAbsolute + leftIndex] : (byte)0;
                return leftValue;
            }

            byte GetAboveByteValue()
            {
                var upIndex = previousRowStartByteAbsolute + rowByteIndex;
                return upIndex >= 0 ? data[upIndex] : (byte)0;
            }

            byte GetAboveLeftByteValue()
            {
                var index = previousRowStartByteAbsolute + rowByteIndex - bytesPerPixel;
                return index < previousRowStartByteAbsolute || previousRowStartByteAbsolute < 0 ? (byte)0 : data[index];
            }

            // Moved out of the switch for performance.
            if (type == FilterType.Up)
            {
                var above = previousRowStartByteAbsolute + rowByteIndex;
                if (above < 0)
                {
                    return;
                }

                data[byteAbsolute] += data[above];
                return;
            }
            
            if (type == FilterType.Sub)
            {
                var leftIndex = rowByteIndex - bytesPerPixel;
                if (leftIndex < 0)
                {
                    return;
                }

                data[byteAbsolute] += data[rowStartByteAbsolute + leftIndex];
                return;
            }

            switch (type)
            {
                case FilterType.None:
                    return;
                case FilterType.Average:
                    data[byteAbsolute] += (byte)((GetLeftByteValue() + GetAboveByteValue()) / 2);
                    break;
                case FilterType.Paeth:
                    var a = GetLeftByteValue();
                    var b = GetAboveByteValue();
                    var c = GetAboveLeftByteValue();
                    data[byteAbsolute] += GetPaethValue(a, b, c);
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(type), type, null);
            }
        }

        /// <summary>
        /// Computes a simple linear function of the three neighboring pixels (left, above, upper left),
        /// then chooses as predictor the neighboring pixel closest to the computed value.
        /// </summary>
        private static byte GetPaethValue(byte a, byte b, byte c)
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
    }
}
