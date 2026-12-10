namespace UglyToad.PdfPig.Tests.Fonts.Simple
{
    using System.Globalization;
    using System.Text;
    using PdfPig.Core;
    using PdfPig.Fonts.TrueType;
    using PdfPig.Fonts.TrueType.Parser;
    using TrueType;

    /// <summary>
    /// Builds a single page PDF that shows the same text with two Type 3 fonts that have no ToUnicode
    /// CMap and whose /Differences use "cNNN" glyph names.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Producers use "cNNN" names in two opposite ways, one font per way:
    /// <list type="bullet">
    /// <item><description>
    /// <see cref="IndexNamesFontName"/>: the character codes are ASCII and the glyph names are numbered in order
    /// of first use (code 84 'T' is /c1, code 104 'h' is /c2...). The number in the name is meaningless.
    /// </description></item>
    /// <item><description>
    /// <see cref="IndexCodesFontName"/>: the character codes are numbered in order of first use and the glyph
    /// names carry the ASCII value (code 1 is /c84 'T', code 2 is /c104 'h'...).
    /// </description></item>
    /// </list>
    /// </para>
    /// <para>
    /// Glyphs are drawn with the Roboto-Regular outlines from the test fonts so the page renders as normal text
    /// and can be checked by eye. Content streams are not compressed so the structure a test relies on can be
    /// read in the output. Nothing is taken from a real document.
    /// </para>
    /// </remarks>
    internal static class Type3CNumberNamesDocument
    {
        /// <summary>File name used when the document is written out for visual inspection.</summary>
        public const string FileName = "type3-cnn-glyph-names-no-tounicode.pdf";

        public const string SampleText = "The quick brown fox jumps over the lazy dog 0123456789";

        public const string IndexNamesFontName = "T3IndexNames";

        public const string IndexCodesFontName = "T3IndexCodes";

        private const double GlyphSpaceUnits = 1000;

        public static byte[] Build()
        {
            var roboto = TrueTypeFontParser.Parse(new TrueTypeDataBytes(TrueTypeTestHelper.GetFileBytes("Roboto-Regular")));
            var scale = GlyphSpaceUnits / roboto.GetUnitsPerEm();

            // Distinct characters of the sample text, in order of first use.
            var characters = SampleText.Distinct().ToList();

            var writer = new ObjectWriter();

            var catalog = writer.Reserve();
            var pages = writer.Reserve();
            var page = writer.Reserve();
            var contents = writer.Reserve();
            var helvetica = writer.Reserve();
            var indexNamesFont = writer.Reserve();
            var indexCodesFont = writer.Reserve();

            // One CharProc stream per character, shared by both fonts.
            var charProcs = new Dictionary<char, int>();
            var widths = new Dictionary<char, int>();
            foreach (var c in characters)
            {
                widths[c] = GetWidth(roboto, c, scale);
                charProcs[c] = writer.Add(Stream(GetCharProc(roboto, c, scale, widths[c])));
            }

            writer.Set(catalog, $"<< /Type /Catalog /Pages {Ref(pages)} >>");
            writer.Set(pages, $"<< /Type /Pages /Kids [{Ref(page)}] /Count 1 >>");
            writer.Set(page,
                $"<< /Type /Page /Parent {Ref(pages)} /MediaBox [0 0 612 300] /Contents {Ref(contents)} " +
                $"/Resources << /Font << /F1 {Ref(helvetica)} /T1 {Ref(indexNamesFont)} /T2 {Ref(indexCodesFont)} >> >> >>");
            writer.Set(helvetica, "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>");

            // Font 1: ASCII codes, names c1, c2... in order of first use.
            var indexNamesCodes = characters.ToDictionary(c => c, c => (int)c);
            writer.Set(indexNamesFont, Type3Font(IndexNamesFontName, characters, indexNamesCodes,
                c => $"c{characters.IndexOf(c) + 1}", charProcs, widths));

            // Font 2: codes 1, 2... in order of first use, names carry the ASCII value.
            var indexCodesCodes = characters.ToDictionary(c => c, c => characters.IndexOf(c) + 1);
            writer.Set(indexCodesFont, Type3Font(IndexCodesFontName, characters, indexCodesCodes,
                c => $"c{(int)c}", charProcs, widths));

            var indexCodesHex = string.Concat(SampleText.Select(c => indexCodesCodes[c].ToString("X2", CultureInfo.InvariantCulture)));

            var content = new StringBuilder()
                .Append("BT\n")
                .Append("/F1 10 Tf 40 265 Td (Type 3 fonts without ToUnicode whose /Differences use cNNN glyph names. Expected text of each sample line:) Tj\n")
                .Append($"0 -14 Td ({SampleText}) Tj\n")
                .Append("0 -36 Td (1. Character codes are ASCII, glyph names c1, c2, ... are numbered in order of first use.) Tj\n")
                .Append($"/T1 18 Tf 0 -26 Td ({SampleText}) Tj\n")
                .Append("/F1 10 Tf 0 -44 Td (2. Character codes 1, 2, ... are numbered in order of first use, glyph names c84, c104, ... are ASCII.) Tj\n")
                .Append($"/T2 18 Tf 0 -26 Td <{indexCodesHex}> Tj\n")
                .Append("ET")
                .ToString();

            writer.Set(contents, Stream(content));

            return writer.Build(catalog);
        }

        private static string Type3Font(string name, IReadOnlyList<char> characters, IReadOnlyDictionary<char, int> codes,
            Func<char, string> glyphName, IReadOnlyDictionary<char, int> charProcs, IReadOnlyDictionary<char, int> widths)
        {
            var byCode = characters.OrderBy(c => codes[c]).ToList();
            var firstChar = codes[byCode[0]];
            var lastChar = codes[byCode[byCode.Count - 1]];

            var differences = string.Join(" ", byCode.Select(c => $"{codes[c]} /{glyphName(c)}"));
            var procs = string.Join(" ", byCode.Select(c => $"/{glyphName(c)} {Ref(charProcs[c])}"));

            var widthValues = new int[lastChar - firstChar + 1];
            foreach (var c in characters)
            {
                widthValues[codes[c] - firstChar] = widths[c];
            }

            return $"<< /Type /Font /Subtype /Type3 /Name /{name} /FontBBox [-100 -300 1200 1000] " +
                   "/FontMatrix [0.001 0 0 0.001 0 0] " +
                   $"/CharProcs << {procs} >> " +
                   $"/Encoding << /Type /Encoding /Differences [{differences}] >> " +
                   $"/FirstChar {firstChar} /LastChar {lastChar} /Widths [{string.Join(" ", widthValues.Select(N))}] " +
                   "/Resources << >> >>";
        }

        private static int GetWidth(TrueTypeFont font, char c, double scale)
        {
            if (!font.TryGetAdvanceWidth(c, out var advance))
            {
                throw new InvalidOperationException($"Roboto has no advance width for '{c}'.");
            }

            return Round(advance * scale);
        }

        private static string GetCharProc(TrueTypeFont font, char c, double scale, int width)
        {
            if (!font.TryGetPath(c, out var path) || path.Count == 0)
            {
                // Space: no outline, only an advance.
                return $"{N(width)} 0 d0";
            }

            var sb = new StringBuilder();
            var minX = int.MaxValue;
            var minY = int.MaxValue;
            var maxX = int.MinValue;
            var maxY = int.MinValue;

            string P(PdfPoint p)
            {
                var x = Round(p.X * scale);
                var y = Round(p.Y * scale);
                minX = Math.Min(minX, x);
                minY = Math.Min(minY, y);
                maxX = Math.Max(maxX, x);
                maxY = Math.Max(maxY, y);
                return $"{N(x)} {N(y)}";
            }

            foreach (var subpath in path)
            {
                foreach (var command in subpath.Commands)
                {
                    switch (command)
                    {
                        case PdfSubpath.Move move:
                            sb.Append($"{P(move.Location)} m\n");
                            break;
                        case PdfSubpath.Line line:
                            sb.Append($"{P(line.To)} l\n");
                            break;
                        case PdfSubpath.QuadraticBezierCurve quadratic:
                        {
                            // Elevate to a cubic curve, PDF has no quadratic curve operator.
                            var p0 = quadratic.StartPoint;
                            var cp = quadratic.ControlPoint;
                            var p3 = quadratic.EndPoint;
                            var c1 = new PdfPoint(p0.X + 2.0 / 3 * (cp.X - p0.X), p0.Y + 2.0 / 3 * (cp.Y - p0.Y));
                            var c2 = new PdfPoint(p3.X + 2.0 / 3 * (cp.X - p3.X), p3.Y + 2.0 / 3 * (cp.Y - p3.Y));
                            sb.Append($"{P(c1)} {P(c2)} {P(p3)} c\n");
                            break;
                        }
                        case PdfSubpath.CubicBezierCurve cubic:
                            sb.Append($"{P(cubic.FirstControlPoint)} {P(cubic.SecondControlPoint)} {P(cubic.EndPoint)} c\n");
                            break;
                        case PdfSubpath.Close:
                            sb.Append("h\n");
                            break;
                    }
                }
            }

            sb.Append('f');

            return $"{N(width)} 0 {N(minX)} {N(minY)} {N(maxX)} {N(maxY)} d1\n{sb}";
        }

        private static string N(int value) => value.ToString(CultureInfo.InvariantCulture);

        private static int Round(double value) => (int)Math.Round(value, MidpointRounding.AwayFromZero);

        private static string Ref(int objectNumber) => $"{objectNumber} 0 R";

        private static string Stream(string content) =>
            $"<< /Length {Encoding.ASCII.GetByteCount(content)} >>\nstream\n{content}\nendstream";

        private sealed class ObjectWriter
        {
            private readonly List<string?> objects = new List<string?>();

            public int Reserve()
            {
                objects.Add(null);
                return objects.Count;
            }

            public int Add(string content)
            {
                objects.Add(content);
                return objects.Count;
            }

            public void Set(int objectNumber, string content) => objects[objectNumber - 1] = content;

            public byte[] Build(int catalog)
            {
                var sb = new StringBuilder("%PDF-1.7\n");
                var offsets = new int[objects.Count];
                for (var i = 0; i < objects.Count; i++)
                {
                    offsets[i] = sb.Length;
                    sb.Append($"{i + 1} 0 obj\n{objects[i]}\nendobj\n");
                }

                var xref = sb.Length;
                sb.Append($"xref\n0 {objects.Count + 1}\n0000000000 65535 f \n");
                foreach (var offset in offsets)
                {
                    sb.Append($"{offset:D10} 00000 n \n");
                }

                sb.Append($"trailer\n<< /Size {objects.Count + 1} /Root {Ref(catalog)} >>\nstartxref\n{xref}\n%%EOF\n");

                return Encoding.ASCII.GetBytes(sb.ToString());
            }
        }
    }
}
