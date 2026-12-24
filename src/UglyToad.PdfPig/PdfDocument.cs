namespace UglyToad.PdfPig
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics.CodeAnalysis;
    using System.IO;
    using AcroForms;
    using Content;
    using Core;
    using CrossReference;
    using Encryption;
    using Exceptions;
    using Filters;
    using Parser;
    using Tokenization.Scanner;
    using Tokens;
    using Outline;
    using Outline.Destinations;
    using System.Threading;

    /// <inheritdoc />
    /// <summary>
    /// Provides access to document level information for this PDF document as well as access to the <see cref="T:UglyToad.PdfPig.Content.Page"/>s contained in the document.
    /// </summary>
    public class PdfDocument : IDisposable
    {
        private bool isDisposed;
        private readonly Lazy<AcroForm> documentForm;

        private readonly HeaderVersion version;
        private readonly double? catalogVersion;
        private readonly IInputBytes inputBytes;
        private readonly EncryptionDictionary? encryptionDictionary;
        private readonly IPdfTokenScanner pdfScanner;
        private readonly ILookupFilterProvider filterProvider;
        private readonly BookmarksProvider bookmarksProvider;
        private readonly ParsingOptions parsingOptions;
        private readonly Pages pages;
        private readonly NamedDestinations namedDestinations;
        
        /// <summary>
        /// The metadata associated with this document.
        /// </summary>
        public DocumentInformation Information { get; }

        /// <summary>
        /// Access to the underlying raw structure of the document.
        /// </summary>
        public Structure Structure { get; }

        /// <summary>
        /// The bytes the document was read from.
        /// </summary>
        internal IInputBytes InputBytes => inputBytes;

        /// <summary>
        /// Access to rare or advanced features of the PDF specification.
        /// </summary>
        public AdvancedPdfDocumentAccess Advanced { get; }

        /// <summary>
        /// The version number of the PDF specification which this file conforms to, for example 1.4.
        /// </summary>
        /// <remarks>
        /// This is the version from the file header unless the document catalog declares a later one, which is
        /// how a document upgraded by an incremental update reports its version, see ISO 32000-2, 7.5.2.
        /// </remarks>
        public double Version => catalogVersion > version.Version ? catalogVersion.Value : version.Version;

        /// <summary>
        /// Get the number of pages in this document.
        /// </summary>
        public int NumberOfPages => pages.Count;

        /// <summary>
        /// Whether the document content is encrypted.
        /// </summary>
        [MemberNotNullWhen(true, nameof(encryptionDictionary))]
        public bool IsEncrypted => encryptionDictionary != null;

        internal PdfDocument(
            IInputBytes inputBytes,
            HeaderVersion version,
            Catalog catalog,
            DocumentInformation information,
            EncryptionDictionary? encryptionDictionary,
            IPdfTokenScanner pdfScanner,
            ILookupFilterProvider filterProvider,
            AcroFormFactory acroFormFactory,
            BookmarksProvider bookmarksProvider,
            ParsingOptions parsingOptions,
            CrossReferenceTable crossReferenceTable,
            IReadOnlyList<PdfRevision> revisions,
            TrailerDictionary trailer)
        {
            this.inputBytes = inputBytes;
            this.version = version ?? throw new ArgumentNullException(nameof(version));
            this.catalogVersion = catalog?.Version;
            this.encryptionDictionary = encryptionDictionary;
            this.pdfScanner = pdfScanner ?? throw new ArgumentNullException(nameof(pdfScanner));
            this.filterProvider = filterProvider ?? throw new ArgumentNullException(nameof(filterProvider));
            this.bookmarksProvider = bookmarksProvider ?? throw new ArgumentNullException(nameof(bookmarksProvider));
            this.parsingOptions = parsingOptions;

            Information = information ?? throw new ArgumentNullException(nameof(information));
            pages = catalog.Pages;
            namedDestinations = catalog.NamedDestinations;
            Structure = new Structure(catalog, pdfScanner, filterProvider, trailer, crossReferenceTable, inputBytes, revisions);
            Advanced = new AdvancedPdfDocumentAccess(pdfScanner, filterProvider, catalog);
            documentForm = new Lazy<AcroForm>(() => acroFormFactory.GetAcroForm(catalog)!);
        }

        /// <summary>
        /// Creates a <see cref="PdfDocument"/> for reading from the provided file bytes.
        /// </summary>
        /// <param name="fileBytes">The bytes of the PDF file.</param>
        /// <param name="options">Optional parameters controlling parsing.</param>
        /// <returns>A <see cref="PdfDocument"/> providing access to the file contents.</returns>
        public static PdfDocument Open(byte[] fileBytes, ParsingOptions? options = null) => PdfDocumentFactory.Open(fileBytes, options);

        /// <summary>
        /// Creates a <see cref="PdfDocument"/> for reading from the provided file bytes.
        /// </summary>
        /// <param name="memory">The bytes of the PDF file.</param>
        /// <param name="options">Optional parameters controlling parsing.</param>
        /// <returns>A <see cref="PdfDocument"/> providing access to the file contents.</returns>
        public static PdfDocument Open(ReadOnlyMemory<byte> memory, ParsingOptions? options = null) => PdfDocumentFactory.Open(memory, options);

        /// <summary>
        /// Opens a file and creates a <see cref="PdfDocument"/> for reading from the provided file path.
        /// </summary>
        /// <param name="filePath">The full path to the file location of the PDF file.</param>
        /// <param name="options">Optional parameters controlling parsing.</param>
        /// <returns>A <see cref="PdfDocument"/> providing access to the file contents.</returns>
        public static PdfDocument Open(string filePath, ParsingOptions? options = null) => PdfDocumentFactory.Open(filePath, options);

        /// <summary>
        /// Creates a <see cref="PdfDocument"/> for reading from the provided stream.
        /// <para>
        /// If the stream provided is not seekable (<see cref="Stream.CanSeek"/> is <c>false</c>), the stream will be copied into a new <see cref="MemoryStream"/>.
        /// </para>
        /// The caller must manage disposing the stream. The created PdfDocument will not dispose the stream.
        /// </summary>
        /// <param name="stream">
        /// A stream of the file contents, this must support reading and seeking.
        /// <para>If the stream provided is not seekable (<see cref="Stream.CanSeek"/> is <c>false</c>), the stream will be copied into a new <see cref="MemoryStream"/>.</para>
        /// The PdfDocument will not dispose of the provided stream.
        /// </param>
        /// <param name="options">Optional parameters controlling parsing.</param>
        /// <returns>A <see cref="PdfDocument"/> providing access to the file contents.</returns>
        public static PdfDocument Open(Stream stream, ParsingOptions? options = null) => PdfDocumentFactory.Open(stream, options);

        /// <summary>
        /// Add a page factory.
        /// </summary>
        public void AddPageFactory<TPage>(IPageFactory<TPage> pageFactory)
        {
            pages.AddPageFactory(pageFactory);
        }

        /// <summary>
        /// Add a page factory.
        /// </summary>
#if NET
        public void AddPageFactory<TPage, [System.Diagnostics.CodeAnalysis.DynamicallyAccessedMembers(System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.PublicConstructors)] TPageFactory>(Action<TPageFactory>? configureFactory = null) where TPageFactory : IPageFactory<TPage>
#else
        public void AddPageFactory<TPage, TPageFactory>(Action<TPageFactory>? configureFactory = null) where TPageFactory : IPageFactory<TPage>
#endif
        {
            pages.AddPageFactory<TPage, TPageFactory>(configureFactory);
        }

        /// <summary>
        /// Get the page with the specified page number (1 indexed).
        /// </summary>
        /// <param name="pageNumber">The number of the page to return, this starts from 1.</param>
        /// <returns>The page.</returns>
        public Page GetPage(int pageNumber) => GetPage(pageNumber, CancellationToken.None);

        /// <summary>
        /// Get the page with the specified page number (1 indexed).
        /// </summary>
        /// <param name="pageNumber">The number of the page to return, this starts from 1.</param>
        /// <param name="token">The cancellation token.</param>
        /// <returns>The page.</returns>
        public Page GetPage(int pageNumber, CancellationToken token)
        {
            if (isDisposed)
            {
                throw new ObjectDisposedException("Cannot access page after the document is disposed.");
            }

            parsingOptions.Logger.Debug($"Accessing page {pageNumber}.");

            try
            {
                return pages.GetPage(pageNumber, namedDestinations, parsingOptions, token);
            }
            catch (Exception ex) when (ex is not OperationCanceledException && !ex.IsInputStreamFailure())
            {
                if (IsEncrypted)
                {
                    throw new PdfDocumentEncryptedException("Document was encrypted which may have caused error when retrieving page.", encryptionDictionary, ex);
                }

                throw;
            }
        }

        /// <summary>
        /// Get the page with the specified page number (1 indexed), using the specified page factory.
        /// </summary>
        /// <typeparam name="TPage"></typeparam>
        /// <param name="pageNumber">The number of the page to return, this starts from 1.</param>
        /// <returns>The page.</returns>
        public TPage GetPage<TPage>(int pageNumber) => GetPage<TPage>(pageNumber, CancellationToken.None);

        /// <summary>
        /// Get the page with the specified page number (1 indexed), using the specified page factory.
        /// </summary>
        /// <typeparam name="TPage"></typeparam>
        /// <param name="pageNumber">The number of the page to return, this starts from 1.</param>
        /// <param name="token">The cancellation token.</param>
        /// <returns>The page.</returns>
        public TPage GetPage<TPage>(int pageNumber, CancellationToken token)
        {
            if (isDisposed)
            {
                throw new ObjectDisposedException("Cannot access page after the document is disposed.");
            }

            parsingOptions.Logger.Debug($"Accessing page {pageNumber}.");

            try
            {
                return pages.GetPage<TPage>(pageNumber, namedDestinations, parsingOptions, token);
            }
            catch (Exception ex) when (ex is not OperationCanceledException && !ex.IsInputStreamFailure())
            {
                if (IsEncrypted)
                {
                    throw new PdfDocumentEncryptedException("Document was encrypted which may have caused error when retrieving page.", encryptionDictionary!, ex);
                }

                throw;
            }
        }

        /// <summary>
        /// Gets all pages in this document in order.
        /// </summary>
        public IEnumerable<Page> GetPages() => GetPages(CancellationToken.None);

        /// <summary>
        /// Gets all pages in this document in order.
        /// </summary>
        /// <param name="token">The cancellation token, checked as each page is read.</param>
        public IEnumerable<Page> GetPages(CancellationToken token)
        {
            for (var i = 0; i < NumberOfPages; i++)
            {
                yield return GetPage(i + 1, token);
            }
        }

        /// <summary>
        /// Gets all pages in this document in order, using the specified page factory.
        /// </summary>
        public IEnumerable<TPage> GetPages<TPage>() => GetPages<TPage>(CancellationToken.None);

        /// <summary>
        /// Gets all pages in this document in order, using the specified page factory.
        /// </summary>
        /// <param name="token">The cancellation token, checked as each page is read.</param>
        public IEnumerable<TPage> GetPages<TPage>(CancellationToken token)
        {
            for (var i = 0; i < NumberOfPages; i++)
            {
                yield return GetPage<TPage>(i + 1, token);
            }
        }

        /// <summary>
        /// Get the document level metadata if present.
        /// The metadata is XML in the (Extensible Metadata Platform) XMP format.
        /// </summary>
        /// <remarks>This will throw a <see cref="ObjectDisposedException"/> if called on a disposed <see cref="PdfDocument"/>.</remarks>
        /// <param name="metadata">The metadata stream if it exists.</param>
        /// <returns><see langword="true"/> if the metadata is present, <see langword="false"/> otherwise.</returns>
        public bool TryGetXmpMetadata([NotNullWhen(true)] out XmpMetadata? metadata)
        {
            if (isDisposed)
            {
                throw new ObjectDisposedException("Cannot access the document metadata after the document is disposed.");
            }

            metadata = null;

            if (!Structure.Catalog.CatalogDictionary.TryGet(NameToken.Metadata, pdfScanner, out StreamToken? xmpStreamToken))
            {
                return false;
            }

            metadata = new XmpMetadata(xmpStreamToken, filterProvider, pdfScanner);

            return true;
        }

        /// <summary>
        /// Gets the bookmarks if this document contains some.
        /// </summary>
        /// <remarks>This will throw a <see cref="ObjectDisposedException"/> if called on a disposed <see cref="PdfDocument"/>.</remarks>
        public bool TryGetBookmarks([NotNullWhen(true)] out Bookmarks? bookmarks, bool allowContainerNode = false)
        {
            if (isDisposed)
            {
                throw new ObjectDisposedException("Cannot access the bookmarks after the document is disposed.");
            }

            bookmarks = bookmarksProvider.GetBookmarks(Structure.Catalog, allowContainerNode);

            return bookmarks != null;
        }

        /// <summary>
        /// Gets the form if this document contains one.
        /// </summary>
        /// <remarks>This will throw a <see cref="ObjectDisposedException"/> if called on a disposed <see cref="PdfDocument"/>.</remarks>
        /// <returns>An <see cref="AcroForm"/> from the document or <see langword="null"/> if not present.</returns>
        public bool TryGetForm(out AcroForm form)
        {
            if (isDisposed)
            {
                throw new ObjectDisposedException("Cannot access the form after the document is disposed.");
            }

            form = documentForm.Value;

            return form != null;
        }

        /// <inheritdoc />
        /// <summary>
        /// Dispose the <see cref="T:UglyToad.PdfPig.PdfDocument" /> and close any unmanaged resources.
        /// </summary>
        public void Dispose()
        {
            try
            {
                Advanced.Dispose();
                pdfScanner.Dispose();
                inputBytes.Dispose();
                pages.Dispose();
            }
            catch (Exception ex)
            {
                parsingOptions.Logger.Error("Failed disposing the PdfDocument due to an error.", ex);
            }
            finally
            {
                isDisposed = true;
            }
        }
    }
}
