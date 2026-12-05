namespace UglyToad.PdfPig.Parser.Parts;

using Core;
using Tokenization;
using Tokenization.Scanner;
using Tokens;

/// <summary>
/// Reads one dictionary from its physical spelling. Decoding a string loses the length of escapes
/// and padding, and lenient recovery of a missing delimiter cannot establish a source range.
/// </summary>
internal sealed class DictionaryValueLocator(IInputBytes bytes, StackDepthGuard depth, NameToken[] path)
{
    private readonly CoreTokenScanner nameScanner = new CoreTokenScanner(bytes, depth);
    private (long Start, long End)? result;

    public (long Start, long End)? Locate(IndirectReference owner)
    {
        if ((bytes.CurrentOffset > 0 && !ReadHelper.IsEndOfName(bytes.CurrentByte)) ||
            !ReadUnsignedInteger(out var number) || number != owner.ObjectNumber)
        {
            return default;
        }

        SkipTrivia();
        if (!ReadUnsignedInteger(out var generation) || generation != owner.Generation)
        {
            return default;
        }

        SkipTrivia();
        if (!ReadKeyword("obj"))
        {
            return default;
        }

        SkipTrivia();
        if (!Take('<') || !Take('<') || !ReadDictionary(0))
        {
            return default;
        }

        SkipTrivia();
        var complete = bytes.Peek() == 's' ? ReadKeyword("stream") : ReadKeyword("endobj");
        return complete ? result : default;
    }

    // pathIndex == -1 means this container is outside the requested path.
    private bool ReadDictionary(int pathIndex)
    {
        var matched = false;
        SkipTrivia();
        while (bytes.Peek() == '/')
        {
            if (!TryReadName(out var key))
            {
                return false;
            }
            var onPath = pathIndex >= 0 && key.Equals(path[pathIndex]);
            if (onPath && matched)
            {
                return false;
            }

            matched |= onPath;
            SkipTrivia();
            var start = bytes.CurrentOffset;
            var leaf = onPath && pathIndex == path.Length - 1;
            if (!ReadValue(onPath && !leaf ? pathIndex + 1 : -1))
            {
                return false;
            }

            if (leaf)
            {
                result = (start, bytes.CurrentOffset);
            }

            SkipTrivia();
        }

        return Take('>') && Take('>');
    }

    private bool ReadValue(int pathIndex)
    {
        depth.Enter();
        try
        {
            switch (bytes.Peek())
            {
                case (byte)'<':
                    bytes.MoveNext();
                    if (Take('<'))
                    {
                        return ReadDictionary(pathIndex);
                    }

                    while (bytes.MoveNext())
                    {
                        if (!ReadHelper.IsWhitespace(bytes.CurrentByte) && !ReadHelper.IsHex(bytes.CurrentByte))
                        {
                            return bytes.CurrentByte == '>';
                        }
                    }
                    return false;
                case (byte)'[':
                    bytes.MoveNext();
                    SkipTrivia();
                    while (!Take(']'))
                    {
                        if (!ReadValue(-1))
                        {
                            return false;
                        }
                        SkipTrivia();
                    }
                    return true;
                case (byte)'(':
                    return ReadLiteralString();
                case (byte)'/':
                    return TryReadName(out _);
                case (byte)'t':
                    return ReadKeyword("true");
                case (byte)'f':
                    return ReadKeyword("false");
                case (byte)'n':
                    return ReadKeyword("null");
                default:
                    return ReadNumberOrReference();
            }
        }
        finally
        {
            depth.Exit();
        }
    }

    private bool TryReadName(out NameToken name)
    {
        // NameTokenizer also decodes #xx escapes and non-ASCII names. It reads one delimiter ahead.
        nameScanner.ClearPreReadByte();
        if (!nameScanner.TryReadToken(out name) || bytes.CurrentOffset >= bytes.Length)
        {
            return false;
        }
        bytes.Seek(bytes.CurrentOffset - 1);
        return true;
    }

    private bool ReadLiteralString()
    {
        bytes.MoveNext();
        var nesting = 1;
        while (bytes.MoveNext())
        {
            switch (bytes.CurrentByte)
            {
                case (byte)'\\':
                    bytes.MoveNext();
                    break;
                case (byte)'(':
                    nesting++;
                    break;
                case (byte)')':
                    if (--nesting == 0)
                    {
                        return true;
                    }
                    break;
            }

            // If the tokenizer could end this string early, the dictionary has no reliable range.
            if (bytes.CurrentByte == ')' && StringTokenizer.HasRecoveryTerminator(bytes))
            {
                return false;
            }
        }
        return false;
    }

    private bool ReadNumberOrReference()
    {
        // Only an unsigned integer can start an indirect reference. Speculative reads of the
        // generation and R must leave a standalone number's trailing whitespace outside its range.
        var start = bytes.CurrentOffset;
        if (ReadUnsignedInteger(out var objectNumber))
        {
            var end = bytes.CurrentOffset;
            SkipTrivia();
            if (objectNumber > 0 && ReadUnsignedInteger(out var generation) && generation <= ushort.MaxValue)
            {
                SkipTrivia();
                if (ReadKeyword("R"))
                {
                    return true;
                }
            }
            bytes.Seek(end);
            return true;
        }

        bytes.Seek(start);
        if (bytes.Peek() is (byte)'+' or (byte)'-')
        {
            bytes.MoveNext();
        }
        var digits = SkipDigits();
        if (Take('.'))
        {
            digits |= SkipDigits();
        }
        return digits && AtTokenBoundary();
    }

    private bool SkipDigits()
    {
        var start = bytes.CurrentOffset;
        while (bytes.Peek() is byte b && ReadHelper.IsDigit(b))
        {
            bytes.MoveNext();
        }
        return bytes.CurrentOffset > start;
    }

    private bool ReadUnsignedInteger(out long value)
    {
        value = 0;
        var start = bytes.CurrentOffset;
        while (bytes.Peek() is byte b && ReadHelper.IsDigit(b))
        {
            bytes.MoveNext();
            var digit = b - '0';
            if (value > (long.MaxValue - digit) / 10)
            {
                return false;
            }
            value = value * 10 + digit;
        }
        return bytes.CurrentOffset > start && AtTokenBoundary();
    }

    private void SkipTrivia()
    {
        while (bytes.Peek() is byte b)
        {
            if (b == '%')
            {
                while (bytes.MoveNext() && !ReadHelper.IsEndOfLine(bytes.CurrentByte)) { }
            }
            else if (ReadHelper.IsWhitespace(b))
            {
                bytes.MoveNext();
            }
            else
            {
                break;
            }
        }
    }

    private bool ReadKeyword(string keyword)
    {
        foreach (var c in keyword)
        {
            if (!Take(c))
            {
                return false;
            }
        }
        return AtTokenBoundary();
    }

    private bool AtTokenBoundary() => bytes.Peek() is not byte b || ReadHelper.IsEndOfName(b);

    private bool Take(char c) => bytes.Peek() == c && bytes.MoveNext();
}
