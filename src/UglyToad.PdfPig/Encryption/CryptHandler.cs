namespace UglyToad.PdfPig.Encryption
{
    using System;
    using Exceptions;
    using Tokenization.Scanner;
    using Tokens;

    internal class CryptHandler
    {
        public CryptDictionary StreamDictionary { get; }

        public CryptDictionary StringDictionary { get; }

        public CryptHandler(DictionaryToken cryptDictionary,
            NameToken streamName, NameToken stringName, IPdfTokenScanner tokenScanner)
        {
            if (cryptDictionary is null)
            {
                throw new ArgumentNullException(nameof(cryptDictionary));
            }

            if (streamName is null)
            {
                throw new ArgumentNullException(nameof(streamName));
            }

            if (stringName is null)
            {
                throw new ArgumentNullException(nameof(stringName));
            }

            StreamDictionary = ParseCryptDictionary(cryptDictionary, streamName, tokenScanner);
            StringDictionary = ParseCryptDictionary(cryptDictionary, stringName, tokenScanner);
        }

        private static CryptDictionary ParseCryptDictionary(DictionaryToken cryptDictionary, NameToken name, IPdfTokenScanner tokenScanner)
        {
            if (name == NameToken.Identity)
            {
                return CryptDictionary.Identity;
            }

            if (!cryptDictionary.TryGet(name, tokenScanner, out DictionaryToken? cryptDictionaryToken))
            {
                throw new PdfDocumentEncryptedException($"Could not find named crypt filter {name} for decryption in crypt dictionary: {cryptDictionaryToken}.");
            }

            if (cryptDictionaryToken.TryGet(NameToken.Type, tokenScanner, out NameToken? typeName) && typeName != NameToken.CryptFilter && typeName != NameToken.CryptAlgorithm)
            {
                throw new PdfDocumentEncryptedException($"Invalid crypt dictionary type {typeName} for crypt filter {name}: {cryptDictionaryToken}.");
            }

            var cfmName = cryptDictionaryToken.TryGet(NameToken.Cfm, tokenScanner, out NameToken? cfm) ? cfm : NameToken.None;

            CryptDictionary.Method method;
            if (cfmName == NameToken.None)
            {
                method = CryptDictionary.Method.None;
            }
            else if (cfmName == NameToken.V2)
            {
                method = CryptDictionary.Method.V2;
            }
            else if (cfmName == NameToken.Aesv2)
            {
                method = CryptDictionary.Method.AesV2;
            }
            else if (cfmName == NameToken.Aesv3)
            {
                method = CryptDictionary.Method.AesV3;
            }
            else
            {
                throw new PdfDocumentEncryptedException($"Unrecognized CFM option for crypt filter {cfm}: {cryptDictionaryToken}.");
            }

            var eventName = cryptDictionaryToken.TryGet(NameToken.AuthEvent, tokenScanner, out NameToken? auth) ? auth : NameToken.DocOpen;

            CryptDictionary.TriggerEvent @event;
            if (eventName == NameToken.DocOpen)
            {
                @event = CryptDictionary.TriggerEvent.DocumentOpen;
            }
            else if (eventName == NameToken.EfOpen)
            {
                @event = CryptDictionary.TriggerEvent.EmbeddedFileOpen;
            }
            else
            {
                throw new PdfDocumentEncryptedException($"Unrecognized AuthEvent option for crypt filter {eventName}: {cryptDictionaryToken}.");
            }

            var length = cryptDictionaryToken.TryGet(NameToken.Length, tokenScanner, out NumericToken? lengthNumeric) ? lengthNumeric.Int : 0;

            return new CryptDictionary(method, @event, length);
        }
    }
}
