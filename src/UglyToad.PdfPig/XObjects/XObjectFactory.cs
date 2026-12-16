namespace UglyToad.PdfPig.XObjects
{
    using System;
    using System.Linq;
    using Content;
    using Core;
    using Filters;
    using Graphics;
    using Graphics.Colors;
    using Graphics.Core;
    using Images;
    using Parser.Parts;
    using Tokenization.Scanner;
    using Tokens;
    using Util;

    /// <summary>
    /// External Object (XObject) factory.
    /// </summary>
    public static class XObjectFactory
    {
        private static DictionaryToken Resolve(DictionaryToken streamDictionary, IPdfTokenScanner pdfScanner)
        {
            if (streamDictionary.TryGet(NameToken.ColorSpace, out var rawColorSpace)
                && DirectObjectFinder.TryGet(rawColorSpace, pdfScanner, out ArrayToken? rawColorSpaceArray)
                && rawColorSpaceArray.Length > 0
                && rawColorSpaceArray.Data[0] is NameToken)
            {
                // Avoid resolving the ColorSpace here (this can be a profile stream of an /ICCBased
                // or the lookup table of an /Indexed). ColorSpaceDetailsParser resolves the elements it
                // needs through the scanner anyway.
                return streamDictionary.Without(NameToken.ColorSpace)
                    .Resolve(pdfScanner)!
                    .With(NameToken.ColorSpace, rawColorSpaceArray);
            }
            
            return streamDictionary.Resolve(pdfScanner)!;
        }
        
        /// <summary>
        /// Read the XObject image.
        /// </summary>
        public static XObjectImage ReadImage(XObjectContentRecord xObject,
            IPdfTokenScanner pdfScanner,
            ILookupFilterProvider filterProvider,
            IResourceStore resourceStore,
            ParsingOptions options)
            => ReadImage(xObject, pdfScanner, filterProvider, resourceStore, options, false);

        // The /Mask of an image is read with isMask, which ignores its own /Mask: an image mask shall not have one, and
        // reading it could start a chain or a cycle of masks.
        private static XObjectImage ReadImage(XObjectContentRecord xObject,
            IPdfTokenScanner pdfScanner,
            ILookupFilterProvider filterProvider,
            IResourceStore resourceStore,
            ParsingOptions options,
            bool isMask)
        {
            if (xObject is null)
            {
                throw new ArgumentNullException(nameof(xObject));
            }

            if (xObject.Type != XObjectType.Image)
            {
                throw new InvalidOperationException($"Cannot create an image from an XObject with type: {xObject.Type}.");
            }

            var dictionary = Resolve(xObject.Stream.StreamDictionary, pdfScanner);
            
            var bounds = xObject.AppliedTransformation.Transform(new PdfRectangle(new PdfPoint(0, 0), new PdfPoint(1, 1)));

            var width = dictionary.GetInt(NameToken.Width);
            var height = dictionary.GetInt(NameToken.Height);

            var isImageMask = dictionary.TryGet(NameToken.ImageMask, out BooleanToken isMaskToken) && isMaskToken.Data;

            XObjectImage? softMaskImage = null;
            if (dictionary.TryGet(NameToken.Smask, pdfScanner, out StreamToken? sMaskToken))
            {
                if (!sMaskToken.StreamDictionary.TryGet(NameToken.Subtype, out NameToken softMaskSubType) || !softMaskSubType.Equals(NameToken.Image))
                {
                    throw new Exception("The SMask dictionary does not contain a 'Subtype' entry, or its value is not 'Image'.");
                }

                if (!sMaskToken.StreamDictionary.TryGet(NameToken.ColorSpace, out NameToken softMaskColorSpace) || !softMaskColorSpace.Equals(NameToken.Devicegray))
                {
                    throw new Exception("The SMask dictionary does not contain a 'ColorSpace' entry, or its value is not 'Devicegray'.");
                }

                if (sMaskToken.StreamDictionary.ContainsKey(NameToken.Mask) || sMaskToken.StreamDictionary.ContainsKey(NameToken.Smask))
                {
                    throw new Exception("The SMask dictionary contains a 'Mask' or 'Smask' entry.");
                }

                XObjectContentRecord softMaskImageRecord = new XObjectContentRecord(XObjectType.Image,
                    sMaskToken,
                    TransformationMatrix.Identity,
                    xObject.DefaultRenderingIntent, // Ignored
                    DeviceGrayColorSpaceDetails.Instance);

                softMaskImage = ReadImage(softMaskImageRecord, pdfScanner, filterProvider, resourceStore, options);
            }
            else if (!isMask && dictionary.TryGet(NameToken.Mask, out StreamToken maskStream))
            {
                if (!options.UseLenientParsing && maskStream.StreamDictionary.ContainsKey(NameToken.ColorSpace))
                {
                    // As per Pdf Specifications:
                    // "The image dictionary shall not contain a ColorSpace entry because sample values represent masking properties (1 bit per sample) rather than colours.".
                    throw new PdfDocumentFormatException("The SMask dictionary contains a 'ColorSpace'.");
                }

                // Stencil masking
                XObjectContentRecord maskImageRecord = new XObjectContentRecord(XObjectType.Image,
                    maskStream,
                    TransformationMatrix.Identity,
                    xObject.DefaultRenderingIntent,
                    null);

                softMaskImage = ReadImage(maskImageRecord, pdfScanner, filterProvider, resourceStore, options, true);
            }

            var isJpxDecode = dictionary.TryGet(NameToken.Filter, out NameToken filterName) && filterName.Equals(NameToken.JpxDecode);

            int bitsPerComponent;
            if (isImageMask)
            {
                bitsPerComponent = 1;
            }
            else
            {
                if (isJpxDecode)
                {
                    // Optional for JPX
                    if (dictionary.TryGet(NameToken.BitsPerComponent, out NumericToken? bitsPerComponentToken))
                    {
                        bitsPerComponent = bitsPerComponentToken.Int;
                        System.Diagnostics.Debug.Assert(bitsPerComponent == Jpeg2000Helper.GetBitsPerComponent(xObject.Stream.Data.Span));
                    }
                    else
                    {
                        bitsPerComponent = Jpeg2000Helper.GetBitsPerComponent(xObject.Stream.Data.Span);
                    }
                }
                else
                {
                    if (!dictionary.TryGet(NameToken.BitsPerComponent, out NumericToken? bitsPerComponentToken))
                    {
                        throw new PdfDocumentFormatException($"No bits per component defined for image: {dictionary}.");
                    }

                    bitsPerComponent = bitsPerComponentToken.Int;
                }
            }

            var intent = xObject.DefaultRenderingIntent;
            if (dictionary.TryGet(NameToken.Intent, out NameToken renderingIntentToken))
            {
                intent = renderingIntentToken.Data.ToRenderingIntent();
            }

            var interpolate = dictionary.TryGet(NameToken.Interpolate, out BooleanToken? interpolateToken)
                              && interpolateToken.Data;

            var supportsFilters = true;
            var filters = filterProvider.GetFilters(dictionary, pdfScanner);
            foreach (var filter in filters)
            {
                if (!filter.IsSupported)
                {
                    supportsFilters = false;
                    break;
                }
            }
            
            var streamToken = new StreamToken(dictionary, xObject.Stream.Data); // Needed as Resolve(pdfScanner) was called on the dictionary
            var decodedBytes = supportsFilters ? new Lazy<Memory<byte>>(() => streamToken.Decode(filterProvider, pdfScanner))
                : null;

            var decode = Array.Empty<double>();
            // PDF 2.0, 7.4.9: for a JPXDecode image with no /ColorSpace entry the Decode array shall be
            // ignored unless the image is an image mask.
            bool ignoreDecode = isJpxDecode && !isImageMask && !dictionary.ContainsKey(NameToken.ColorSpace);
            if (!ignoreDecode && dictionary.TryGet(NameToken.Decode, out ArrayToken decodeArrayToken))
            {
                decode = decodeArrayToken.Data.OfType<NumericToken>()
                    .Select(x => x.Double)
                    .ToArray();
            }

            ColorSpaceDetails? details = null;
            if (!isImageMask)
            {
                if (dictionary.TryGet(NameToken.ColorSpace, out NameToken? colorSpaceNameToken))
                {
                    details = resourceStore.GetColorSpaceDetails(colorSpaceNameToken, dictionary);
                }
                else if (dictionary.TryGet(NameToken.ColorSpace, out ArrayToken? colorSpaceArrayToken)
                    && colorSpaceArrayToken.Length > 0 && colorSpaceArrayToken.Data[0] is NameToken firstColorSpaceName)
                {
                    details = resourceStore.GetColorSpaceDetails(firstColorSpaceName, dictionary);
                }
                else if (isJpxDecode)
                {
                    // A JPXDecode image without an explicit /ColorSpace entry takes its colour space
                    // from the colour space information embedded in the JPEG2000 data (PDF 2.0, 7.4.9);
                    // otherwise ColorSpaceDetails stays null and the image cannot be interpreted.
                    details = Jpeg2000Helper.GetJpxColorSpaceDetails(xObject.Stream.Data, options);
                }
                else
                {
                    details = xObject.DefaultColorSpace;
                }
            }
            else
            {
                details = resourceStore.GetColorSpaceDetails(null, dictionary);
            }

            return new XObjectImage(
                bounds,
                width,
                height,
                bitsPerComponent,
                isJpxDecode,
                isImageMask,
                intent,
                interpolate,
                decode,
                dictionary,
                xObject.Stream.Data,
                decodedBytes,
                details,
                softMaskImage);
        }
    }
}
