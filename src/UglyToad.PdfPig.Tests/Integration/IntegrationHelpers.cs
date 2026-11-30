namespace UglyToad.PdfPig.Tests.Integration
{
    using System.Globalization;
    using System.Text;

    internal static class IntegrationHelpers
    {
        public static string GetDocumentPath(string name, bool isPdf = true)
        {
            var documentFolder = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "..", "..", "Integration", "Documents"));

            if (!name.EndsWith(".pdf") && isPdf)
            {
                name += ".pdf";
            }

            return Path.Combine(documentFolder, name);
        }

        public static string GetSpecificTestDocumentPath(string name, bool isPdf = true)
        {
            var documentFolder = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "..", "..", "Integration", "SpecificTestDocuments"));

            if (!name.EndsWith(".pdf") && isPdf)
            {
                name += ".pdf";
            }

            return Path.Combine(documentFolder, name);
        }

        /// <summary>
        /// Writes objects[i] as object i + 1, with object 1 as the catalog.
        /// </summary>
        public static byte[] BuildPdf(params string[] objects)
        {
            using var ms = new MemoryStream();
            var offsets = new long[objects.Length + 1];

            void Write(string s)
            {
                var bytes = Encoding.ASCII.GetBytes(s);
                ms.Write(bytes, 0, bytes.Length);
            }

            Write("%PDF-1.7\n");

            for (var i = 0; i < objects.Length; i++)
            {
                offsets[i + 1] = ms.Position;
                Write($"{(i + 1).ToString(CultureInfo.InvariantCulture)} 0 obj\n{objects[i]}\nendobj\n");
            }

            var xref = ms.Position;
            Write($"xref\n0 {(objects.Length + 1).ToString(CultureInfo.InvariantCulture)}\n");
            Write("0000000000 65535 f \n");
            for (var i = 1; i <= objects.Length; i++)
            {
                Write($"{offsets[i].ToString("D10", CultureInfo.InvariantCulture)} 00000 n \n");
            }

            Write($"trailer\n<< /Size {(objects.Length + 1).ToString(CultureInfo.InvariantCulture)} /Root 1 0 R >>\nstartxref\n");
            Write(xref.ToString(CultureInfo.InvariantCulture));
            Write("\n%%EOF\n");

            return ms.ToArray();
        }
    }
}
