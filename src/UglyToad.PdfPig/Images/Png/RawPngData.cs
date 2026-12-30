namespace UglyToad.PdfPig.Images.Png
{
    using System;

/// <summary>
    /// Provides convenience methods for indexing into a raw byte array to extract pixel values.
    /// </summary>
    internal sealed class RawPngData
    {
        private readonly byte[] data;
        private readonly int bytesPerPixel;
        private readonly Palette? palette;
        private readonly ColorType colorType;
        private readonly int bitDepth;
        private readonly int rowStride;

        /// <summary>
        /// Create a new <see cref="RawPngData"/>.
        /// </summary>
        /// <param name="data">The decoded pixel data as bytes, in the layout returned by <see cref="Decoder.Decode"/>.</param>
        /// <param name="bytesPerPixel">The number of bytes in each pixel.</param>
        /// <param name="samplesPerPixel">The number of samples in each pixel.</param>
        /// <param name="palette">The palette for the image.</param>
        /// <param name="imageHeader">The image header.</param>
        public RawPngData(byte[] data, int bytesPerPixel, byte samplesPerPixel, Palette? palette, ImageHeader imageHeader)
        {
            this.data = data ?? throw new ArgumentNullException(nameof(data));
            this.bytesPerPixel = bytesPerPixel;
            this.palette = palette;

            colorType = imageHeader.ColorType;
            bitDepth = imageHeader.BitDepth;

            // Each row is a filter type byte followed by the packed samples, for both interlace methods.
            rowStride = Decoder.BytesPerScanline(imageHeader, imageHeader.Width, samplesPerPixel) + 1;
        }

        public Pixel GetPixel(int x, int y)
        {
            var rowStart = (y * rowStride) + 1;

            if (palette != null)
            {
                return palette.GetPixel(GetPackedSample(rowStart, x));
            }

            if (bitDepth < 8)
            {
                // Grayscale with 1, 2 or 4 bits, scaled to 8 bits.
                var gray = (byte)(GetPackedSample(rowStart, x) * 255 / ((1 << bitDepth) - 1));
                return new Pixel(gray, gray, gray, 255, true);
            }

            var pixelStartIndex = rowStart + (bytesPerPixel * x);

            var first = data[pixelStartIndex];

            switch (bytesPerPixel)
            {
                case 1:
                    return new Pixel(first, first, first, 255, true);
                case 2:
                    switch (colorType)
                    {
                        case ColorType.None:
                        {
                            byte second = data[pixelStartIndex + 1];
                            var value = ToSingleByte(first, second);
                            return new Pixel(value, value, value, 255, true);

                        }
                        default:
                            return new Pixel(first, first, first, data[pixelStartIndex + 1], true);
                    }

                case 3:
                    return new Pixel(first, data[pixelStartIndex + 1], data[pixelStartIndex + 2], 255, false);
                case 4:
                    switch (colorType)
                    {
                        case ColorType.None | ColorType.AlphaChannelUsed:
                        {
                            var second = data[pixelStartIndex + 1];
                            var firstAlpha = data[pixelStartIndex + 2];
                            var secondAlpha = data[pixelStartIndex + 3];
                            var gray = ToSingleByte(first, second);
                            var alpha = ToSingleByte(firstAlpha, secondAlpha);
                            return new Pixel(gray, gray, gray, alpha, true);
                        }
                        default:
                            return new Pixel(first, data[pixelStartIndex + 1], data[pixelStartIndex + 2], data[pixelStartIndex + 3], false);
                    }
                case 6:
                    return new Pixel(first, data[pixelStartIndex + 2], data[pixelStartIndex + 4], 255, false);
                case 8:
                    var pos = pixelStartIndex;

                    // 16 bit precision - 2 bytes  
                    var R = ToSingleByte(data[pos++], data[pos++]);
                    var G = ToSingleByte(data[pos++], data[pos++]);
                    var B = ToSingleByte(data[pos++], data[pos++]);
                    var A = ToSingleByte(data[pos++], data[pos++]);

                    var pixel = new Pixel(R, G, B, A, false);

                    return pixel;
                default:
                    throw new InvalidOperationException($"Unrecognized number of bytes per pixel: {bytesPerPixel}.");
            }
        }

        /// <summary>
        /// Reads the sample of a pixel with a single sample of <see cref="bitDepth"/> bits (1, 2, 4 or 8).
        /// </summary>
        private int GetPackedSample(int rowStart, int x)
        {
            if (bitDepth == 8)
            {
                return data[rowStart + x];
            }

            var pixelsPerByte = 8 / bitDepth;
            var b = data[rowStart + (x / pixelsPerByte)];
            var withinByteIndex = x % pixelsPerByte;
            var rightShift = 8 - ((withinByteIndex + 1) * bitDepth);
            return (b >> rightShift) & ((1 << bitDepth) - 1);
        }

        private static byte ToSingleByte(byte first, byte second)
        {
            var us = (first << 8) + second;
            var result = (byte)Math.Round((255 * us) / (double)ushort.MaxValue);
            return result;
        }
    }
}