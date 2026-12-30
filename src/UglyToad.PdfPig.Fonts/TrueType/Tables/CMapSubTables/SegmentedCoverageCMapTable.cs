namespace UglyToad.PdfPig.Fonts.TrueType.Tables.CMapSubTables
{
    using System;
    using System.IO;
    using Core;

    /// <summary>
    /// A format 12 CMap sub-table which maps 32 bit character codes to glyph indices in groups of consecutive codes.
    /// Fonts use it with the Windows Unicode full repertoire encoding (3, 10) to map characters outside the Basic
    /// Multilingual Plane.
    /// </summary>
    internal sealed class SegmentedCoverageCMapTable : ICMapSubTable, IWriteable
    {
        private const ushort Format = 12;
        private const int HeaderLength = 16;
        private const int GroupLength = 12;

        private readonly uint[] startCharacterCodes;
        private readonly uint[] endCharacterCodes;
        private readonly uint[] startGlyphIndices;

        /// <inheritdoc />
        public TrueTypeCMapPlatform PlatformId { get; }

        /// <inheritdoc />
        public ushort EncodingId { get; }

        /// <summary>
        /// The language of a Macintosh platform sub-table, 0 for any other.
        /// </summary>
        public uint Language { get; }

        /// <summary>
        /// Create a new <see cref="SegmentedCoverageCMapTable"/> from groups sorted by their start character code.
        /// </summary>
        public SegmentedCoverageCMapTable(TrueTypeCMapPlatform platformId, ushort encodingId, uint language,
            uint[] startCharacterCodes, uint[] endCharacterCodes, uint[] startGlyphIndices)
        {
            this.startCharacterCodes = startCharacterCodes ?? throw new ArgumentNullException(nameof(startCharacterCodes));
            this.endCharacterCodes = endCharacterCodes ?? throw new ArgumentNullException(nameof(endCharacterCodes));
            this.startGlyphIndices = startGlyphIndices ?? throw new ArgumentNullException(nameof(startGlyphIndices));

            if (endCharacterCodes.Length != startCharacterCodes.Length || startGlyphIndices.Length != startCharacterCodes.Length)
            {
                throw new ArgumentException("Each group needs a start character code, an end character code and a start glyph index.");
            }

            PlatformId = platformId;
            EncodingId = encodingId;
            Language = language;
        }

        /// <inheritdoc />
        public int CharacterCodeToGlyphIndex(int characterCode)
        {
            if (characterCode < 0)
            {
                return 0;
            }

            var code = (uint)characterCode;

            // The groups are sorted by start character code and do not overlap, so search for the last group starting at or before the code.
            var low = 0;
            var high = startCharacterCodes.Length - 1;
            while (low <= high)
            {
                var middle = low + ((high - low) / 2);
                if (startCharacterCodes[middle] > code)
                {
                    high = middle - 1;
                }
                else if (endCharacterCodes[middle] < code)
                {
                    low = middle + 1;
                }
                else
                {
                    var glyphIndex = startGlyphIndices[middle] + (code - startCharacterCodes[middle]);
                    return glyphIndex > int.MaxValue ? 0 : (int)glyphIndex;
                }
            }

            return 0;
        }

        /// <summary>
        /// Read a format 12 sub-table from just after its format number.
        /// </summary>
        public static SegmentedCoverageCMapTable Load(TrueTypeDataBytes data, TrueTypeCMapPlatform platformId, ushort encodingId)
        {
            // Unlike the 16 bit formats, the format number is followed by a reserved 16 bit value and a 32 bit length.
            var reserved = data.ReadUnsignedShort();
            var length = data.ReadUnsignedInt();
            var language = data.ReadUnsignedInt();
            var numberOfGroups = data.ReadUnsignedInt();

            // Read only the groups both the sub-table length and the remaining font data can hold.
            long maximumGroups = length < HeaderLength ? 0 : (length - HeaderLength) / GroupLength;
            var remainingGroups = Math.Max(0, data.Length - data.Position) / GroupLength;
            numberOfGroups = (uint)Math.Min(numberOfGroups, Math.Min(maximumGroups, remainingGroups));

            var starts = new uint[numberOfGroups];
            var ends = new uint[numberOfGroups];
            var glyphs = new uint[numberOfGroups];

            for (var i = 0; i < numberOfGroups; i++)
            {
                starts[i] = data.ReadUnsignedInt();
                ends[i] = data.ReadUnsignedInt();
                glyphs[i] = data.ReadUnsignedInt();
            }

            return new SegmentedCoverageCMapTable(platformId, encodingId, language, starts, ends, glyphs);
        }

        /// <inheritdoc />
        public void Write(Stream stream)
        {
            stream.WriteUShort(Format);
            stream.WriteUShort(0);
            stream.WriteUInt(HeaderLength + (GroupLength * startCharacterCodes.Length));
            stream.WriteUInt(Language);
            stream.WriteUInt(startCharacterCodes.Length);

            for (var i = 0; i < startCharacterCodes.Length; i++)
            {
                stream.WriteUInt(startCharacterCodes[i]);
                stream.WriteUInt(endCharacterCodes[i]);
                stream.WriteUInt(startGlyphIndices[i]);
            }
        }
    }
}
