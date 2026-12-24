namespace UglyToad.PdfPig.Tests.Integration
{
    using System.Globalization;
    using System.Text;
    using static IntegrationHelpers;
    using UglyToad.PdfPig.AcroForms;
    using UglyToad.PdfPig.AcroForms.Fields;
    using UglyToad.PdfPig.Content;
    using UglyToad.PdfPig.Tokens;

    /// <summary>
    /// Form field trees, marked-content sequences, image dictionaries and Type 4 functions that nest deeply or refer back to
    /// themselves.
    /// </summary>
    public class NestedStructureTests
    {
        [Fact]
        public void FieldListedAsItsOwnKid()
        {
            var pdf = BuildPdf(
                "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [4 0 R] >> >>",
                "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
                "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] >>",
                "<< /FT /Tx /T (a) /Parent 4 0 R /Kids [4 0 R] >>");

            using var document = PdfDocument.Open(pdf);

            Assert.True(document.TryGetForm(out var form));
            Assert.Single(form.Fields);
        }

        [Fact]
        public void TwoFieldsListingEachOtherAsKids()
        {
            var pdf = BuildPdf(
                "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [4 0 R] >> >>",
                "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
                "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] >>",
                "<< /T (a) /Parent 5 0 R /Kids [5 0 R] >>",
                "<< /FT /Tx /T (b) /Parent 4 0 R /Kids [4 0 R] >>");

            using var document = PdfDocument.Open(pdf);

            Assert.True(document.TryGetForm(out var form));
            Assert.Single(form.GetFields());
        }

        [Fact]
        public void FieldKidListedTwiceAtEveryLevel()
        {
            // Field i lists field i + 1 twice; read as written, the tree has 2^24 copies of the last field.
            const int levels = 24;
            var objects = new List<string>
            {
                "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [4 0 R] >> >>",
                "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
                "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] >>",
            };

            for (var i = 0; i < levels; i++)
            {
                var number = 4 + i;
                var parent = i == 0 ? string.Empty : $"/Parent {number - 1} 0 R ";
                objects.Add($"<< /T (f{i}) {parent}/Kids [{number + 1} 0 R {number + 1} 0 R] >>");
            }

            objects.Add($"<< /FT /Tx /T (last) /Parent {3 + levels} 0 R >>");

            using var document = PdfDocument.Open(BuildPdf(objects.ToArray()));

            Assert.True(document.TryGetForm(out var form));
            Assert.Single(form.GetFields());
        }

        [Fact]
        public void DeeplyNestedFields()
        {
            const int levels = 10_000;
            var objects = new List<string>
            {
                "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [4 0 R] >> >>",
                "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
                "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] >>",
            };

            for (var i = 0; i < levels; i++)
            {
                var number = 4 + i;
                var parent = i == 0 ? string.Empty : $"/Parent {number - 1} 0 R ";
                objects.Add($"<< /T (f{i}) {parent}/Kids [{number + 1} 0 R] >>");
            }

            objects.Add($"<< /FT /Tx /T (last) /Parent {3 + levels} 0 R >>");

            using var document = PdfDocument.Open(BuildPdf(objects.ToArray()));

            Assert.True(document.TryGetForm(out var form));
            Assert.Single(form.Fields);

            // The text field is nested past the depth that is read.
            Assert.Empty(form.GetFields());
        }

        [Fact]
        public void KidAlsoListedInFieldsBeforeItsParentStaysUnderItsParent()
        {
            var pdf = BuildPdf(
                "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [5 0 R 4 0 R] >> >>",
                "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
                "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] >>",
                "<< /T (parent) /Kids [5 0 R] >>",
                "<< /FT /Tx /T (kid) /Parent 4 0 R >>");

            using var document = PdfDocument.Open(pdf);

            Assert.True(document.TryGetForm(out var form));

            var root = Assert.IsType<AcroNonTerminalField>(Assert.Single(form.Fields));
            Assert.Equal("parent", root.Information.PartialName);

            var kid = Assert.Single(root.Children);
            Assert.Equal("kid", kid.Information.PartialName);
            Assert.Equal(AcroFieldType.Text, kid.FieldType);
        }

        [Fact]
        public void FieldsSharingAKidsArrayKeepTheKidsUnderTheFirst()
        {
            var pdf = BuildPdf(
                "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [5 0 R 6 0 R] >> >>",
                "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
                "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] >>",
                "[7 0 R 8 0 R]",
                "<< /T (a) /Kids 4 0 R >>",
                "<< /T (b) /Kids 4 0 R >>",
                "<< /FT /Tx /T (x) /Parent 5 0 R >>",
                "<< /FT /Tx /T (y) /Parent 5 0 R >>");

            using var document = PdfDocument.Open(pdf);

            Assert.True(document.TryGetForm(out var form));
            Assert.Equal(2, form.Fields.Count);

            var a = Assert.IsType<AcroNonTerminalField>(form.Fields.Single(f => f.Information.PartialName == "a"));
            Assert.Equal(["x", "y"], a.Children.Select(c => c.Information.PartialName));

            var b = Assert.IsType<AcroNonTerminalField>(form.Fields.Single(f => f.Information.PartialName == "b"));
            Assert.Empty(b.Children);
        }

        [Fact]
        public void ManyFieldsSharingOneKidsArray()
        {
            // Each field lists every field as a kid, through one array that is also the /Fields array.
            const int count = 4_000;
            var objects = new List<string>
            {
                "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields 4 0 R >> >>",
                "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
                "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] >>",
                "[" + string.Join(" ", Enumerable.Range(5, count).Select(i => $"{i} 0 R")) + "]"
            };

            for (var i = 0; i < count; i++)
            {
                objects.Add($"<< /FT /Tx /T (f{i}) /Kids 4 0 R >>");
            }

            using var document = PdfDocument.Open(BuildPdf(objects.ToArray()));

#if NET
            var allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
#endif
            Assert.True(document.TryGetForm(out var form));
#if NET
            // Reading the array again for each field allocates more than a gigabyte.
            Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - allocatedBefore, 0L, 64L * 1024 * 1024);
#endif
            Assert.Equal(count, form.Fields.Count);
        }

        [Fact]
        public void ManyFieldsReachingOneKidsArrayThroughReferencesOfTheirOwn()
        {
            // Field i lists object count + 5 + i as its kids, which refers to the shared array.
            const int count = 4_000;
            var objects = new List<string>
            {
                "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields 4 0 R >> >>",
                "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
                "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] >>",
                "[" + string.Join(" ", Enumerable.Range(5, count).Select(i => $"{i} 0 R")) + "]"
            };

            for (var i = 0; i < count; i++)
            {
                objects.Add($"<< /FT /Tx /T (f{i}) /Kids {count + 5 + i} 0 R >>");
            }

            for (var i = 0; i < count; i++)
            {
                objects.Add("4 0 R");
            }

            using var document = PdfDocument.Open(BuildPdf(objects.ToArray()));

#if NET
            var allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
#endif
            Assert.True(document.TryGetForm(out var form));
#if NET
            Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - allocatedBefore, 0L, 64L * 1024 * 1024);
#endif
            Assert.Equal(count, form.Fields.Count);
        }

        [Fact]
        public void KidsArraySharedAtTheDepthLimitStayUnderAShallowerField()
        {
            // Fields c0 to c63 nest 64 deep and c63 shares its kids array with the root field r.
            const int levels = 64;
            var objects = new List<string>
            {
                $"<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [5 0 R {5 + levels} 0 R] >> >>",
                "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
                "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] >>",
                $"[{6 + levels} 0 R]"
            };

            for (var i = 0; i < levels; i++)
            {
                var number = 5 + i;
                var parent = i == 0 ? string.Empty : $"/Parent {number - 1} 0 R ";
                var kids = i == levels - 1 ? "4 0 R" : $"[{number + 1} 0 R]";
                objects.Add($"<< /T (c{i}) {parent}/Kids {kids} >>");
            }

            objects.Add("<< /T (r) /Kids 4 0 R >>");
            objects.Add($"<< /FT /Tx /T (x) /Parent {5 + levels} 0 R >>");

            using var document = PdfDocument.Open(BuildPdf(objects.ToArray()));

            Assert.True(document.TryGetForm(out var form));

            var r = Assert.IsType<AcroNonTerminalField>(form.Fields.Single(f => f.Information.PartialName == "r"));
            Assert.Equal("x", Assert.Single(r.Children).Information.PartialName);
        }

        [Fact]
        public void KidsArrayAlsoListedInFieldsDoesNotHideTheField()
        {
            // The /Fields entry 4 0 R is the kids array of x, an array with one field, k.
            var pdf = BuildPdf(
                "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [5 0 R 4 0 R] >> >>",
                "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
                "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] >>",
                "[6 0 R]",
                "<< /T (x) /Kids 4 0 R >>",
                "<< /FT /Tx /T (k) >>");

            using var document = PdfDocument.Open(pdf);

            Assert.True(document.TryGetForm(out var form));
            Assert.Equal(["k", "x"], form.Fields.Select(f => f.Information.PartialName).OrderBy(n => n));
        }

        [Fact]
        public void KidSharingTheKidsArrayOfItsParent()
        {
            // a is a kid of p and has p's kids array as its own, so b, whose parent is p, stays under p.
            var pdf = BuildPdf(
                "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [5 0 R] >> >>",
                "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
                "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] >>",
                "[6 0 R 7 0 R]",
                "<< /T (p) /Kids 4 0 R >>",
                "<< /T (a) /Parent 5 0 R /Kids 4 0 R >>",
                "<< /FT /Tx /T (b) /Parent 5 0 R >>");

            using var document = PdfDocument.Open(pdf);

            Assert.True(document.TryGetForm(out var form));

            var p = Assert.IsType<AcroNonTerminalField>(Assert.Single(form.Fields));
            Assert.Equal(["a", "b"], p.Children.Select(c => c.Information.PartialName));
            Assert.Empty(Assert.IsType<AcroNonTerminalField>(p.Children[0]).Children);
        }

        [Fact]
        public void DeeplyNestedMarkedContent()
        {
            // An optional content group at the bottom of 400,000 nested marked-content sequences.
            const int depth = 400_000;
            var content = new StringBuilder();
            for (var i = 0; i < depth; i++)
            {
                content.Append("/P BMC\n");
            }

            content.Append("/OC << /Type /OCG /Name (Layer) >> BDC\nEMC\n");

            for (var i = 0; i < depth; i++)
            {
                content.Append("EMC\n");
            }

            var pdf = BuildPdf(
                "<< /Type /Catalog /Pages 2 0 R >>",
                "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
                "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /Contents 4 0 R >>",
                Stream(content.ToString()));

            using var document = PdfDocument.Open(pdf);

            var optionalContents = document.GetPage(1).GetOptionalContents();

            Assert.Single(optionalContents["Layer"]);
        }

        [Fact]
        public void ImageWithDeeplyNestedReferences()
        {
            using var document = PdfDocument.Open(BuildImageWithReferenceChain(100_000));

            var (arrays, end) = ReadMatteChain(Assert.Single(document.GetPage(1).GetImages()));

            // Resolving stops at the maximum stack depth and leaves the rest of the chain unresolved.
            Assert.InRange(arrays, 100, 256);
            Assert.IsType<IndirectReferenceToken>(end);

            // Reading the image again resolves as deep, so the depth used before was given back.
            Assert.Equal(arrays, ReadMatteChain(Assert.Single(document.GetPage(1).GetImages())).Arrays);
        }

        [Fact]
        public void ImageWithNestedReferencesIsResolved()
        {
            using var document = PdfDocument.Open(BuildImageWithReferenceChain(100));

            var (arrays, end) = ReadMatteChain(Assert.Single(document.GetPage(1).GetImages()));

            Assert.Equal(100, arrays);
            Assert.Equal(0, Assert.IsType<NumericToken>(end).Int);
        }

        [Fact]
        public void ImageWithNestedReferencesIsResolvedUpToMaxStackDepth()
        {
            var pdf = BuildImageWithReferenceChain(300);

            using (var document = PdfDocument.Open(pdf))
            {
                Assert.IsType<IndirectReferenceToken>(ReadMatteChain(Assert.Single(document.GetPage(1).GetImages())).End);
            }

            using (var document = PdfDocument.Open(pdf, new ParsingOptions { MaxStackDepth = 1_000 }))
            {
                var (arrays, end) = ReadMatteChain(Assert.Single(document.GetPage(1).GetImages()));

                Assert.Equal(300, arrays);
                Assert.IsType<NumericToken>(end);
            }
        }

        /// <summary>
        /// A page with one image whose /Matte starts a chain of arrays, each referring to the next one.
        /// </summary>
        private static byte[] BuildImageWithReferenceChain(int length)
        {
            var objects = new List<string>
            {
                "<< /Type /Catalog /Pages 2 0 R >>",
                "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
                "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /Resources << /XObject << /Im0 5 0 R >> >> /Contents 4 0 R >>",
                Stream("q 100 0 0 100 0 0 cm /Im0 Do Q"),
                "<< /Type /XObject /Subtype /Image /Width 1 /Height 1 /ColorSpace /DeviceGray /BitsPerComponent 8 /Matte 6 0 R /Length 1 >>\nstream\n0\nendstream",
            };

            for (var i = 0; i < length - 1; i++)
            {
                objects.Add($"[{7 + i} 0 R]");
            }

            objects.Add("[0]");

            return BuildPdf(objects.ToArray());
        }

        /// <summary>
        /// Follows the resolved /Matte of the image and returns how many arrays it passes and the token it ends with.
        /// </summary>
        private static (int Arrays, IToken End) ReadMatteChain(IPdfImage image)
        {
            var token = image.ImageDictionary.Data[NameToken.Matte.Data];
            var arrays = 0;
            while (token is ArrayToken array)
            {
                arrays++;
                token = Assert.Single(array.Data);
            }

            return (arrays, token);
        }

        [Fact]
        public void ImageWhoseMaskIsItself()
        {
            using var document = PdfDocument.Open(BuildImageWithMasks("q 10 0 0 10 0 0 cm /Im0 Do Q", 1, " /Mask 5 0 R"));

            AssertMaskIsRead(Assert.Single(document.GetPage(1).GetImages()));
        }

        [Fact]
        public void ImageInMarkedContentWhoseMaskIsItself()
        {
            // An image drawn inside marked content is read, with its mask, while the page is read.
            using var document = PdfDocument.Open(BuildImageWithMasks("/Figure << /MCID 0 >> BDC q 10 0 0 10 0 0 cm /Im0 Do Q EMC", 1, " /Mask 5 0 R"));

            AssertMaskIsRead(Assert.Single(Assert.Single(document.GetPage(1).GetMarkedContents()).Images));
        }

        [Fact]
        public void ImageWithALongChainOfMasks()
        {
            using var document = PdfDocument.Open(BuildImageWithMasks("q 10 0 0 10 0 0 cm /Im0 Do Q", 2_000, string.Empty));

            AssertMaskIsRead(Assert.Single(document.GetPage(1).GetImages()));
        }

        /// <summary>
        /// A page that draws image 5 with <paramref name="content"/>. Image 5 and the images after it are
        /// <paramref name="count"/> image masks, each the /Mask of the one before; the last one ends with <paramref name="lastMask"/>.
        /// </summary>
        private static byte[] BuildImageWithMasks(string content, int count, string lastMask)
        {
            var objects = new List<string>
            {
                "<< /Type /Catalog /Pages 2 0 R >>",
                "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
                "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /Resources << /XObject << /Im0 5 0 R >> >> /Contents 4 0 R >>",
                Stream(content),
            };

            for (var i = 0; i < count; i++)
            {
                var mask = i < count - 1 ? $" /Mask {6 + i} 0 R" : lastMask;
                objects.Add($"<< /Type /XObject /Subtype /Image /Width 1 /Height 1 /ImageMask true{mask} /Length 1 >>\nstream\n0\nendstream");
            }

            return BuildPdf(objects.ToArray());
        }

        /// <summary>
        /// The mask of the image is read, but not the mask of the mask.
        /// </summary>
        private static void AssertMaskIsRead(IPdfImage image)
        {
            var mask = Assert.IsAssignableFrom<IPdfImage>(image.MaskImage);
            Assert.True(mask.IsImageMask);
            Assert.Null(mask.MaskImage);
        }

        [Fact]
        public void Type4TintTransformThatCallsItselfTooOften()
        {
            // The procedure counts a depth down and calls itself twice per level: 2^18 - 1 calls, more steps than allowed.
            const string body = "dup 0 gt { 1 sub 1 index 1 index true 2 index if pop pop 1 index 1 index true 2 index if pop pop } if";
            const string program = "{ { " + body + " } 17 1 index 1 index true 2 index if pop pop pop pop }";

            var pdf = BuildPdf(
                "<< /Type /Catalog /Pages 2 0 R >>",
                "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
                "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /Resources << /ColorSpace << /CS0 6 0 R >> >> /Contents 4 0 R >>",
                Stream("/CS0 cs 0 0 10 10 re f"),
                $"<< /FunctionType 4 /Domain [0 1] /Range [0 1] /Length {program.Length} >>\nstream\n{program}\nendstream",
                "[/Separation /Spot /DeviceGray 5 0 R]");

            using var document = PdfDocument.Open(pdf);
            var path = Assert.Single(document.GetPage(1).Paths);

            Assert.Null(path.FillColor);
        }

        private static string Stream(string content)
        {
            return $"<< /Length {Encoding.ASCII.GetByteCount(content).ToString(CultureInfo.InvariantCulture)} >>\nstream\n{content}\nendstream";
        }
    }
}
