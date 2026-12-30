namespace UglyToad.PdfPig.Core
{
    using System;
    using System.IO;

    /// <inheritdoc />
    /// <summary>
    /// Input bytes from a stream.
    /// </summary>
    /// <remarks>
    /// An exception thrown by the stream, such as a network stream whose connection resets, reaches the caller
    /// unchanged but marked in its <see cref="Exception.Data"/>: it is not malformed content, so the parser does
    /// not recover from it, even with lenient parsing.
    /// </remarks>
    public sealed class StreamInputBytes : IInputBytes
    {
        private readonly Stream stream;
        private readonly bool shouldDispose;
        private byte? peekByte;

        private bool isAtEnd;

        /// <inheritdoc />
        public long CurrentOffset
        {
            get
            {
                try
                {
                    return peekByte.HasValue ? stream.Position - 1 : stream.Position;
                }
                catch (Exception ex) when (MarkAsStreamFailure(ex))
                {
                    throw;
                }
            }
        }

        /// <inheritdoc />
        public byte CurrentByte { get; private set; }

        /// <inheritdoc />
        public long Length
        {
            get
            {
                try
                {
                    return stream.Length;
                }
                catch (Exception ex) when (MarkAsStreamFailure(ex))
                {
                    throw;
                }
            }
        }

        /// <summary>
        /// Create a new <see cref="StreamInputBytes"/>.
        /// </summary>
        /// <param name="stream">The stream to use, should be readable and seekable.</param>
        /// <param name="shouldDispose">Whether this class should dispose the stream once finished.</param>
        public StreamInputBytes(Stream stream, bool shouldDispose = true)
        {
            if (stream == null)
            {
                throw new ArgumentNullException(nameof(stream));
            }

            if (!stream.CanRead)
            {
                throw new ArgumentException("The provided stream did not support reading.", nameof(stream));
            }

            if (!stream.CanSeek)
            {
                throw new ArgumentException("The provided stream did not support seeking.", nameof(stream));
            }

            this.stream = stream;
            this.shouldDispose = shouldDispose;
        }

        /// <inheritdoc />
        public bool MoveNext()
        {
            try
            {
                var b = peekByte ?? stream.ReadByte();
                peekByte = null;

                if (b == -1)
                {
                    isAtEnd = true;
                    CurrentByte = 0;
                    return false;
                }

                CurrentByte = (byte) b;
                return true;
            }
            catch (Exception ex) when (MarkAsStreamFailure(ex))
            {
                throw;
            }
        }

        /// <inheritdoc />
        public byte? Peek()
        {
            try
            {
                if (!peekByte.HasValue)
                {
                    var v = stream.ReadByte();

                    if (v >= 0)
                    {
                        peekByte = (byte)v;
                    }
                    else
                    {
                        return null;
                    }
                }

                return peekByte;
            }
            catch (Exception ex) when (MarkAsStreamFailure(ex))
            {
                throw;
            }
        }

        /// <inheritdoc />
        public bool IsAtEnd()
        {
            return isAtEnd;
        }

        /// <inheritdoc />
        public void Seek(long position)
        {
            isAtEnd = false;
            peekByte = null;

            try
            {
                if (position == 0)
                {
                    stream.Seek(0, SeekOrigin.Begin);
                    CurrentByte = 0;
                }
                else
                {
                    stream.Position = position - 1;
                    MoveNext();
                }
            }
            catch (Exception ex) when (MarkAsStreamFailure(ex))
            {
                throw;
            }
        }

        /// <inheritdoc />
        public int Read(Span<byte> buffer)
        {
            if (buffer.IsEmpty)
            {
                return 0;
            }

            int read = 0;
            if (peekByte.HasValue)
            {
                buffer[0] = peekByte.Value;
                peekByte = null;
                read = 1;
            }

            try
            {
                // Stream.Read may return fewer bytes than requested before the end of the stream (network and
                // buffered streams do at their buffer boundaries), so keep reading until the buffer is full or the
                // stream ends, as IInputBytes.Read promises.
                while (read < buffer.Length)
                {
                    int count = stream.Read(buffer.Slice(read));
                    if (count == 0)
                    {
                        break;
                    }

                    read += count;
                }

                if (read > 0)
                {
                    CurrentByte = buffer[read - 1];
                }

                isAtEnd = stream.Position == stream.Length;

                return read;
            }
            catch (Exception ex) when (MarkAsStreamFailure(ex))
            {
                throw;
            }
        }

        /// <summary>
        /// Marks an exception thrown by the stream so that the parser lets it through rather than recover from it.
        /// Returns <see langword="false"/>: as an exception filter it never catches, so the exception goes on with
        /// its type and stack trace unchanged. UglyToad.PdfPig checks the mark with the same key.
        /// </summary>
        private static bool MarkAsStreamFailure(Exception exception)
        {
            exception.Data[typeof(StreamInputBytes).FullName!] = true;
            return false;
        }

        /// <inheritdoc />
        public void Dispose()
        {
            if (shouldDispose)
            {
                stream?.Dispose();
            }
        }
    }
}
