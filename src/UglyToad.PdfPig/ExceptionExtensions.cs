namespace UglyToad.PdfPig
{
    using Core;

    internal static class ExceptionExtensions
    {
        /// <summary>
        /// Whether <paramref name="exception"/> was thrown by the stream the document is read from, which
        /// <see cref="StreamInputBytes"/> marks. It is not malformed content: the handlers that recover from malformed
        /// content let it through, with or without lenient parsing, so that the caller gets it unchanged.
        /// </summary>
        public static bool IsInputStreamFailure(this Exception exception)
        {
            return exception.Data.Contains(typeof(StreamInputBytes).FullName!);
        }
    }
}
