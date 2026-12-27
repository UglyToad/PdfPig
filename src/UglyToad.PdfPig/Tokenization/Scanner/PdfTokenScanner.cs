namespace UglyToad.PdfPig.Tokenization.Scanner
{
    using Core;
    using Encryption;
    using Filters;
    using System;
    using System.Buffers;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.Diagnostics.CodeAnalysis;
    using System.Globalization;
    using System.Linq;
    using System.Text.RegularExpressions;
    using Tokens;
    using UglyToad.PdfPig.Parser.FileStructure;

    internal class PdfTokenScanner : IPdfTokenScanner
    {
        private static ReadOnlySpan<byte> EndstreamBytes => "endstream"u8;

        private static readonly Regex EndsWithNumberRegex = new Regex(@"(?<=^[^\s\d]+)\d+$");

        /// <summary>
        /// An indirect /Length is only looked up for a stream read below this depth. A length may be stored in an object stream,
        /// but the length of an object stream may not (ISO 32000-2, 7.5.7), so a valid file never needs more.
        /// </summary>
        private const int MaxStreamReadDepthForIndirectLength = 2;

        private readonly IInputBytes inputBytes;
        private readonly IObjectLocationProvider objectLocationProvider;
        private readonly ILookupFilterProvider filterProvider;
        private readonly CoreTokenScanner coreTokenScanner;
        private readonly ParsingOptions parsingOptions;
        private readonly FileHeaderOffset fileHeaderOffset;

        private IEncryptionHandler encryptionHandler;
        private bool isDisposed;
        private bool isBruteForcing;

        private readonly Dictionary<IndirectReference, ObjectToken> overwrittenTokens =
            new Dictionary<IndirectReference, ObjectToken>();

        /// <summary>
        /// Stores tokens encountered between obj - endobj markers for each <see cref="MoveNext"/> call.
        /// Cleared after each operation.
        /// </summary>
        private readonly List<IToken> readTokens = [];

        // Store the previous 3 tokens and their positions so we can backtrack to find object numbers and stream dictionaries.
        private readonly long[] previousTokenPositions = new long[3];
        private readonly IToken[] previousTokens = new IToken[3];

        public IToken? CurrentToken { get; private set; }

        private IndirectReference? callingObject;

        /// <summary>
        /// The number of streams being read. Looking up the indirect /Length of a stream can read further streams.
        /// </summary>
        private int streamReadDepth;

        /// <summary>
        /// The object streams being parsed. Decoding an object stream can look up its /Filter, which may lie in an object stream.
        /// </summary>
        private readonly HashSet<long> objectStreamsBeingParsed = new HashSet<long>();

        public long CurrentPosition => coreTokenScanner.CurrentPosition;

        public long Length => coreTokenScanner.Length;

        /// <inheritdoc/>
        public StackDepthGuard StackDepthGuard { get; }

        public PdfTokenScanner(
            IInputBytes inputBytes,
            IObjectLocationProvider objectLocationProvider,
            ILookupFilterProvider filterProvider,
            IEncryptionHandler encryptionHandler,
            FileHeaderOffset fileHeaderOffset,
            ParsingOptions parsingOptions,
            StackDepthGuard stackDepthGuard)
        {
            this.inputBytes = inputBytes;
            this.objectLocationProvider = objectLocationProvider;
            this.filterProvider = filterProvider;
            this.encryptionHandler = encryptionHandler;
            this.fileHeaderOffset = fileHeaderOffset;
            this.parsingOptions = parsingOptions;
            this.StackDepthGuard = stackDepthGuard;
            coreTokenScanner = new CoreTokenScanner(inputBytes, stackDepthGuard, useLenientParsing: parsingOptions.UseLenientParsing);
        }

        public void UpdateEncryptionHandler(IEncryptionHandler newHandler)
        {
            encryptionHandler = newHandler ?? throw new ArgumentNullException(nameof(newHandler));
        }

        public bool MoveNext()
        {
            if (isDisposed)
            {
                throw new ObjectDisposedException(nameof(PdfTokenScanner));
            }

            // Read until we find object-number generation obj, e.g. "69 420 obj".
            int tokensRead = 0;
            while (coreTokenScanner.MoveNext() && !Equals(coreTokenScanner.CurrentToken, OperatorToken.StartObject))
            {
                if (coreTokenScanner.CurrentToken is CommentToken)
                {
                    continue;
                }

                tokensRead++;

                previousTokens[0] = previousTokens[1];
                previousTokenPositions[0] = previousTokenPositions[1];

                previousTokens[1] = previousTokens[2];
                previousTokenPositions[1] = previousTokenPositions[2];

                previousTokens[2] = coreTokenScanner.CurrentToken;
                previousTokenPositions[2] = coreTokenScanner.CurrentTokenStart;
            }

            // We only read partial tokens.
            if (tokensRead < 2)
            {
                return false;
            }

            var startPosition = previousTokenPositions[1];
            var objectNumber = previousTokens[1] as NumericToken;
            var generation = previousTokens[2] as NumericToken;

            if (objectNumber == null || generation == null)
            {
                // Handle case where the scanner correctly reads most of an object token but includes too much of the first token
                // specifically %%EOF1 0 obj where scanning starts from 'F'.
                if (generation != null && previousTokens[1] is OperatorToken op)
                {
                    var match = EndsWithNumberRegex.Match(op.Data);

                    if (match.Success && int.TryParse(match.Value, NumberStyles.Any, CultureInfo.InvariantCulture, out var number))
                    {
                        startPosition = previousTokenPositions[1] + match.Index;
                        objectNumber = new NumericToken(number);
                    }
                    else
                    {
                        return false;
                    }
                }
                else
                {
                    return false;
                }
            }

            var readStream = false;
            var recoveredEndObject = false;
            // Read all tokens between obj and endobj.
            while (coreTokenScanner.MoveNext())
            {
                if (coreTokenScanner.CurrentToken is CommentToken)
                {
                    continue;
                }

                if (parsingOptions.UseLenientParsing && readTokens.Count > 0 && TryRecoverGluedEndObject())
                {
                    recoveredEndObject = true;
                    break;
                }

                if (IsToken(coreTokenScanner, OperatorToken.EndObject, out _))
                {
                    break;
                }

                if (ReferenceEquals(coreTokenScanner.CurrentToken, OperatorToken.StartObject))
                {
                    if (readStream && readTokens[0] is StreamToken streamRead)
                    {
                        readTokens.Clear();
                        readTokens.Add(streamRead);
                        coreTokenScanner.Seek(previousTokenPositions[0]);
                        break;
                    }

                    if (readTokens.Count == 3 && readTokens[1] is NumericToken extraObjNum && readTokens[2] is NumericToken extraGenNum)
                    {
                        // An obj was encountered after reading the actual token and the object and generation number of the following token.
                        var actualReference = new IndirectReference(objectNumber.Int, generation.Int);
                        var actualToken = encryptionHandler.Decrypt(actualReference, readTokens[0]);

                        CurrentToken = new ObjectToken(XrefLocation.File(startPosition), actualReference, actualToken);

                        readTokens.Clear();
                        coreTokenScanner.Seek(previousTokenPositions[0]);

                        return true;
                    }

                    return false;
                }

                if (IsToken(coreTokenScanner, OperatorToken.Xref, out _) || IsToken(coreTokenScanner, OperatorToken.StartXref, out _))
                {
                    if (readStream && readTokens[0] is StreamToken streamRead)
                    {
                        readTokens.Clear();
                        readTokens.Add(streamRead);
                        coreTokenScanner.Seek(previousTokenPositions[2]);
                        break;
                    }
                
                    if (readTokens.Count == 1)
                    {
                        // An obj was encountered after reading the actual token and the object and generation number of the following token.
                        var actualReference = new IndirectReference(objectNumber.Int, generation.Int);
                        var actualToken = encryptionHandler.Decrypt(actualReference, readTokens[0]);
                
                        CurrentToken = new ObjectToken(XrefLocation.File(startPosition), actualReference, actualToken);
                        readTokens.Clear();
                        coreTokenScanner.Seek(previousTokenPositions[2]);
                
                        return true;
                    }

                    return false;
                }

                if (IsToken(coreTokenScanner, OperatorToken.StartStream, out var actualStartStreamPosition))
                {
                    var streamIdentifier = new IndirectReference(objectNumber.Long, generation.Int);

                    // Prevent an infinite loop where a stream's length references the stream or the stream's offset,
                    // and endless recursion where lengths reference other streams in a chain or a cycle.
                    var getLengthFromFile = !isBruteForcing
                        && streamReadDepth < MaxStreamReadDepthForIndirectLength
                        && !(callingObject.HasValue && callingObject.Value.Equals(streamIdentifier));

                    var outerCallingObject = callingObject;
                    streamReadDepth++;

                    try
                    {
                        callingObject = streamIdentifier;

                        // Read stream: special case.
                        if (TryReadStream(actualStartStreamPosition.Value, getLengthFromFile, out var stream))
                        {
                            readTokens.Clear();
                            readTokens.Add(stream);
                            readStream = true;
                        }
                    }
                    finally
                    {
                        callingObject = outerCallingObject;
                        streamReadDepth--;
                    }
                }
                else
                {
                    readTokens.Add(coreTokenScanner.CurrentToken);
                }

                previousTokens[0] = previousTokens[1];
                previousTokenPositions[0] = previousTokenPositions[1];

                previousTokens[1] = previousTokens[2];
                previousTokenPositions[1] = previousTokenPositions[2];

                previousTokens[2] = coreTokenScanner.CurrentToken;
                previousTokenPositions[2] = coreTokenScanner.CurrentTokenStart;
            }

            if (!readStream && !recoveredEndObject && !IsToken(coreTokenScanner, OperatorToken.EndObject, out _))
            {
                readTokens.Clear();
                return false;
            }

            var reference = new IndirectReference(objectNumber.Long, generation.Int);

            IToken token;
            if (readTokens.Count == 3 && readTokens[0] is NumericToken objNum
                                      && readTokens[1] is NumericToken genNum
                                      && ReferenceEquals(readTokens[2], OperatorToken.R))
            {
                // I have no idea if this can ever happen.
                token = new IndirectReferenceToken(new IndirectReference(objNum.Long, genNum.Int));
            }
            else
            {
                // Just take the last, should only ever be 1
                if (readTokens.Count > 1)
                {
                    Debug.WriteLine("Found more than 1 token in an object.");

                    var trimmedDuplicatedEndTokens = readTokens
                        .Where(x => x is not OperatorToken op || (op.Data != ">" && op.Data != "]")).ToList();

                    if (trimmedDuplicatedEndTokens.Count == 1)
                    {
                        token = trimmedDuplicatedEndTokens[0];
                    }
                    else if (readTokens[0] is StreamToken str
                             && readTokens.Skip(1).All(x => x is OperatorToken op && op.Equals(OperatorToken.EndStream)))
                    {
                        // If a stream token is followed by "endstream" operator tokens just skip the following duplicated tokens.
                        token = str;
                    }
                    else
                    {
                        token = readTokens[readTokens.Count - 1];
                    }
                }
                else
                {
                    token = readTokens[readTokens.Count - 1];
                }
            }

            token = encryptionHandler.Decrypt(reference, token);

            CurrentToken = new ObjectToken(XrefLocation.File(startPosition), reference, token);

            objectLocationProvider.UpdateOffset(reference, XrefLocation.File(startPosition));

            readTokens.Clear();
            return true;
        }

        private bool TryRecoverGluedEndObject()
        {
            var endObject = OperatorToken.EndObject.Data;
            if (coreTokenScanner.CurrentToken is not OperatorToken op || op.Data.Length <= endObject.Length ||
                !op.Data.StartsWith(endObject, StringComparison.Ordinal))
            {
                return false;
            }

            // The object body has already been read. Treat the prefix as its end and leave the suffix unread.
            var tokenStart = coreTokenScanner.CurrentTokenStart;
            coreTokenScanner.Seek(tokenStart + endObject.Length);
            coreTokenScanner.ClearPreReadByte();
            parsingOptions.Logger.Warn($"Recovered a missing separator after endobj at offset {tokenStart}.");
            return true;
        }

        private bool IsToken(CoreTokenScanner scanner, OperatorToken token, [NotNullWhen(true)] out long? actualTokenStart)
        {
            if (ReferenceEquals(scanner.CurrentToken, token))
            {
                actualTokenStart = scanner.CurrentTokenStart;
                return true;
            }

            if (parsingOptions.UseLenientParsing && scanner.CurrentToken is OperatorToken opToken && opToken.Data.EndsWith(token.Data, StringComparison.Ordinal))
            {
                actualTokenStart = scanner.CurrentTokenStart + opToken.Data.Length - token.Data.Length;
                return true;
            }

            actualTokenStart = null;
            return false;
        }

        private bool TryReadStream(long startStreamTokenOffset, bool getLength, [NotNullWhen(true)] out StreamToken? stream)
        {
            stream = null;

            DictionaryToken streamDictionaryToken = GetStreamDictionary();

            // Get the expected length from the stream dictionary if present.
            long? length = getLength ? GetStreamLength(streamDictionaryToken) : default;

            if (!getLength && streamDictionaryToken.TryGet(NameToken.Length, out NumericToken inlineLengthToken))
            {
                length = inlineLengthToken.Long;
            }

            // Verify again that we start with "stream"
            var hasStartStreamToken = ReadStreamTokenStart(inputBytes, startStreamTokenOffset);
            if (!hasStartStreamToken)
            {
                return false;
            }

            // From the specification: The stream operator should be followed by \r\n or \n, not just \r.
            // While the specification demands a \n we have seen files with \r only in the wild.
            // While the specification demands a \n we have seen files with `garbage` before the actual data
            do
            {
                if (!inputBytes.MoveNext())
                {
                    return false;
                }

                if ((char)inputBytes.CurrentByte == '\r')
                {
                    if (inputBytes.Peek() == '\n')
                    {
                        inputBytes.MoveNext();
                    }
                    break;
                }

            } while ((char)inputBytes.CurrentByte != '\n');

            // Store where we started reading the first byte of data.
            long startDataOffset = inputBytes.CurrentOffset;

            // Store how many bytes we have read for checking against Length.
            long read = 0;

            // We want to check if we ever read 'endobj' or 'endstream'.
            int endObjPosition = 0;
            int endStreamPosition = 0;
            int commonPartPosition = 0;

            const string endWordPart = "end";
            const string streamPart = "stream";
            const string objPart = "obj";

            if (TryReadUsingLength(streamDictionaryToken, length, startDataOffset, out var streamData))
            {
                stream = new StreamToken(streamDictionaryToken, streamData);
                return true;
            }

            long streamDataStart = inputBytes.CurrentOffset;

            PossibleStreamEndLocation? possibleEndLocation = null;


            while (inputBytes.MoveNext())
            {
                if (length.HasValue && read == length)
                {
                    // TODO: read ahead and check we're at the end...
                    // break;
                }

                // We are reading 'end' (possibly).
                if (commonPartPosition < endWordPart.Length && inputBytes.CurrentByte == endWordPart[commonPartPosition])
                {
                    commonPartPosition++;
                }
                else if (commonPartPosition == endWordPart.Length)
                {
                    // We are reading 'stream' after 'end'
                    if (inputBytes.CurrentByte == streamPart[endStreamPosition])
                    {
                        endObjPosition = 0;
                        endStreamPosition++;

                        if (endStreamPosition == streamPart.Length)
                        {
                            // We've finished reading 'endstream', add it to the end tokens we've seen.
                            // Followed by anything but whitespace it is data, not the keyword.
                            if (!inputBytes.MoveNext() || ReadHelper.IsWhitespace(inputBytes.CurrentByte))
                            {
                                var token = new PossibleStreamEndLocation(inputBytes.CurrentOffset - OperatorToken.EndStream.Data.Length, OperatorToken.EndStream);

                                possibleEndLocation = token;

                                if (length.HasValue && read > length)
                                {
                                    break;
                                }
                            }

                            // The byte after 'stream' has already been read and may start a new 'end'.
                            endStreamPosition = 0;
                            commonPartPosition = (inputBytes.CurrentByte == endWordPart[0]) ? 1 : 0;
                        }
                    }
                    else if (inputBytes.CurrentByte == objPart[endObjPosition])
                    {
                        // We are reading 'obj' after 'end'

                        endStreamPosition = 0;
                        endObjPosition++;

                        // We have finished reading 'endobj'.
                        if (endObjPosition == objPart.Length)
                        {
                            // If we saw an 'endstream' or 'endobj' previously we've definitely hit the end now.
                            if (possibleEndLocation != null)
                            {
                                var lastEndToken = possibleEndLocation.Value;

                                inputBytes.Seek(lastEndToken.Offset + lastEndToken.Type.Data.Length + 1);

                                break;
                            }

                            var token = new PossibleStreamEndLocation(inputBytes.CurrentOffset - OperatorToken.EndObject.Data.Length, OperatorToken.EndObject);

                            possibleEndLocation = token;

                            if (read > length)
                            {
                                break;
                            }

                            endObjPosition = 0;
                            commonPartPosition = 0;
                        }
                    }
                    else
                    {
                        // We were reading 'end' but then we had a character mismatch.
                        // Reset all the counters.

                        endStreamPosition = 0;
                        endObjPosition = 0;
                        commonPartPosition = 0;
                    }
                }
                else
                {
                    // For safety reset every counter in case we had a partial read.

                    endStreamPosition = 0;
                    endObjPosition = 0;
                    commonPartPosition = (inputBytes.CurrentByte == endWordPart[0]) ? 1 : 0;
                }

                read++;
            }

            long streamDataEnd = inputBytes.CurrentOffset + 1;

            if (possibleEndLocation == null)
                return false;

            var keywordStart = GetEndKeywordStart(inputBytes, possibleEndLocation.Value);

            var dataLength = keywordStart - startDataOffset;

            // The EOL marker before the end keyword (CR LF, LF or a lone CR) is not part of the data.
            // Without one, as in an empty "stream\rendstream", the data ends directly at the keyword.
            if (dataLength > 0)
            {
                inputBytes.Seek(keywordStart - 1);
                inputBytes.MoveNext();

                if (inputBytes.CurrentByte == '\n')
                {
                    dataLength--;

                    if (dataLength > 0)
                    {
                        inputBytes.Seek(keywordStart - 2);
                        inputBytes.MoveNext();

                        if (inputBytes.CurrentByte == '\r')
                        {
                            dataLength--;
                        }
                    }
                }
                else if (inputBytes.CurrentByte == '\r')
                {
                    dataLength--;
                }
            }

            Memory<byte> data = new byte[dataLength];

            inputBytes.Seek(streamDataStart);
            inputBytes.Read(data.Span);

            inputBytes.Seek(streamDataEnd);

            stream = new StreamToken(streamDictionaryToken, data);

            return true;
        }

        /// <summary>
        /// The offset of the first byte of the end keyword. An 'endstream' location is recorded one byte
        /// after it, because the scanner has already read the following whitespace, while an 'endobj'
        /// location is recorded at it; the keyword bytes decide which one applies.
        /// </summary>
        private static long GetEndKeywordStart(IInputBytes inputBytes, PossibleStreamEndLocation location)
        {
            var keyword = location.Type.Data;

            for (var candidate = location.Offset - 1; candidate <= location.Offset; candidate++)
            {
                if (candidate < 0)
                {
                    continue;
                }

                inputBytes.Seek(candidate);

                var matches = true;
                for (var i = 0; i < keyword.Length; i++)
                {
                    if (!inputBytes.MoveNext() || inputBytes.CurrentByte != keyword[i])
                    {
                        matches = false;
                        break;
                    }
                }

                if (matches)
                {
                    return candidate;
                }
            }

            return location.Offset;
        }

        private bool TryReadUsingLength(DictionaryToken dictionary, long? length, long startDataOffset, out Memory<byte> data)
        {
            data = default;

            if (!length.HasValue || length.Value + startDataOffset >= inputBytes.Length)
            {
                return false;
            }

            var readBuffer = new byte[EndstreamBytes.Length];

            var newlineCount = 0;

            inputBytes.Seek(length.Value + startDataOffset);

            var next = inputBytes.Peek();

            if (next.HasValue && ReadHelper.IsEndOfLine(next.Value))
            {
                newlineCount++;
                inputBytes.MoveNext();

                next = inputBytes.Peek();

                if (next.HasValue && ReadHelper.IsEndOfLine(next.Value))
                {
                    newlineCount++;
                    inputBytes.MoveNext();
                }
            }

            var readLength = inputBytes.Read(readBuffer);

            if (readLength != readBuffer.Length)
            {
                return false;
            }

            for (var i = 0; i < EndstreamBytes.Length; i++)
            {
                if (readBuffer[i] != EndstreamBytes[i])
                {
                    inputBytes.Seek(startDataOffset);
                    return false;
                }
            }

            if (parsingOptions.DeferImageData && length.Value is > 0 and <= int.MaxValue &&
                encryptionHandler == NoOpEncryptionHandler.Instance &&
                dictionary.TryGet(NameToken.Subtype, out NameToken subtype) && subtype.Equals(NameToken.Image))
            {
                // We have already verified endstream, so there is no need to seek back to the data yet.
                data = new DeferredImageData(inputBytes, startDataOffset, (int)length.Value).Memory;
                inputBytes.MoveNext();
                return true;
            }

            data = ReadStreamData(inputBytes, startDataOffset, (int)length.Value);

            inputBytes.Read(readBuffer);
            // Skip for the line break before 'endstream'.
            for (var i = 0; i < newlineCount; i++)
            {
                var read = inputBytes.MoveNext();
                if (!read)
                {
                    inputBytes.Seek(startDataOffset);
                    return false;
                }
            }

            // 1 skip to move past the 'm' in 'endstream'
            inputBytes.MoveNext();

            return true;
        }

        private static byte[] ReadStreamData(IInputBytes input, long offset, int length)
        {
            input.Seek(offset);
            var data = new byte[length];
            var countRead = input.Read(data);
            if (countRead != data.Length)
            {
                throw new InvalidOperationException($"Reading using the stream length failed to read as many bytes as the stream specified. Wanted {length}, got {countRead} at {offset + 1}.");
            }

            return data;
        }

        // StreamToken and IPdfImage pass Memory<byte> through unchanged. CreateMemory exposes its length
        // without calling GetSpan, so reading image metadata does not need a separate token or image type.
        private sealed class DeferredImageData(IInputBytes input, long offset, int length) : MemoryManager<byte>
        {
            private readonly Lazy<byte[]> bytes = new Lazy<byte[]>(() =>
            {
                lock (input)
                {
                    var position = input.CurrentOffset;
                    try
                    {
                        return ReadStreamData(input, offset, length);
                    }
                    finally
                    {
                        input.Seek(position);
                    }
                }
            });

            public override Memory<byte> Memory => CreateMemory(length);

            public override Span<byte> GetSpan() => bytes.Value;

            protected override bool TryGetArray(out ArraySegment<byte> segment)
            {
                segment = new ArraySegment<byte>(bytes.Value);
                return true;
            }

            public override MemoryHandle Pin(int elementIndex = 0) => bytes.Value.AsMemory(elementIndex).Pin();

            public override void Unpin()
            {
                // The array's MemoryHandle owns the pin.
            }

            protected override void Dispose(bool disposing)
            {
            }
        }

        private DictionaryToken GetStreamDictionary()
        {
            DictionaryToken streamDictionaryToken;
            if (previousTokens[2] is DictionaryToken firstDictionary)
            {
                streamDictionaryToken = firstDictionary;
            }
            else if (previousTokens[1] is DictionaryToken secondDictionary)
            {
                streamDictionaryToken = secondDictionary;
            }
            else
            {
                throw new PdfDocumentFormatException("No dictionary token was found prior to the 'stream' operator. Previous tokens were:" +
                                                     $" {previousTokens[2]} and {previousTokens[1]}.");
            }

            return streamDictionaryToken;
        }

        private long? GetStreamLength(DictionaryToken dictionary)
        {
            if (!dictionary.Data.TryGetValue("Length", out var lengthValue))
            {
                return null;
            }

            long? length = default(long?);

            // Can either be number in the stream dictionary.
            if (lengthValue is NumericToken numeric)
            {
                return numeric.Long;
            }

            long currentOffset = inputBytes.CurrentOffset;

            // Or a reference to another numeric object.
            if (lengthValue is IndirectReferenceToken lengthReference)
            {
                // We can only find it if we know where it is.
                if (objectLocationProvider.TryGetOffset(lengthReference.Data, out var offset))
                {
                    if (offset.Type == XrefEntryType.ObjectStream)
                    {
                        // A length in an object stream that is being parsed cannot be read yet. Search for endstream instead.
                        if (objectStreamsBeingParsed.Contains(offset.Value1))
                        {
                            return null;
                        }

                        Span<int> stack = stackalloc int[7];
                        var result = GetObjectFromStream(lengthReference.Data, offset, stack, 0);

                        if (!(result.Data is NumericToken streamLengthToken))
                        {
                            throw new PdfDocumentFormatException($"Could not locate the length object with offset {offset} which should have been in a stream." +
                                                                 $" Found: {result.Data}.");
                        }

                        return streamLengthToken.Long;
                    }

                    // Move to the length object and read it.
                    Seek(offset.Value1);

                    // Keep a copy of the read tokens here since this list must be empty prior to move next.
                    var oldData = new List<IToken>(readTokens);
                    readTokens.Clear();
                    if (MoveNext() && ((ObjectToken)CurrentToken!).Data is NumericToken lengthToken)
                    {
                        length = lengthToken.Long;
                    }
                    readTokens.AddRange(oldData);

                    // Move back to where we started.
                    Seek(currentOffset);
                }
                else
                {
                    // warn, we had a reference to a length object but didn't find it...
                }
            }

            return length;
        }

        private static bool ReadStreamTokenStart(IInputBytes input, long tokenStart)
        {
            input.Seek(tokenStart);

            for (var i = 0; i < OperatorToken.StartStream.Data.Length; i++)
            {
                if (!input.MoveNext() || input.CurrentByte != OperatorToken.StartStream.Data[i])
                {
                    input.Seek(tokenStart);
                    return false;
                }
            }

            return true;
        }

        public bool TryReadToken<T>(out T token) where T : class, IToken
        {
            if (isDisposed)
            {
                throw new ObjectDisposedException(nameof(PdfTokenScanner));
            }

            return coreTokenScanner.TryReadToken(out token);
        }

        public void Seek(long position)
        {
            if (isDisposed)
            {
                throw new ObjectDisposedException(nameof(PdfTokenScanner));
            }

            coreTokenScanner.Seek(position);
        }

        public void RegisterCustomTokenizer(byte firstByte, ITokenizer tokenizer)
        {
            if (isDisposed)
            {
                throw new ObjectDisposedException(nameof(PdfTokenScanner));
            }

            coreTokenScanner.RegisterCustomTokenizer(firstByte, tokenizer);
        }

        public void DeregisterCustomTokenizer(ITokenizer tokenizer)
        {
            if (isDisposed)
            {
                throw new ObjectDisposedException(nameof(PdfTokenScanner));
            }

            coreTokenScanner.DeregisterCustomTokenizer(tokenizer);
        }

        public ObjectToken? Get(IndirectReference reference)
        {
            Span<int> stack = stackalloc int[7];
            return Get(reference, stack, 0);
        }

        private ObjectToken? Get(IndirectReference reference, Span<int> navSet, byte depth)
        {
            if (depth >= navSet.Length)
            {
                var chain = string.Join(", ", navSet.ToArray());
                throw new PdfDocumentFormatException($"Deep object chain detected when looking for {reference}: {chain}.");
            }

            // Cycle detection (linear scan, but depth is tiny)
            for (var i = 0; i < depth; i++)
            {
                if (navSet[i] == reference.ObjectNumber)
                {
                    var chain = string.Join(", ", navSet.ToArray());
                    throw new PdfDocumentFormatException(
                        $"Circular reference encountered when looking for object {reference}. Involved objects were: {chain}");
                }
            }

            navSet[depth] = (int)reference.ObjectNumber;
            depth++;

            if (isDisposed)
            {
                throw new ObjectDisposedException(nameof(PdfTokenScanner));
            }

            if (overwrittenTokens.TryGetValue(reference, out var value))
            {
                return value;
            }

            if (objectLocationProvider.TryGetCached(reference, out var objectToken))
            {
                return objectToken;
            }

            if (!objectLocationProvider.TryGetOffset(reference, out var offset))
            {
                return null;
            }

            // Negative offsets refer to a stream with that number.
            if (offset.Type == XrefEntryType.ObjectStream)
            {
                if (offset.Value1 == reference.ObjectNumber)
                {
                    throw new PdfDocumentFormatException(
                        $"Object stream cannot contain itself, looking for object {reference} in {offset.Value1}");
                }

                var result = GetObjectFromStream(reference, offset, navSet, depth);

                return result;
            }

            Seek(offset.Value1);

            coreTokenScanner.ClearPreReadByte();

            if (!MoveNext())
            {
                TryBruteForceFileToFindReference(reference, out var bfObjectToken);
                return bfObjectToken;
            }

            var found = (ObjectToken)CurrentToken!;

            if (found.Number.Equals(reference))
            {
                // We don't cache StreamToken as this would keep
                // the attached raw bytes (can be large)
                if (found.Data is not StreamToken)
                {
                    objectLocationProvider.Cache(found);
                }

                return found;
            }

            TryBruteForceFileToFindReference(reference, out var bfToken);

            return bfToken;
        }

        public void ReplaceToken(IndirectReference reference, IToken token)
        {
            // Using 0 position as it isn't written to stream and this value doesn't
            // seem to be used by any callers. In future may need to revisit this.
            overwrittenTokens[reference] = new ObjectToken(XrefLocation.File(0), reference, token);
        }

        private bool TryBruteForceFileToFindReference(IndirectReference reference, [NotNullWhen(true)] out ObjectToken? result)
        {
            result = null;
            try
            {
                // Brute force read the entire file
                isBruteForcing = true;

                Seek(fileHeaderOffset.Value);

                coreTokenScanner.ClearPreReadByte();

                while (MoveNext())
                {
                    objectLocationProvider.Cache((ObjectToken)CurrentToken!, true);
                }

                if (!objectLocationProvider.TryGetCached(reference, out var objectToken))
                {
                    return false;
                }

                result = objectToken;

                return true;
            }
            finally
            {
                isBruteForcing = false;
            }
        }

        private ObjectToken GetObjectFromStream(IndirectReference reference, XrefLocation offset, Span<int> navSet, byte depth)
        {
            var streamObjectNumber = offset.Value1;

            var streamObject = Get(new IndirectReference(streamObjectNumber, 0), navSet, depth);

            if (!(streamObject?.Data is StreamToken stream))
            {
                throw new PdfDocumentFormatException("Requested a stream object by reference but the requested stream object " +
                                                     $"was not a stream: {reference}, {streamObject?.Data}.");
            }

            if (!objectStreamsBeingParsed.Add(streamObjectNumber))
            {
                throw new PdfDocumentFormatException($"Decoding the object stream {streamObjectNumber} needs the object {reference} from the same stream.");
            }

            IReadOnlyList<ObjectToken> objects;
            try
            {
                objects = ParseObjectStream(stream, offset);
            }
            finally
            {
                objectStreamsBeingParsed.Remove(streamObjectNumber);
            }

            foreach (var o in objects)
            {
                objectLocationProvider.Cache(o);
            }

            if (!objectLocationProvider.TryGetCached(reference, out var result))
            {
                throw new PdfDocumentFormatException($"Could not find the object {reference} in the stream {streamObjectNumber}.");
            }

            return result;
        }

        private IReadOnlyList<ObjectToken> ParseObjectStream(StreamToken stream, XrefLocation offset)
        {
            if (!stream.StreamDictionary.TryGet(NameToken.N, out var numberToken)
            || !(numberToken is NumericToken numberOfObjects))
            {
                throw new PdfDocumentFormatException($"Object stream dictionary did not provide number of objects {stream.StreamDictionary}.");
            }

            if (!stream.StreamDictionary.TryGet(NameToken.First, out var firstToken)
            || !(firstToken is NumericToken firstTokenNum))
            {
                throw new PdfDocumentFormatException($"Object stream dictionary did not provide first object offset {stream.StreamDictionary}.");
            }

            long firstTokenOffset = firstTokenNum.Long;

            // Decoding looks up the /Filter, which can lie in a further object stream, so it counts as a level of nesting.
            Memory<byte> decoded;
            StackDepthGuard.Enter();
            try
            {
                decoded = stream.Decode(filterProvider, this);
            }
            finally
            {
                StackDepthGuard.Exit();
            }

            // Read the N integers
            var bytes = new MemoryInputBytes(decoded);

            var scanner = new CoreTokenScanner(
                bytes,
                StackDepthGuard,
                useLenientParsing: parsingOptions.UseLenientParsing,
                isStream: true);

            // The stream dictionary says how many objects follow, so both lists can be sized for it.
            // The count is bounded by the stream itself first: a pair of numbers takes at least four
            // bytes, so a larger N is malformed and must not become an allocation of that size.
            var expected = (int)Math.Max(0, Math.Min(numberOfObjects.Int, bytes.Length / 4));

            var objects = new List<(long, long)>(expected);

            for (var i = 0; i < numberOfObjects.Int; i++)
            {
                scanner.MoveNext();
                var objectNumber = (NumericToken)scanner.CurrentToken;
                scanner.MoveNext();
                var byteOffset = (NumericToken)scanner.CurrentToken;

                objects.Add((objectNumber.Long, firstTokenOffset + byteOffset.Long));
            }

            var results = new List<ObjectToken>(expected);

            for (var i = 0; i < objects.Count; i++)
            {
                var obj = objects[i];

                // Check item offset is in [currentPosition - 1; currentPosition + 1]
                bool isBetween = ((obj.Item2 - (scanner.CurrentPosition - 1)) | ((scanner.CurrentPosition + 1) - obj.Item2)) >= 0;
                if (!isBetween)
                {
                    // TODO - Not sure if it belongs here but fixes issue 1013.
                    // It is not clear what happens with this specific document 'document_with_failed_fonts.pdf'
                    // I could not find where the same logic is applied in pdfbox.
                    scanner.Seek(obj.Item2);
                }

                scanner.MoveNext();

                var token = scanner.CurrentToken;

                if (token.Equals(OperatorToken.EndObject))
                {
                    scanner.MoveNext();

                    token = scanner.CurrentToken;
                }

                // Indirect references are three core tokens. Limit lookahead to this
                // member's extent so separate numeric objects cannot become a reference.
                if (token is NumericToken)
                {
                    var start = scanner.CurrentTokenStart;
                    var end = i + 1 < objects.Count ? objects[i + 1].Item2 : decoded.Length;
                    if (start >= obj.Item2 && end > start && end <= decoded.Length)
                    {
                        using var memberBytes = new MemoryInputBytes(decoded.Slice((int)start, (int)(end - start)));
                        var member = new CoreTokenScanner(memberBytes, StackDepthGuard,
                            useLenientParsing: parsingOptions.UseLenientParsing, isStream: true);

                        bool MoveNextValue()
                        {
                            while (member.MoveNext())
                            {
                                if (!(member.CurrentToken is CommentToken)) return true;
                            }
                            return false;
                        }

                        if (MoveNextValue() && member.CurrentToken is NumericToken objectNumber &&
                            objectNumber.Data > 0 && objectNumber.Data == objectNumber.Long &&
                            MoveNextValue() && member.CurrentToken is NumericToken generation &&
                            generation.Data >= 0 && generation.Data <= 65535 && generation.Data == generation.Int &&
                            MoveNextValue() && ReferenceEquals(member.CurrentToken, OperatorToken.R) &&
                            !MoveNextValue())
                        {
                            token = new IndirectReferenceToken(new IndirectReference(objectNumber.Long, generation.Int));
                        }
                    }
                }

                results.Add(new ObjectToken(offset, new IndirectReference(obj.Item1, 0), token));
            }

            return results;
        }

        public void Dispose()
        {
            inputBytes?.Dispose();
            isDisposed = true;
        }
    }
}
