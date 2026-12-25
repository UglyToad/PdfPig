namespace UglyToad.PdfPig.Tests.Integration
{
    using Content;
    using Exceptions;
    using Outline.Destinations;
    using PdfPig.Core;
    using PdfPig.Tokens;

    public class EncryptedDocumentTests
    {
        private const string FileName = "encrypted-password-is-password.pdf";
        private const string Password = "password";

        [Fact]
        public void NoPasswordThrows()
        {
            Action action = () => PdfDocument.Open(GetPath());

            Assert.Throws<PdfDocumentEncryptedException>(action);
        }

        [Fact]
        public void CanOpenDocumentAndGetPage()
        {
            using (var document = PdfDocument.Open(GetPath(), new ParsingOptions
            {
                Password = Password
            }))
            {
                foreach (var page in document.GetPages())
                {
                    Assert.NotNull(page.Text);
                }
            }
        }

        [Fact]
        public void CanProvideMultiplePasswords()
        {
            using (var document = PdfDocument.Open(GetPath(), new ParsingOptions
            {
                Passwords = new List<string> { "pangolin", "harpsichord", Password }
            }))
            {
                foreach (var page in document.GetPages())
                {
                    Assert.NotNull(page.Text);
                }
            }
        }

        [Fact]
        public void CanReadDocumentWithUEAsString()
        {
            using (var document = PdfDocument.Open(IntegrationHelpers.GetSpecificTestDocumentPath("string_encryption_key.pdf")))
            {
                Assert.NotNull(document.Information.Producer);
            }
        }
        
        [Theory]
        [InlineData("direct-RC4.pdf")]
        [InlineData("direct-AES256.pdf")]
        public void DecryptsStringsInDirectDictionariesOfTheCatalog(string fileName)
        {
            // The names tree is a direct dictionary in the catalog object, so its strings
            // must be decrypted using the catalog object's key.
            using (var document = PdfDocument.Open(IntegrationHelpers.GetSpecificTestDocumentPath(fileName), new ParsingOptions
            {
                Password = "test"
            }))
            {
                Assert.True(document.Advanced.TryGetEmbeddedFiles(out var files));

                Assert.Equal(2, files.Count);
                Assert.Equal("b.txt", files[0].Name);
                Assert.Equal(3, files[0].Bytes.Length);
                Assert.Equal("factur-x.xml", files[1].Name);
                Assert.Equal(4, files[1].Bytes.Length);
            }
        }

        [Theory]
        [InlineData("direct-RC4.pdf", "0000012564", "0000002865")]
        [InlineData("direct-AES256.pdf", "0000013482", "0000003758")]
        public void DecryptsObjectsCachedWhileSearchingADamagedFile(string fileName, string encryptionOffset, string otherOffset)
        {
            // The xref entry of the encryption dictionary, object 20, points to object 19, so the scanner
            // searches the whole file and caches every object before the encryption handler is set.
            var content = OtherEncodings.BytesAsLatin1String(File.ReadAllBytes(IntegrationHelpers.GetSpecificTestDocumentPath(fileName)));
            var entry = encryptionOffset + " 00000 n";
            Assert.Contains(entry, content);
            var damaged = OtherEncodings.StringAsLatin1Bytes(content.Replace(entry, otherOffset + " 00000 n"));

            using (var document = PdfDocument.Open(damaged, new ParsingOptions
            {
                Password = "test"
            }))
            {
                Assert.True(document.Advanced.TryGetEmbeddedFiles(out var files));

                Assert.Equal(new[] { "b.txt", "factur-x.xml" }, files.Select(x => x.Name));
                Assert.Equal("bbb"u8.ToArray(), files[0].Bytes.ToArray());
                Assert.Equal("<x/>"u8.ToArray(), files[1].Bytes.ToArray());
                Assert.Equal("Siberix Report Writer 11.3.0", document.Information.Producer);
            }
        }

        [Fact]
        public void CanReadDocumentWithEmptyStringEncryptedWithAESEncryptionAndOnlyIV()
        {
            using (var document = PdfDocument.Open(IntegrationHelpers.GetSpecificTestDocumentPath("r4_aes_empty_string.pdf")))
            {
                Assert.Empty(document.Information.Producer);
            }
        }

        [Fact]
        public void CanReadDocumentWithNoKeyLengthAndRevision4()
        {
            using (var document = PdfDocument.Open(IntegrationHelpers.GetSpecificTestDocumentPath("r4_aesv2_no_length")))
            {
                Assert.Empty(document.Information.Producer);
            }
        }

        [Fact]
        public void CanDecryptStringWhenCiphertextStartsWithBom()
        {
            // The Keywords string in this PDF has ciphertext bytes starting with FF FE (UTF-16 LE BOM).
            // Without the fix, StringTokenizer detects the BOM on encrypted bytes, strips 2 bytes,
            // and the subsequent RC4 decryption produces garbage.
            using (var document = PdfDocument.Open(
                IntegrationHelpers.GetSpecificTestDocumentPath("test-bom-encrypted.pdf")))
            {
                Assert.True(document.IsEncrypted);
         
                var keywords = document.Information.Keywords;
         
                Assert.NotNull(keywords);
                Assert.Contains("sample keywords for testing encrypted PDF string decryption", keywords);
            }
        }

        [Fact]
        public void CanReadUnencryptedMetadataWithCryptFilter()
        {
            // AESV2 document with /EncryptMetadata false: the XMP stream is stored in clear with /Filter [/Crypt].
            using (var document = PdfDocument.Open(IntegrationHelpers.GetSpecificTestDocumentPath("0000281.pdf")))
            {
                Assert.True(document.IsEncrypted);

                Assert.True(document.TryGetXmpMetadata(out var metadata));

                var xmp = metadata.GetXDocument();
                Assert.Equal("xmpmeta", xmp.Root!.Name.LocalName);
                Assert.Contains("Avis de situation au répertoire Sirene", xmp.ToString());

                var page = document.GetPage(1);
                Assert.StartsWith("REPUBLIQUE FRANCAISE", page.Text);
            }
        }

        [Theory]
        [InlineData("indirect-cf-AES128.pdf")]
        [InlineData("indirect-cf-AES256.pdf")]
        [InlineData("indirect-crypt-filter-AES256.pdf")]
        [InlineData("indirect-stmf-AES128.pdf")]
        [InlineData("indirect-strf-AES128.pdf")]
        [InlineData("indirect-cfm-AES128.pdf")]
        public void CanOpenDocumentWithIndirectCryptFilters(string fileName)
        {
            // Owner password only, so the empty user password opens it. Each file has an indirect reference
            // for at least one of /CF, the /StdCF filter, /StmF, /StrF and /CFM.
            using (var document = PdfDocument.Open(IntegrationHelpers.GetSpecificTestDocumentPath(fileName)))
            {
                Assert.True(document.IsEncrypted);
                Assert.Equal("Indirect crypt filters", document.Information.Title);
                Assert.Equal("Hello World", document.GetPage(1).Text);
            }
        }

        [Fact]
        public void CancellationIsNotWrappedForEncryptedDocument()
        {
            // A page factory that honours a cancellation token throws OperationCanceledException;
            // callers catch that type, so it must not become a PdfDocumentEncryptedException.
            using (var document = PdfDocument.Open(GetPath(), new ParsingOptions { Password = Password }))
            {
                Assert.True(document.IsEncrypted);

                document.AddPageFactory(new ThrowingPageFactory(new OperationCanceledException()));

                Assert.Throws<OperationCanceledException>(() => document.GetPage<object>(1));
            }
        }

        [Fact]
        public void OtherPageErrorsAreStillWrappedForEncryptedDocument()
        {
            using (var document = PdfDocument.Open(GetPath(), new ParsingOptions { Password = Password }))
            {
                document.AddPageFactory(new ThrowingPageFactory(new InvalidOperationException()));

                var ex = Assert.Throws<PdfDocumentEncryptedException>(() => document.GetPage<object>(1));
                Assert.IsType<InvalidOperationException>(ex.InnerException);
            }
        }

        [Theory]
        [InlineData("indirect-o-AES128.pdf")]
        [InlineData("indirect-u-AES128.pdf")]
        public void CanOpenDocumentWithIndirectOwnerOrUserEntry(string fileName)
        {
            // Owner password only, so the empty user password opens it.
            using (var document = PdfDocument.Open(IntegrationHelpers.GetSpecificTestDocumentPath(fileName)))
            {
                Assert.True(document.IsEncrypted);
                Assert.Equal("Indirect owner and user strings", document.Information.Title);
                Assert.Equal("Hello World", document.GetPage(1).Text);
            }
        }

        [Fact]
        public void HexStringIsNotDecryptedWithoutStringFilter()
        {
            // No /StrF, so strings use the Identity filter. The title is an unencrypted hex string.
            using (var document = PdfDocument.Open(IntegrationHelpers.GetSpecificTestDocumentPath("hex-string-no-strf-AES128.pdf")))
            {
                Assert.True(document.IsEncrypted);
                Assert.Equal("Unencrypted hex string", document.Information.Title);
                Assert.Equal("Hello World", document.GetPage(1).Text);
            }
        }

        [Theory]
        [InlineData("catalog-in-object-stream-RC4.pdf")]
        [InlineData("catalog-in-uncompressed-object-stream-RC4.pdf")]
        public void CanOpenDocumentWithCatalogInEncryptedObjectStream(string fileName)
        {
            using (var document = PdfDocument.Open(IntegrationHelpers.GetSpecificTestDocumentPath(fileName)))
            {
                Assert.True(document.IsEncrypted);
                Assert.Equal("Hello World", document.GetPage(1).Text);
            }
        }

        private static string GetPath() => IntegrationHelpers.GetSpecificTestDocumentPath(FileName);

        private sealed class ThrowingPageFactory(Exception exception) : IPageFactory<object>
        {
            public object Create(int number,
                DictionaryToken dictionary,
                PageTreeMembers pageTreeMembers,
                NamedDestinations namedDestinations,
                CancellationToken token)
            {
                throw exception;
            }
        }
    }
}
