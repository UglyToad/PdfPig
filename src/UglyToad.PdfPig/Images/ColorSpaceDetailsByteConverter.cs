namespace UglyToad.PdfPig.Images
{
    using Content;
    using Filters;
    using Graphics.Colors;
    using System;
    using System.Collections.Generic;
    using UglyToad.PdfPig.Graphics.Core;

    /// <summary>
    /// Utility for working with the bytes in <see cref="IPdfImage"/>s and converting according to their <see cref="ColorSpaceDetails"/>.s
    /// </summary>
    public static class ColorSpaceDetailsByteConverter
    {
        /// <summary>
        /// Converts the output bytes (if available) of <see cref="IPdfImage.TryGetBytesAsMemory"/>
        /// to actual pixel values using the <see cref="IPdfImage.ColorSpaceDetails"/>. For most images this doesn't
        /// change the data but for <see cref="ColorSpace.Indexed"/> it will convert the bytes which are indexes into the
        /// real pixel data into the real pixel data.
        /// </summary>
        /// <remarks>
        /// Reads the data as the overload with a Decode array does; see its remarks.
        /// </remarks>
        public static Span<byte> Convert(ColorSpaceDetails details, Span<byte> decoded, int bitsPerComponent, int imageWidth, int imageHeight)
        {
            return Convert(details, decoded, bitsPerComponent, imageWidth, imageHeight, null, RenderingIntent.RelativeColorimetric);
        }

        /// <summary>
        /// Converts the output bytes (if available) of <see cref="IPdfImage.TryGetBytesAsMemory"/>
        /// to actual pixel values using the <see cref="IPdfImage.ColorSpaceDetails"/>, applying the image's
        /// <paramref name="decode"/> array before the colour space transform.
        /// </summary>
        /// <remarks>
        /// The Decode array (PDF 2.0, 8.9.5.10) maps each raw sample value to a value in the colour-space range
        /// before the colour space transform is applied. An empty or null <paramref name="decode"/> means "use the
        /// colour space default" (which is a no-op for the common case).
        /// <para>
        /// The bytes in <paramref name="decoded"/> are left as they are. The result may share memory with
        /// <paramref name="decoded"/>, for instance when nothing needs converting.
        /// </para>
        /// <para>
        /// Samples after the last row are left out. If the data ends early but holds at least half of the image's
        /// samples, the missing samples are 0. With less, the result is empty, as it is for an image without samples
        /// or with more samples than an array holds.
        /// </para>
        /// </remarks>
        public static Span<byte> Convert(ColorSpaceDetails details, Span<byte> decoded, int bitsPerComponent, int imageWidth, int imageHeight,
            IReadOnlyList<double>? decode, RenderingIntent intent)
        {
            if (decoded.IsEmpty)
            {
                return [];
            }

            if (details is null)
            {
                return decoded;
            }

            var numberOfComponents = details.NumberOfColorComponents;
            if (imageWidth <= 0 || imageHeight <= 0 || numberOfComponents <= 0)
            {
                return [];
            }

            // An image with more samples than an array holds cannot be converted.
            var samplesPerRow = (long)imageWidth * numberOfComponents;
            if (samplesPerRow > DecodeBuffer.MaximumCapacity || samplesPerRow * imageHeight > DecodeBuffer.MaximumCapacity)
            {
                return [];
            }

            var size = (int)(samplesPerRow * imageHeight);

            // The caller's bytes are usually the image's own, which TryGetBytesAsMemory returns again on every
            // call, so they are only read. Once a step has written the samples to a buffer of its own, the steps
            // after it can work in place.
            var ownsBuffer = false;

            if (bitsPerComponent != 8)
            {
                // Unpack components such that they occupy one byte each
                decoded = UnpackComponents(decoded, bitsPerComponent, (int)samplesPerRow, imageHeight);
                ownsBuffer = true;
            }

            if (decoded.Length > size)
            {
                // Rows of 8 or 16 bits a sample have no padding (ISO 32000-1, 8.9.3), so as in PDFBox, MuPDF and
                // poppler the data after the last row is left out, see https://github.com/UglyToad/PdfPig/issues/1183
                decoded = decoded.Slice(0, size);
            }
            else if (decoded.Length < size)
            {
                // The data ends early, see PDFBOX-492-4.jar-8.pdf, page 2. As in MuPDF, and PDFBox at 8 bits a sample,
                // the missing samples are 0, but only when at least half of the samples are there, so the buffer holds
                // at most twice the samples in the data.
                if (2L * decoded.Length < size)
                {
                    return [];
                }

                var padded = new byte[size];
                decoded.CopyTo(padded);
                decoded = padded;
                ownsBuffer = true;
            }

            decoded = ApplyDecode(decoded, ref ownsBuffer, details, decode, bitsPerComponent);

            return ownsBuffer ? details.TransformInPlace(decoded, intent) : details.Transform(decoded, intent);
        }

        /// <summary>
        /// Returns <paramref name="samples"/> when the Decode array leaves them as they are. Otherwise the decoded
        /// samples go to <paramref name="samples"/> if <paramref name="ownsSamples"/> is set, or to a new buffer,
        /// which the caller then owns.
        /// </summary>
        private static Span<byte> ApplyDecode(Span<byte> samples, scoped ref bool ownsSamples, ColorSpaceDetails details, IReadOnlyList<double>? decode, int bitsPerComponent)
        {
            if (bitsPerComponent == 16)
            {
                // bpc passed to ApplyDecode reflects the *post-unpack* sample range:
                //   - 16bpc is reduced to its 8-bit high-byte equivalent inside UnpackComponents.
                //   - sub-8bpc samples remain in [0, 2^bpc - 1] after unpacking.
                bitsPerComponent = 8;
            }

            int components = details.NumberOfColorComponents;
            int sampleMax = (1 << bitsPerComponent) - 1;
            if (sampleMax <= 0)
            {
                return samples;
            }

            Span<double> defaults = components <= 32 ? stackalloc double[2 * components] : new double[2 * components];
            details.GetDefaultDecode(bitsPerComponent, defaults);

            bool isIndexed = details.Type == ColorSpace.Indexed;
            bool hasDecode = decode is not null && decode.Count >= components * 2;

            // Fast path: the byte would come out as it went in.
            //   - Indexed: the default Decode is the identity at any bit depth (S -> S).
            //   - Non-Indexed 8bpc: the sample already IS the position within the default range, which is
            //     exactly what a byte encodes (see below), so the round trip cancels.
            // Sub-8bpc still has to be stretched from [0, 2^bpc - 1] to [0, 255].
            if (!hasDecode || IsDefaultDecode(decode!, components, defaults))
            {
                if (isIndexed || bitsPerComponent == 8)
                {
                    return samples;
                }
            }

            Span<byte> target = ownsSamples ? samples : new byte[samples.Length];
            ownsSamples = true;

            // Per PDF 2.0 8.9.5.10, for each component c with raw sample S in [0, sampleMax]:
            //     x_c = Dmin_c + S * (Dmax_c - Dmin_c) / sampleMax
            //
            // What the byte then holds differs by colour space:
            //   - Indexed: x_c is the palette index itself, kept as-is in [0, sampleMax].
            //   - Non-Indexed: a byte cannot hold an L* of 100 or a negative a*, so it holds x_c's
            //     POSITION within the component's default range, scaled to [0, 255]. The colour space
            //     reverses this in its Transform via DecodeRawComponents, so the pair round-trips. For the
            //     usual [0, 1] space position and value coincide and this is the historical behaviour.
            for (int i = 0; i < samples.Length; i++)
            {
                int c = i % components;
                double defaultMin = defaults[c * 2];
                double defaultMax = defaults[c * 2 + 1];

                double dMin = hasDecode ? decode![c * 2] : defaultMin;
                double dMax = hasDecode ? decode![c * 2 + 1] : defaultMax;
                double x = dMin + samples[i] * (dMax - dMin) / sampleMax;

                double outputScale;
                int outputMax;
                if (isIndexed)
                {
                    outputScale = 1.0;
                    outputMax = sampleMax;
                }
                else
                {
                    double span = defaultMax - defaultMin;

                    // A degenerate range (Lab /Range [0 0 0 0] is legal) pins every sample to the single
                    // valid value, which is position zero.
                    x = span == 0.0 ? 0.0 : (x - defaultMin) / span;
                    outputScale = 255.0;
                    outputMax = 255;
                }

                int rounded = (int)Math.Round(x * outputScale, MidpointRounding.AwayFromZero);
                if (rounded < 0)
                {
                    rounded = 0;
                }
                else if (rounded > outputMax)
                {
                    rounded = outputMax;
                }

                target[i] = (byte)rounded;
            }

            return target;
        }

        private static bool IsDefaultDecode(IReadOnlyList<double> decode, int components, ReadOnlySpan<double> defaults)
        {
            for (int c = 0; c < components; c++)
            {
                if (decode[c * 2] != defaults[c * 2] || decode[c * 2 + 1] != defaults[c * 2 + 1])
                {
                    return false;
                }
            }

            return true;
        }

        private static Span<byte> UnpackComponents(ReadOnlySpan<byte> input, int bitsPerComponent, int samplesPerRow, int rows)
        {
            if (bitsPerComponent == 16) // Example with MOZILLA-3136-0.pdf (page 3)
            {
                int size = input.Length / 2;
                Span<byte> unpacked16 = new byte[size];

                for (int b = 0; b < size; ++b)
                {
                    int i = 2 * b;
                    // Convert to UInt16 and divide by 256
                    unpacked16[b] = (byte)((ushort)(input[i + 1] | input[i] << 8) / 256);
                }

                return unpacked16;
            }

            if (bitsPerComponent is not (1 or 2 or 4))
            {
                throw new ArgumentOutOfRangeException(nameof(bitsPerComponent), bitsPerComponent, "Must be 1, 2, 4, 8 or 16.");
            }

            // Each row starts on a byte boundary (ISO 32000-1, 8.9.3). Rows past the image's height are left out,
            // and a row that ends early holds only the samples of its bytes.
            int rowLength = (int)((((long)samplesPerRow * bitsPerComponent) + 7) / 8);
            if (rowLength <= 0)
            {
                return [];
            }

            int fullRows = input.Length / rowLength;
            int rest = input.Length % rowLength;
            int samples;
            if (fullRows >= rows)
            {
                samples = rows * samplesPerRow;
            }
            else
            {
                samples = (fullRows * samplesPerRow) + (rest * (8 / bitsPerComponent));
                rows = rest == 0 ? fullRows : fullRows + 1;
            }

            int end = 8 - bitsPerComponent;

            // The padding bits at the end of a row unpack into the start of the next row, which then writes over them.
            Span<byte> unpacked = new byte[samples + (8 / bitsPerComponent)];

            int right = (int)Math.Pow(2, bitsPerComponent) - 1;

            for (int y = 0; y < rows; y++)
            {
                int u = y * samplesPerRow;
                foreach (byte b in input.Slice(y * rowLength, Math.Min(rowLength, input.Length - (y * rowLength))))
                {
                    for (int i = end; i >= 0; i -= bitsPerComponent)
                    {
                        unpacked[u++] = (byte)((b >> i) & right);
                    }
                }
            }

            return unpacked.Slice(0, samples);
        }
    }
}
