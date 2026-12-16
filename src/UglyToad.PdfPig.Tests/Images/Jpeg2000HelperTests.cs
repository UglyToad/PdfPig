namespace UglyToad.PdfPig.Tests.Images
{
    using PdfPig.Images;
    using System;
    using System.Buffers.Binary;
    using UglyToad.PdfPig.Graphics.Colors;
    using UglyToad.PdfPig.Tests.Integration;

    public class Jpeg2000HelperTests
    {
        private static readonly ParsingOptions ParsingOptions = new();

        private static readonly Lazy<string> DocumentFolder = new Lazy<string>(() => Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "..", "..", "Images", "Files", "Jpx")));

        public static IEnumerable<object[]> GetAllJp2Files
        {
            get
            {
                return Directory.GetFiles(DocumentFolder.Value, "*.jp2").Select(x => new object[] { Path.GetFileName(x) });
            }
        }

        [Theory]
        [MemberData(nameof(GetAllJp2Files))]
        public void GetJp2BitsPerComponent_ReturnsCorrectBitsPerComponent_WhenValidInput(string path)
        {
            byte[] image = File.ReadAllBytes(Path.Combine(DocumentFolder.Value, path));
            Assert.Equal(8, Jpeg2000Helper.GetBitsPerComponent(image));
        }

        [Fact]
        public void GetJp2BitsPerComponent_ThrowsException_WhenInputIsTooShort()
        {
            Assert.Throws<InvalidOperationException>(() => Jpeg2000Helper.GetBitsPerComponent(new byte[11]));
        }
        
        [Fact]
        public void GetJp2BitsPerComponent_ThrowsException_WhenSignatureBoxIsInvalid()
        {
            Assert.Throws<InvalidOperationException>(() => Jpeg2000Helper.GetBitsPerComponent(new byte[12]));
        }

        [Theory]
        [InlineData(0xFFFFFFF0u)] // -16 as an int, back to the box before it
        [InlineData(0x80000000u)]
        [InlineData(0x7FFFFFF8u)] // past int.MaxValue when added to the offset
        [InlineData(0x00000100u)]
        public void GetJp2BitsPerComponent_ThrowsException_WhenABoxEndsPastTheData(uint boxLength)
        {
            Assert.Throws<InvalidOperationException>(() => Jpeg2000Helper.GetBitsPerComponent(GetJp2WithBoxLength(boxLength)));
        }

        [Theory]
        [MemberData(nameof(GetAllJp2Files))]
        public void GetJp2NumberOfComponents_ReturnsDeviceComponentCount_WhenValidInput(string path)
        {
            byte[] image = File.ReadAllBytes(Path.Combine(DocumentFolder.Value, path));
            ushort components = Jpeg2000Helper.GetNumberOfComponents(image);
            Assert.Contains(components, new ushort[] { 1, 3, 4 });
        }

        [Fact]
        public void GetJp2NumberOfComponents_ThrowsException_WhenInputIsTooShort()
        {
            Assert.Throws<InvalidOperationException>(() => Jpeg2000Helper.GetNumberOfComponents(new byte[11]));
        }

        [Theory]
        [MemberData(nameof(GetAllJp2Files))]
        public void GetJpxColorSpaceDetails_ReturnsDeviceRgb_ForEnumeratedSrgbJp2(string path)
        {
            byte[] image = File.ReadAllBytes(Path.Combine(DocumentFolder.Value, path));
            var colorSpace = Jpeg2000Helper.GetJpxColorSpaceDetails(image, ParsingOptions);
            // The JP2 test files all declare enumerated colour space 16 (sRGB) with three components,
            // which maps to DeviceRGB.
            Assert.IsType<DeviceRgbColorSpaceDetails>(colorSpace);
        }

        [Fact]
        public void GetJpxColorSpaceDetails_ReturnsDeviceColorSpace_ForRawJ2KCodestream()
        {
            // A raw J2K codestream (no JP2 boxes) carries no colour space box, so the colour space is
            // inferred from the channel count (three channels here -> DeviceRGB).
            string path = IntegrationHelpers.GetSpecificTestDocumentPath("GHOSTSCRIPT-688999-2.pdf");

            using (var document = PdfDocument.Open(path))
            {
                var page1 = document.GetPage(1);
                var jpxImage = page1.GetImages().Single();

                Assert.IsType<DeviceRgbColorSpaceDetails>(Jpeg2000Helper.GetJpxColorSpaceDetails(jpxImage.RawMemory, ParsingOptions));
            }
        }

        [Fact]
        public void GetJpxColorSpaceDetails_ThrowsException_WhenInputIsTooShort()
        {
            Assert.Throws<InvalidOperationException>(() => Jpeg2000Helper.GetJpxColorSpaceDetails(new byte[11], ParsingOptions));
        }

        [Fact]
        public void GetJpxColorSpaceDetails_ThrowsException_WhenABoxEndsPastTheData()
        {
            var image = GetJp2WithBoxLength(0xFFFFFFF0u);
            Assert.Throws<InvalidOperationException>(() => Jpeg2000Helper.GetJpxColorSpaceDetails(image, ParsingOptions));
        }

        [Fact]
        public void GetJp2BitsPerComponentJ2K()
        {
            string path = IntegrationHelpers.GetSpecificTestDocumentPath("GHOSTSCRIPT-688999-2.pdf");

            using (var document = PdfDocument.Open(path))
            {
                var page1 = document.GetPage(1);
                var jpxImage = page1.GetImages().Single();

                var bpc = Jpeg2000Helper.GetBitsPerComponent(jpxImage.RawBytes);

                Assert.Equal(8, bpc);
            }
        }

        /// <summary>
        /// The JP2 signature box, a 'free' box of 16 bytes and a 'free' box with the given length, without a codestream box.
        /// </summary>
        private static byte[] GetJp2WithBoxLength(uint boxLength)
        {
            byte[] bytes =
            [
                0, 0, 0, 12, (byte)'j', (byte)'P', (byte)' ', (byte)' ', 0x0D, 0x0A, 0x87, 0x0A,
                0, 0, 0, 16, (byte)'f', (byte)'r', (byte)'e', (byte)'e', 0, 0, 0, 0, 0, 0, 0, 0,
                0, 0, 0, 0, (byte)'f', (byte)'r', (byte)'e', (byte)'e'
            ];

            BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(28), boxLength);
            return bytes;
        }
    }
}
