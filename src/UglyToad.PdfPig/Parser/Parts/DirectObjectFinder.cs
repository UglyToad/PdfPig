namespace UglyToad.PdfPig.Parser.Parts
{
    using System.Collections.Generic;
    using System.Diagnostics.CodeAnalysis;
    using Core;
    using Tokenization.Scanner;
    using Tokens;

    /// <summary>
    /// Direct object finder.
    /// </summary>
    public static class DirectObjectFinder
    {
        internal static IToken Resolve(IToken token, IPdfTokenScanner scanner, out IndirectReference? reference)
        {
            reference = null;
            if (token is ObjectToken indirectObject)
            {
                reference = indirectObject.Number;
                token = indirectObject.Data;
            }
            if (token is not IndirectReferenceToken)
            {
                return token;
            }

            HashSet<IndirectReference>? chain = null;
            var entered = 0;
            try
            {
                while (token is IndirectReferenceToken next)
                {
                    // Most references resolve in one step. Track aliases when a second lookup is needed.
                    if (reference.HasValue)
                    {
                        chain ??= new HashSet<IndirectReference> { reference.Value };
                        if (!chain.Add(next.Data))
                        {
                            throw new PdfDocumentFormatException($"Circular indirect reference at {next.Data}.");
                        }
                    }

                    scanner.StackDepthGuard.Enter();
                    entered++;
                    var obj = scanner.Get(next.Data);
                    if (obj is null)
                    {
                        reference = null;
                        return NullToken.Instance;
                    }
                    reference = obj.Number;
                    token = obj.Data;
                }
            }
            finally
            {
                for (var i = 0; i < entered; i++)
                {
                    scanner.StackDepthGuard.Exit();
                }
            }

            return token;
        }

        /// <summary>
        /// Try and get the token value, using the <see cref="IPdfTokenScanner"/> if it is a <see cref="IndirectReferenceToken"/>.
        /// </summary>
        public static bool TryGet<T>(IToken? token, IPdfTokenScanner scanner, [NotNullWhen(true)] out T? tokenResult)
            where T : class, IToken
        {
            tokenResult = null;
            if (token is T t)
            {
                tokenResult = t;
                return true;
            }

            if (token is not IndirectReferenceToken reference
                || !TryGetDirect(reference, scanner, out var direct)
                || direct is not T tDirect)
            {
                return false;
            }

            tokenResult = tDirect;
            return true;
        }

        /// <summary>
        /// Try and get the object a reference leads to, following references to references.
        /// </summary>
        internal static bool TryGetDirect(IndirectReferenceToken reference, IPdfTokenScanner scanner, [NotNullWhen(true)] out IToken? tokenResult)
        {
            tokenResult = null;
            var entered = 0;
            try
            {
                while (true)
                {
                    scanner.StackDepthGuard.Enter();
                    entered++;

                    var temp = scanner.Get(reference.Data);

                    if (temp is null)
                    {
                        return false;
                    }

                    if (temp.Data is not IndirectReferenceToken nestedReferenceToken)
                    {
                        tokenResult = temp.Data;
                        return true;
                    }

                    reference = nestedReferenceToken;
                }
            }
            catch (Exception ex) when (!ex.IsInputStreamFailure())
            {
                return false;
            }
            finally
            {
                for (var i = 0; i < entered; i++)
                {
                    scanner.StackDepthGuard.Exit();
                }
            }
        }

        /// <summary>
        /// Get the token value.
        /// </summary>
        public static T? Get<T>(IndirectReference reference, IPdfTokenScanner scanner)
            where T : class, IToken
        {
            var entered = 0;
            try
            {
                while (true)
                {
                    scanner.StackDepthGuard.Enter();
                    entered++;

                    var temp = scanner.Get(reference);
                    if (temp is null || temp.Data is NullToken)
                    {
                        return null;
                    }

                    if (temp.Data is T locatedResult)
                    {
                        return locatedResult;
                    }

                    if (temp.Data is IndirectReferenceToken nestedReference)
                    {
                        reference = nestedReference.Data;
                        continue;
                    }

                    if (temp.Data is ArrayToken array && array.Data.Count == 1)
                    {
                        var arrayElement = array.Data[0];

                        if (arrayElement is IndirectReferenceToken arrayReference)
                        {
                            reference = arrayReference.Data;
                            continue;
                        }

                        if (arrayElement is T arrayToken)
                        {
                            return arrayToken;
                        }
                    }

                    throw new PdfDocumentFormatException($"Could not find the object number {reference} with type {typeof(T).Name} instead, it was found with type {temp.GetType().Name}.");
                }
            }
            finally
            {
                for (var i = 0; i < entered; i++)
                {
                    scanner.StackDepthGuard.Exit();
                }
            }
        }

        /// <summary>
        /// Get the token value, using the <see cref="IPdfTokenScanner"/> if it is a <see cref="IndirectReferenceToken"/>.
        /// </summary>
        public static T? Get<T>(IToken token, IPdfTokenScanner scanner) where T : class, IToken
        {
            if (token is T result)
            {
                return result;
            }

            if (token is IndirectReferenceToken reference)
            {
                return Get<T>(reference.Data, scanner);
            }

            throw new PdfDocumentFormatException($"Could not find the object {token} with type {typeof(T).Name} instead, it was found with type {token.GetType().Name}.");
        }
    }
}
