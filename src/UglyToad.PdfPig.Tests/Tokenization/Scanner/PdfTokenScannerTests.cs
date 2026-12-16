namespace UglyToad.PdfPig.Tests.Tokenization.Scanner
{
    using System.Text;
    using System.Text.RegularExpressions;
    using PdfPig.Core;
    using PdfPig.Encryption;
    using PdfPig.Filters;
    using PdfPig.Parser.FileStructure;
    using PdfPig.Tokenization.Scanner;
    using PdfPig.Tokens;

    public class PdfTokenScannerTests
    {
        [Theory]
        [InlineData("12 7 R", false)]
        [InlineData("12 7 R", true)]
        [InlineData("12 % object\n7 % generation\nR % trailing\n", false)]
        public void ReadsIndirectReferenceInObjectStream(string value, bool last)
        {
            using var scanner = GetObjectStreamScanner(last ? new[] { "42", value } : new[] { value, "42" });
            var token = scanner.Get(new IndirectReference(last ? 21 : 20, 0));
            Assert.Equal(new IndirectReference(12, 7), Assert.IsType<IndirectReferenceToken>(token.Data).Data);
            Assert.Equal(42, Assert.IsType<NumericToken>(scanner.Get(new IndirectReference(last ? 20 : 21, 0)).Data).Int);
        }

        [Fact]
        public void DoesNotJoinAdjacentObjectStreamMembersIntoReference()
        {
            using var scanner = GetObjectStreamScanner("12", "0", "R");
            Assert.Equal(12, Assert.IsType<NumericToken>(scanner.Get(new IndirectReference(20, 0)).Data).Int);
            Assert.Equal(0, Assert.IsType<NumericToken>(scanner.Get(new IndirectReference(21, 0)).Data).Int);
        }

        [Theory]
        [InlineData("12 0")]
        [InlineData("12 0 R 42")]
        [InlineData("12.5 0 R")]
        [InlineData("12 -1 R")]
        [InlineData("12 65536 R")]
        public void DoesNotInventReferenceFromMalformedObjectStreamMember(string value)
        {
            using var scanner = GetObjectStreamScanner(value);
            Assert.IsType<NumericToken>(scanner.Get(new IndirectReference(20, 0)).Data);
        }

        private static PdfTokenScanner GetObjectStreamScanner(params string[] values)
        {
            var header = new StringBuilder();
            var body = new StringBuilder();
            for (var i = 0; i < values.Length; i++)
            {
                header.Append($"{20 + i} {body.Length} ");
                body.Append(values[i]).Append(' ');
            }
            var data = header.ToString() + body;
            var file = $"10 0 obj\n<< /Type /ObjStm /N {values.Length} /First {header.Length} /Length {data.Length} >>\nstream\n{data}\nendstream\nendobj\n";
            var input = StringBytesTestConverter.Convert(file, false);
            var offsets = new Dictionary<IndirectReference, XrefLocation>
            {
                [new IndirectReference(10, 0)] = XrefLocation.File(0)
            };
            for (var i = 0; i < values.Length; i++) offsets[new IndirectReference(20 + i, 0)] = XrefLocation.Stream(10, i);
            return new PdfTokenScanner(input.Bytes, new ObjectLocationProvider(offsets, null, input.Bytes),
                new TestFilterProvider(), NoOpEncryptionHandler.Instance, new FileHeaderOffset(0),
                ParsingOptions.LenientParsingOff, new StackDepthGuard(256));
        }

        [Fact]
        public void ReadsSimpleObject()
        {
            var s = @"294 0 obj
/WDKAAR+CMBX12 
endobj".Replace("\r\n", "\n").Replace("\n", "\r\n");

            var pdfScanner = GetScanner(s); 

            pdfScanner.MoveNext();

            var objectToken = Assert.IsType<ObjectToken>(pdfScanner.CurrentToken);

            var name = Assert.IsType<NameToken>(objectToken.Data);

            Assert.Equal(294, objectToken.Number.ObjectNumber);
            Assert.Equal(0, objectToken.Number.Generation);

            Assert.Equal("WDKAAR+CMBX12", name.Data);

            Assert.StartsWith("294 0 obj", s.Substring((int)objectToken.Position.Value1));
        }

        [Fact]
        public void ReadsIndirectReferenceInObject()
        {
            var s = @"
15 0 obj
12 7 R
endobj".Replace("\r\n", "\n").Replace("\n", "\r\n");

            var scanner = GetScanner(s);

            var token = ReadToEnd(scanner)[0];

            var reference = Assert.IsType<IndirectReferenceToken>(token.Data);

            Assert.Equal(new IndirectReference(12, 7), reference.Data);
        }

        [Fact]
        public void ReadsObjectWithUndefinedIndirectReference()
        {
            var s = @"
5 0 obj
<<
/XObject <<
/Pic1 7 0 R
>>
/ProcSet [/PDF /Text /ImageC ]
/Font <<
/F0 8 0 R
/F1 9 0 R
/F2 10 0 R
/F3 0 0 R
>>
>>
endobj".Replace("\r\n", "\n").Replace("\n", "\r\n");

            var scanner = GetScanner(s);

            ReadToEnd(scanner);

            var token = scanner.Get(new IndirectReference(5, 0));
            Assert.NotNull(token);

            token = scanner.Get(new IndirectReference(0, 0));
            Assert.Null(token);
        }

        [Fact]
        public void ReadsNumericObjectWithComment()
        {
            var s = @"%PDF-1.2

% I commented here too, tee hee
10383384 2 obj
%and here, I just love comments

45

endobj

%%EOF".Replace("\r\n", "\n").Replace("\n", "\r\n");

            var pdfScanner = GetScanner(s);

            pdfScanner.MoveNext();

            var obj = Assert.IsType<ObjectToken>(pdfScanner.CurrentToken);

            var num = Assert.IsType<NumericToken>(obj.Data);

            Assert.Equal(45, num.Int);

            Assert.Equal(10383384, obj.Number.ObjectNumber);
            Assert.Equal(2, obj.Number.Generation);

            Assert.StartsWith("10383384 2 obj", s.Substring((int)obj.Position.Value1));

            Assert.False(pdfScanner.MoveNext());
        }

        [Fact]
        public void ReadsArrayObject()
        {
            var s = @"
endobj

295 0 obj
[ 
676 938 875 787 750 880 813 875 813 875 813 656 625 625 938 938 313 
344 563 563 563 563 563 850 500 574 813 875 563 1019 1144 875 313
]
endobj".Replace("\r\n", "\n").Replace("\n", "\r\n");

            var pdfScanner = GetScanner(s);

            pdfScanner.MoveNext();

            var obj = Assert.IsType<ObjectToken>(pdfScanner.CurrentToken);

            var array = Assert.IsType<ArrayToken>(obj.Data);

            Assert.Equal(676, ((NumericToken)array.Data[0]).Int);

            Assert.Equal(33, array.Data.Count);

            Assert.Equal(295, obj.Number.ObjectNumber);
            Assert.Equal(0, obj.Number.Generation);

            Assert.StartsWith("295 0 obj", s.Substring((int)obj.Position.Value1));

            Assert.False(pdfScanner.MoveNext());
        }

        [Fact]
        public void ReadsDictionaryObjectThenNameThenDictionary()
        {
            var s = @"

274 0 obj
<< 
/Type /Pages 
/Count 2 
/Parent 275 0 R 
/Kids [ 121 0 R 125 0 R ] 
>> 
endobj

%Other parts...

310 0 obj
/WPXNWT+CMR9 
endobj 311 0 obj
<< 
/Type /Font 
/Subtype /Type1 
/FirstChar 0 
/LastChar 127 
/Widths 313 0 R 
/BaseFont 310 0 R /FontDescriptor 312 0 R 
>> 
endobj".Replace("\r\n", "\n").Replace("\n", "\r\n");

            var scanner = GetScanner(s);

            var tokens = ReadToEnd(scanner);
            
            var dictionary = Assert.IsType<DictionaryToken>(tokens[0].Data);

            Assert.Equal(4, dictionary.Data.Count);
            Assert.Equal(274, tokens[0].Number.ObjectNumber);
            Assert.StartsWith("274 0 obj", s.Substring((int)tokens[0].Position.Value1));

            var nameObject = Assert.IsType<NameToken>(tokens[1].Data);

            Assert.Equal("WPXNWT+CMR9", nameObject.Data);
            Assert.Equal(310, tokens[1].Number.ObjectNumber);
            Assert.StartsWith("310 0 obj", s.Substring((int)tokens[1].Position.Value1));

            dictionary = Assert.IsType<DictionaryToken>(tokens[2].Data);

            Assert.Equal(7, dictionary.Data.Count);
            Assert.Equal(311, tokens[2].Number.ObjectNumber);
            Assert.StartsWith("311 0 obj", s.Substring((int)tokens[2].Position.Value1));
        }

        [Fact]
        public void ReadsStringObject()
        {
            var s = @"

58949797283757 0 obj    (An object begins with obj and ends with endobj...) endobj
".Replace("\r\n", "\n").Replace("\n", "\r\n");

            var scanner = GetScanner(s);

            var token = ReadToEnd(scanner)[0];

            Assert.Equal(58949797283757L, token.Number.ObjectNumber);
            Assert.Equal("An object begins with obj and ends with endobj...", Assert.IsType<StringToken>(token.Data).Data);

            Assert.StartsWith("58949797283757 0 obj", s.Substring((int)token.Position.Value1));
        }

        [Fact]
        public void ReadsStreamObject()
        {
            var s = @"
352 0 obj
<< /S 1273 /Filter /FlateDecode /Length 353 0 R >> 
stream
H‰œUkLSgþÚh¹IÝÅlK(%[ÈÅ©+ƒåê©ŠèæÇtnZ)Z¹¨Oå~9ŠÊµo”[éiK)÷B¹´
É² ©¸˜ n±º×dKöcÏ÷ãœç{ßï}¾÷ÍÉs   Ô;€
À»—ÀF`ÇF@ƒ4˜ï	@¥T¨³fY: žwÌµ;’’Îq®]cƒÿdp¨ÛI3F#G©#œ)TÇqW£NÚÑ¬gOKbü‡µ#á¡£Þaîtƒƒ›ß–
¾“S>}µuÕõ5M±¢ª†»øÞû•q÷îÜ~¬PòžÞ~•¬ëÉƒGÅ-Ñ­ím·°gêêb,/,£P§õ^v¾ãÁô¿¿ŠTE]²±{šuwÔ`LG³DªìTÈ
A¡¬àð‰É©ˆ°‘¼›‚%¥×s³®í»š}%§X{{tøNåÝž¶ö¢ÖÞ¾–~´¼¬°À“Éððr¥8»P£ØêÁi½®Û(éhŽ‘ú;x#dÃÄ$m
+)
)†…±n
9ùyŽA·n\ï»t!=3£½¡:®­µåâ¹Ô³ø¼ËiûSÎsë;•Dt—ö$WÉ4U‘¢ºÚšñá1íÐèÔó‚svõ(/(+D²#mZÏ6êüÝ7x‡—†”‡E„²‚|ê«êªDµ5q°šR¦RÈ£n¾[è~“}ýƒÝ½Sêž¦'æQŽzÝ‚mæ
óF+Õ%ù‡ƒß9SË†ŒÓãšH¶~L-#T]êîÁ©ÎkbjÒp½¸$¤´(4<,""øfvÎ•< VÐ«#4'2l'Ð1ñðn?sìûãI'OŸøñçŸN5(äÊ'âÎÑ¾ÞþíðƒQmu}]Õ£‡c›©.Œòµ9zz0Ñ²‚B¢«#š-3ªà<cš¥’¡È¨qµ¦{pìÛ„Ã‡ŽŠ/íO»|áIclSCuo_Oœ\\ï!ª©«­ªƒTþ5Ó‹™Ü”óî_9|ýÍ7ø!Ñý|2Goÿ€Î¶Öö…<ðáƒGéGá½G´Ã.®TŠóî=_|þ™‡ƒééFwßà 0æîc_Óë¦³|ý|¶®æ„…†G8Òüï€l…\¦RFº:‰	VPð•S“Û¶ï V—ø/¿¾Xæ+«««ÖŽ4>ŸŸ¦Pà8®Ó…¼æ¢BaÅÐkëÊŠukÈÊÖL£­ivvv…k2=µZMØ|Úl(ŠZ­V›ÍbI>Ÿl¹œ(â±Äb­ø”Uªñeü©U*‹’“Oð,„E+¶Êà>ŽU”ÎÌõçlºFÃ_ÃÙl?¶=>>!>þC¿-×à©©©x¾€¢ŠÊåòtÃ0‹Æôz“‰ NÊ,¬‚kÀ°F‚XÛ4&“ÉfÃñÅæûæy=ÆãIðE_¾Èårår/XÞ„/·qò›m¶ìÖ|†óx8Wð¹hºÜÂÕalÎü’˜Ã0^Òòòü¼yÞ¶´´DX
                )¨ÇM8lüM…Oúý| 1Ïãk»:t<…ÂÚl¶e¾†” éKÜl6c¹¸É„› ”)‰'3¤œ\–™ËN–™ÿe^Ð² y÷ð¹f`3ëž´	¸“$d:e†)!%2ºdvË@½N¼ªŠ Ùná¹ ¼¿@€Ã.èšs ì÷ûM€2(E4_ | FÑ.@v@÷¤ÃÅ0È Pž~,€:»H¤k¾hT	Œ	€ êÇV:Ô…©@@oH¯(3T‰{""C½SñŠœþtz3€•ƒ ñf.¬SÐøzWþ*$9gj=~Ì·QD E6o¥Ûi/Â`1ígGMq,;}Ž¼sÔ×®kDü˜J{e5‚²ìÉ~Y)}fA>:˜ù–""Yò	ç¹=ù²yÛ¡¿i	aœ‘ØÏºþÇoäO ôkÆ)
                endstream
                    endobj
                353 0 obj
                1479
                endobj".Replace("\r\n", "\n").Replace("\n", "\r\n");

            var locationProvider = new TestObjectLocationProvider();
            // Mark location of "353 0 obj"
            locationProvider.Offsets[new IndirectReference(353, 0)] = XrefLocation.File(1643);

            var scanner = GetScanner(s, locationProvider);

            var tokens = ReadToEnd(scanner);

            Assert.Equal(2, tokens.Count);

            var stream = Assert.IsType<StreamToken>(tokens[0].Data);

            var str = Encoding.UTF8.GetString(stream.Data.ToArray());

            Assert.StartsWith("H‰œUkLSgþÚh¹IÝÅl", str);

            Assert.Equal(2, locationProvider.Offsets[new IndirectReference(352, 0)].Value1);
        }

        [Fact]
        public void ReadsStreamObjectWithInvalidLength()
        {
            string invalidLengthStream = "ABCD" + new string('e', 3996);

            var s = $@"
352 0 obj
<< /S 1273 /Filter /FlateDecode /Length 353 0 R >> 
stream
{invalidLengthStream}
endstream
endobj
353 0 obj
1479
endobj".Replace("\r\n", "\n").Replace("\n", "\r\n");

            var locationProvider = new TestObjectLocationProvider();
            // Mark location of "353 0 obj"
            locationProvider.Offsets[new IndirectReference(353, 0)] = XrefLocation.File(1643);

            var scanner = GetScanner(s, locationProvider);

            var tokens = ReadToEnd(scanner);

            Assert.Equal(2, tokens.Count);

            var stream = Assert.IsType<StreamToken>(tokens[0].Data);

            var data = stream.Data.ToArray();

            var str = Encoding.UTF8.GetString(data);

            Assert.Equal(data.Length, invalidLengthStream.Length);
            Assert.StartsWith("ABCDeeeee", str);

            Assert.Equal(2, locationProvider.Offsets[new IndirectReference(352, 0)].Value1);
        }

        [Fact]
        public void ReadsSimpleStreamObject()
        {
            // Length of the bytes as found by Encoding.UTF8.GetBytes is 45
            var s = @"
574387 0    obj
<< /Length 45 >>
stream
À“Éððr¥8»P£ØêÁi½®Û(éhŽ‘ú
endstream
endobj".Replace("\r\n", "\n").Replace("\n", "\r\n");
            
            var scanner = GetScanner(s);

            var token = ReadToEnd(scanner)[0];

            var stream = Assert.IsType<StreamToken>(token.Data);

            var bytes = stream.Data.ToArray();
            Assert.Equal(45, bytes.Length);

            var outputString = Encoding.UTF8.GetString(bytes);

            Assert.Equal("À“Éððr¥8»P£ØêÁi½®Û(éhŽ‘ú", outputString);
        }

        [Fact]
        public void ReadsStreamWithIndirectLength()
        {
            var s = @"5 0 obj 52 endobj



12 0 obj

<< /Length 5 0 R /S 1245 >>

stream
%¥×³®í»š}%§X{{tøNåÝž¶ö¢ÖÞ¾–~´¼
endstream
endobj".Replace("\r\n", "\n").Replace("\n", "\r\n");
            var locationProvider = new TestObjectLocationProvider();

            locationProvider.Offsets[new IndirectReference(5, 0)] = XrefLocation.File(0);

            var scanner = GetScanner(s, locationProvider);

            var token = ReadToEnd(scanner)[1];

            var stream = Assert.IsType<StreamToken>(token.Data);

            var bytes = stream.Data.ToArray();
            Assert.Equal(52, bytes.Length);

            var outputString = Encoding.UTF8.GetString(bytes);

            Assert.Equal("%¥×³®í»š}%§X{{tøNåÝž¶ö¢ÖÞ¾–~´¼", outputString);
        }

        [Fact]
        public void ReadsStreamsWhoseLengthsReferenceEachOther()
        {
            const string s = "4 0 obj\n<< /Length 5 0 R >>\nstream\nabc\nendstream\nendobj\n5 0 obj\n<< /Length 4 0 R >>\nstream\nde\nendstream\nendobj\n";

            using var scanner = GetScannerWithXref(s);

            Assert.Equal("abc", ReadStreamData(scanner, 4));
            Assert.Equal("de", ReadStreamData(scanner, 5));
        }

        [Fact]
        public void ReadsStreamWhoseLengthReferencesALongChainOfStreams()
        {
            // The length of each stream references the next stream; only the last has a number.
            var s = new StringBuilder();
            for (var i = 1; i <= 10_000; i++)
            {
                var length = i < 10_000 ? $"{i + 1} 0 R" : "3";
                s.Append($"{i} 0 obj\n<< /Length {length} >>\nstream\nabc\nendstream\nendobj\n");
            }

            using var scanner = GetScannerWithXref(s.ToString());

            Assert.Equal("abc", ReadStreamData(scanner, 1));
        }

        [Fact]
        public void ReadsObjectStreamWhoseLengthLeadsBackIntoIt()
        {
            // The length of object stream 10 is stream 5, whose length is object 7 in object stream 10.
            const string s = "10 0 obj\n<< /Type /ObjStm /N 2 /First 10 /Length 5 0 R >>\nstream\n20 0 7 11 << /A 1 >> 3\nendstream\nendobj\n"
                             + "5 0 obj\n<< /Length 7 0 R >>\nstream\nabc\nendstream\nendobj\n";

            using var scanner = GetScannerWithXref(s, (20, 10), (7, 10));

            Assert.IsType<DictionaryToken>(scanner.Get(new IndirectReference(20, 0))?.Data);
        }

        [Fact]
        public void ReadsObjectStreamsWhoseLengthsAreInEachOther()
        {
            // The length of object stream 10 is object 31 in object stream 11, whose length is object 30 in object stream 10.
            const string s = "10 0 obj\n<< /Type /ObjStm /N 2 /First 11 /Length 31 0 R >>\nstream\n20 0 30 11 << /A 1 >> 7\nendstream\nendobj\n"
                             + "11 0 obj\n<< /Type /ObjStm /N 1 /First 5 /Length 30 0 R >>\nstream\n31 0 23\nendstream\nendobj\n";

            using var scanner = GetScannerWithXref(s, (20, 10), (30, 10), (31, 11));

            Assert.IsType<DictionaryToken>(scanner.Get(new IndirectReference(20, 0))?.Data);
        }

        [Fact]
        public void ReadsStreamsWhoseLengthsAreInObjectStreamWithIndirectLength()
        {
            // All streams contain "endstream endobj", so they are only read correctly with their lengths. The lengths
            // of streams 4 and 5 are objects 20 and 23 in object stream 10, whose own length is object 21.
            const string data = "(endstream endobj) Tj";
            const string objects = "22 0 20 19 23 22 (endstream endobj) 21 21";
            var s = $"4 0 obj\n<< /Length 20 0 R >>\nstream\n{data}\nendstream\nendobj\n"
                    + $"5 0 obj\n<< /Length 23 0 R >>\nstream\n{data}\nendstream\nendobj\n"
                    + $"10 0 obj\n<< /Type /ObjStm /N 3 /First 17 /Length 21 0 R >>\nstream\n{objects}\nendstream\nendobj\n"
                    + $"21 0 obj\n{objects.Length}\nendobj\n";

            using var scanner = GetScannerWithXref(s, (22, 10), (20, 10), (23, 10));

            Assert.Equal(data, ReadStreamData(scanner, 4));
            Assert.Equal(data, ReadStreamData(scanner, 5));
        }

        [Theory]
        [InlineData("/ASCIIHexDecode")]
        [InlineData("[/ASCIIHexDecode]")]
        [InlineData("6 0 R")]
        public void ReadsObjectStreamWhoseFilterIsInAnotherObjectStream(string filter)
        {
            // The /Filter of object stream 10 is object 5 in object stream 11, which is the filter or a reference to it.
            var data = HexEncode("20 0 << /A 1 >>") + ">";
            var filterData = $"5 0 {filter}";
            var s = $"10 0 obj\n<< /Type /ObjStm /N 1 /First 5 /Filter 5 0 R /Length {data.Length} >>\nstream\n{data}\nendstream\nendobj\n"
                    + $"11 0 obj\n<< /Type /ObjStm /N 1 /First 4 /Length {filterData.Length} >>\nstream\n{filterData}\nendstream\nendobj\n"
                    + "6 0 obj\n/ASCIIHexDecode\nendobj\n";

            using var scanner = GetScannerWithXref(s, new CountingFilterProvider(), 256, (20, 10), (5, 11));

            var dictionary = Assert.IsType<DictionaryToken>(scanner.Get(new IndirectReference(20, 0))?.Data);
            Assert.Equal(1, Assert.IsType<NumericToken>(dictionary.Data["A"]).Int);
        }

        [Fact]
        public void ThrowsForObjectStreamWhoseFilterIsInItself()
        {
            const string data = "20 0 5 11 << /A 1 >> /FlateDecode";
            var s = $"10 0 obj\n<< /Type /ObjStm /N 2 /First 10 /Filter 5 0 R /Length {data.Length} >>\nstream\n{data}\nendstream\nendobj\n";
            var filterProvider = new CountingFilterProvider();

            using var scanner = GetScannerWithXref(s, filterProvider, 8, (20, 10), (5, 10));

            // Each lookup decodes the stream once, and a failed lookup leaves nothing behind for the next one.
            for (var i = 1; i <= 10; i++)
            {
                Assert.Throws<PdfDocumentFormatException>(() => scanner.Get(new IndirectReference(20, 0)));
                Assert.Equal(i, filterProvider.StreamsDecoded);
            }
        }

        [Fact]
        public void ReadsObjectStreamWhoseFilterLeadsBackIntoItThroughALength()
        {
            // The /Filter of object stream 10 is object 5 in object stream 11, whose length is object 7 in object stream 10.
            const string filterData = "5 0 /ASCIIHexDecode";
            var data = HexEncode($"20 0 7 11 << /A 1 >> {filterData.Length}") + ">";
            var s = $"10 0 obj\n<< /Type /ObjStm /N 2 /First 10 /Filter 5 0 R /Length {data.Length} >>\nstream\n{data}\nendstream\nendobj\n"
                    + $"11 0 obj\n<< /Type /ObjStm /N 1 /First 4 /Length 7 0 R >>\nstream\n{filterData}\nendstream\nendobj\n";

            using var scanner = GetScannerWithXref(s, new CountingFilterProvider(), 256, (20, 10), (7, 10), (5, 11));

            Assert.IsType<DictionaryToken>(scanner.Get(new IndirectReference(20, 0))?.Data);
        }

        [Fact]
        public void DecodesEachObjectStreamOnceWhenTheirFiltersFormAChain()
        {
            // The /Filter of the last object stream is a number, so every lookup in the chain fails.
            const int count = 10;
            var (s, compressed) = BuildObjectStreamChain(count, "9 0 R");
            var filterProvider = new CountingFilterProvider();

            using var scanner = GetScannerWithXref(s, filterProvider, 256, compressed);

            Assert.Throws<PdfDocumentFormatException>(() => scanner.Get(new IndirectReference(30, 0)));
            Assert.Equal(count, filterProvider.StreamsDecoded);
        }

        [Fact]
        public void CountsEachDecodedObjectStreamAsALevelOfNesting()
        {
            // Each object stream in the chain takes two levels: decoding it and looking up its /Filter.
            static IToken Read(int count)
            {
                var (s, compressed) = BuildObjectStreamChain(count);
                using var scanner = GetScannerWithXref(s, new CountingFilterProvider(), 8, compressed);
                return scanner.Get(new IndirectReference(30, 0))?.Data;
            }

            Assert.IsType<DictionaryToken>(Read(3));
            Assert.Throws<PdfDocumentFormatException>(() => Read(5));
        }

        [Fact]
        public void ReadsStreamWithMissingLength()
        {
            var s = @"
12655 0 obj

<< /S 1245 >>

stream
%¥×³®í»š}%§X{{tøNåÝž¶ö¢ÖÞgrehtyyy$&%&£$££(*¾–~´¼
endstream
endobj".Replace("\r\n", "\n").Replace("\n", "\r\n");

            var scanner = GetScanner(s);

            var token = ReadToEnd(scanner)[0];

            Assert.Equal(12655, token.Number.ObjectNumber);

            var stream = Assert.IsType<StreamToken>(token.Data);

            Assert.Equal("1245", stream.StreamDictionary.Data["S"].ToString());

            Assert.Equal("%¥×³®í»š}%§X{{tøNåÝž¶ö¢ÖÞgrehtyyy$&%&£$££(*¾–~´¼", Encoding.UTF8.GetString(stream.Data.ToArray()));
        }

        [Fact]
        public void ReadsStreamWithoutBreakBeforeEndstream()
        {
            var s = @"
1 0 obj
12
endobj

7 0 obj
<< /Length 288
   /Filter /FlateDecode >>
stream
xœ]‘ËjÃ0E÷ÿÃ,ÓEð#NÒ€1¤N^ôA~€-]A-YYøï+Ï4¡t#qfîFWQY*­Dïv5:è”–§ñjB‹½Òa¤ •p7¤K	ƒÈûëyr8Tº!ÏÃ  úð‚ÉÙVG9¶ø@Å7+Ñ*ÝÃê³¬¹T_ùÆµƒ8Š$vËÌ—Æ¼6BDöu%½B¹yí$—Ù ¤\Hx71JœL#Ð6ºÇ0Èã¸€ü|.Â µüßõÏ""WÛ‰¯Æ.êÄ«ã8;¤iL°!Ø %Ã‰`K°ßì¸ÃöÜáÜ)	[‚#CFðÄ°#(yƒg^ÿ¶æò
ÿž“¸Zë#¢?¢h–P”Æû?šÑï÷ø¯‰Šendstream
endobj

9 0 obj
16
endobj".Replace("\r\n", "\n").Replace("\n", "\r\n");

            var scanner = GetScanner(s);

            var token = ReadToEnd(scanner)[1];

            Assert.Equal(7, token.Number.ObjectNumber);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void ReadsEmptyStreamWithWrongLengthAndNoBreakBeforeEndstream(bool lengthWithinInput)
        {
            // An empty metadata stream as written by a scanner driver: CR line endings, the declared
            // length points into (or beyond) the following objects and 'endstream' follows directly.
            var input = "17 0 obj\r<</Length 2200 /Type /Metadata /Subtype /XML>>\rstream\rendstream\rendobj\r" +
                        "18 0 obj\r<< /Producer (Scan) >>\rendobj\r" +
                        (lengthWithinInput ? new string(' ', 4000) : string.Empty);

            var scanner = GetScanner(input);

            var tokens = ReadToEnd(scanner);

            Assert.Equal(2, tokens.Count);

            var stream = Assert.IsType<StreamToken>(tokens[0].Data);
            Assert.Equal(0, stream.Data.Length);

            Assert.Equal(18, tokens[1].Number.ObjectNumber);
            Assert.IsType<DictionaryToken>(tokens[1].Data);
        }

        [Theory]
        [InlineData("\n")]
        [InlineData("\r\n")]
        [InlineData("\r")]
        public void ReadsStreamWithWrongLengthFollowedByStreamObject(string eol)
        {
            // The 'endobj' directly after 'endstream' must end the data. If it is missed, the data
            // runs on through the next stream object (seen with a form XObject swallowing the forms
            // after it, including a 'Do' of itself).
            var input = $"1 0 obj{eol}<< /Length 7707 >>{eol}stream{eol}ABC{eol}endstream{eol}endobj{eol}" +
                        $"2 0 obj{eol}<< /Length 3 >>{eol}stream{eol}DEF{eol}endstream{eol}endobj{eol}" +
                        $"3 0 obj{eol}<< /A 1 >>{eol}endobj";

            var scanner = GetScanner(input);

            var tokens = ReadToEnd(scanner);

            Assert.Equal(3, tokens.Count);

            var first = Assert.IsType<StreamToken>(tokens[0].Data);
            Assert.Equal("ABC", Encoding.ASCII.GetString(first.Data.ToArray()));

            Assert.Equal(2, tokens[1].Number.ObjectNumber);
            var second = Assert.IsType<StreamToken>(tokens[1].Data);
            Assert.Equal("DEF", Encoding.ASCII.GetString(second.Data.ToArray()));

            Assert.Equal(3, tokens[2].Number.ObjectNumber);
        }

        [Theory]
        [InlineData("ABC\nendstreamX\nendstream", "ABC\nendstreamX")]
        [InlineData("ABC\nendstreamendstream", "ABC\nendstream")]
        public void ReadsStreamWithWrongLengthAndEndstreamNotFollowedByWhitespace(string body, string expected)
        {
            // 'endstream' followed by anything but whitespace is data, not the keyword.
            var input = $"1 0 obj\n<< /Length 99 >>\nstream\n{body}\nendobj\n2 0 obj\n<< /A 1 >>\nendobj";

            var scanner = GetScanner(input);

            var tokens = ReadToEnd(scanner);

            Assert.Equal(2, tokens.Count);

            var stream = Assert.IsType<StreamToken>(tokens[0].Data);
            Assert.Equal(expected, Encoding.ASCII.GetString(stream.Data.ToArray()));
        }

        [Fact]
        public void ReadsStreamWithWrongLengthAndNoEndstreamBeforeEndObj()
        {
            // With no 'endstream', the first 'endobj' ends the data, even when the declared length is not reached.
            var input = "1 0 obj\n<< /Length 99 >>\nstream\nABC\nendobj\n2 0 obj\n<< /A 1 >>\nendobj";

            var scanner = GetScanner(input);

            var tokens = ReadToEnd(scanner);

            Assert.Equal(2, tokens.Count);

            var stream = Assert.IsType<StreamToken>(tokens[0].Data);
            Assert.Equal("ABC", Encoding.ASCII.GetString(stream.Data.ToArray()));

            Assert.Equal(2, tokens[1].Number.ObjectNumber);
        }

        [Theory]
        [InlineData("ABC\nendstream", "ABC")]
        [InlineData("ABC\r\nendstream", "ABC")]
        [InlineData("ABC\rendstream", "ABC")]
        [InlineData("ABCendstream", "ABC")]
        [InlineData("\nendstream", "")]
        [InlineData("\r\nendstream", "")]
        public void ReadsStreamWithWrongLengthUpToTheEolBeforeEndstream(string body, string expected)
        {
            var input = $"1 0 obj\n<< /Length 99 >>\nstream\n{body}\nendobj\n2 0 obj\n<< /A 1 >>\nendobj";

            var scanner = GetScanner(input);

            var tokens = ReadToEnd(scanner);

            Assert.Equal(2, tokens.Count);

            var stream = Assert.IsType<StreamToken>(tokens[0].Data);
            Assert.Equal(expected, Encoding.ASCII.GetString(stream.Data.ToArray()));
        }

        [Fact]
        public void ReadsStringsWithMissingEndBracket()
        {
            var input = @"5 0 obj
<<
/Kids [4 0 R 12 0 R 17 0 R 20 0 R 25 0 R 28 0 R ]
/Count 6
/Type /Pages
/MediaBox [ 0 0 612 792 ]
>>
endobj
1 0 obj
<<
/Creator (Corel WordPerfect - [D:\Wpdocs\WEBSITE\PROC&POL.WP6 (unmodified)
/CreationDate (D:19980224130723)
/Title (Proc&Pol.pdf)
/Author (J. L. Swezey)
/Producer (Acrobat PDFWriter 3.03 for Windows NT)
/Keywords (Budapest Treaty; Patent deposits; IDA)
/Subject (Patent Collection Procedures and Policies)
>>
endobj
3 0 obj
<<
/Pages 5 0 R
/Type /Catalog
>>
endobj".Replace("\r\n", "\n").Replace("\n", "\r\n");

            var scanner = GetScanner(input);

            var tokens = ReadToEnd(scanner);

            Assert.Equal(3, tokens.Count);

            var first = tokens[0];
            Assert.Equal(5, first.Number.ObjectNumber);

            var second = tokens[1];
            Assert.Equal(1, second.Number.ObjectNumber);

            var third = tokens[2];
            Assert.Equal(3, third.Number.ObjectNumber);
        }

        [Fact]
        public void ReadsDictionaryContainingNull()
        {
            var input = @"14224 0 obj
<</Type /XRef
/Root 8 0 R
/Prev 116
/Length 84
/Size 35
/W [1 3 2]
/Index [0 1 6 1 8 2 25 10]
/ID [ (ù¸7�ãA×�žòÜ4��Š•)]
/Info 6 0 R
/Encrypt null>>
endobj".Replace("\r\n", "\n").Replace("\n", "\r\n");

            var scanner = GetScanner(input);

            var tokens = ReadToEnd(scanner);

            var dictionaryToken = tokens[0].Data as DictionaryToken;

            Assert.NotNull(dictionaryToken);

            var encryptValue = dictionaryToken.Data["Encrypt"];

            Assert.IsType<NullToken>(encryptValue);
        }

        [Fact]
        public void ReadMultipleNestedDictionary()
        {
            var input =
                @"
                4 0 obj
                << /Type /Font /Subtype /Type1 /Name /AF1F040+Arial /BaseFont /Arial /FirstChar 32 /LastChar 255
                /Encoding
                <<
                /Type /Encoding /BaseEncoding /WinAnsiEncoding
                /Differences [128 /Euro 130 /quotesinglbase /florin /quotedblbase /ellipsis /dagger /daggerdbl /circumflex /perthousand /Scaron /guilsinglleft /OE 142 /Zcaron 145
                /quoteleft /quoteright /quotedblleft /quotedblright /bullet /endash /emdash /tilde /trademark /scaron /guilsinglright /oe 158 /zcaron /Ydieresis /space /exclamdown
                /cent /sterling /currency /yen /brokenbar /section /dieresis /copyright /ordfeminine /guillemotleft /logicalnot /hyphen /registered /macron /degree /plusminus
                /twosuperior /threesuperior /acute /mu /paragraph /periodcentered /cedilla /onesuperior /ordmasculine /guillemotright /onequarter /onehalf /threequarters
                /questiondown /Agrave /Aacute /Acircumflex /Atilde /Adieresis /Aring /AE /Ccedilla /Egrave /Eacute /Ecircumflex /Edieresis /Igrave /Iacute /Icircumflex /Idieresis
                /Eth /Ntilde /Ograve /Oacute /Ocircumflex /Otilde /Odieresis /multiply /Oslash /Ugrave /Uacute /Ucircumflex /Udieresis /Yacute /Thorn /germandbls /agrave /aacute
                /acircumflex /atilde /adieresis /aring /ae /ccedilla /egrave /eacute /ecircumflex /edieresis /igrave /iacute /icircumflex /idieresis /eth /ntilde /ograve /oacute
                /ocircumflex /otilde /odieresis /divide /oslash /ugrave /uacute /ucircumflex /udieresis /yacute /thorn /ydieresis ]
                >>
                /Widths [278 278 355 556 556 889 667 191 333 333 389 584 278 333 278 278 
                556 556 556 556 556 556 556 556 556 556 278 278 584 584 584 556 
                1015 667 667 722 722 667 611 778 722 278 500 667 556 833 722 778 
                667 778 722 667 611 722 667 944 667 667 611 278 278 278 469 556 
                333 556 556 500 556 556 278 556 556 222 222 500 222 833 556 556 
                556 556 333 500 278 556 500 722 500 500 500 334 260 334 584 750 
                556 750 222 556 333 1000 556 556 333 1000 667 333 1000 750 611 750 
                750 222 222 333 333 350 556 1000 333 1000 500 333 944 750 500 667 
                278 333 556 556 556 556 260 556 333 737 370 556 584 333 737 552 
                400 549 333 333 333 576 537 278 333 333 365 556 834 834 834 611 
                667 667 667 667 667 667 1000 722 667 667 667 667 278 278 278 278 
                722 722 778 778 778 778 778 584 778 722 722 722 722 667 667 611 
                556 556 556 556 556 556 889 500 556 556 556 556 278 278 278 278 
                556 556 556 556 556 556 556 549 611 556 556 556 556 500 556 500 
                ]
                >>
                 >>
                endobj
                ".Replace("\r\n", "\n").Replace("\n", "\r\n");

            var scanner = GetScanner(input);

            var tokens = ReadToEnd(scanner);

            var dictionaryToken = tokens[0].Data as DictionaryToken;

            Assert.NotNull(dictionaryToken);
        }

        [Fact]
        public void ReadsDictionaryWithoutEndObjBeforeNextObject()
        {
            var input = @"1 0 obj
<</Type /XRef>>
2 0 obj
<</Length 15>>
endobj".Replace("\r\n", "\n").Replace("\n", "\r\n");

            var scanner = GetScanner(input);

            var tokens = ReadToEnd(scanner);

            Assert.Equal(2, tokens.Count);

            var dictionaryToken = Assert.IsType<DictionaryToken>(tokens[0].Data);
            var typeValue = dictionaryToken.Data["Type"];
            Assert.IsType<NameToken>(typeValue);

            dictionaryToken = tokens[1].Data as DictionaryToken;
            Assert.NotNull(dictionaryToken);
            typeValue = dictionaryToken.Data["Length"];
            Assert.IsType<NumericToken>(typeValue);
        }

        [Fact]
        public void ReadsStreamWithoutEndObjBeforeNextObject()
        {
            var input = @"1 0 obj
<</Length 4>>
stream
aaaa
endstream
2 0 obj
<</Length 15>>
endobj".Replace("\r\n", "\n").Replace("\n", "\r\n");

            var scanner = GetScanner(input);

            var tokens = ReadToEnd(scanner);

            Assert.Equal(2, tokens.Count);

            Assert.IsType<StreamToken>(tokens[0].Data);

            var dictionaryToken = Assert.IsType<DictionaryToken>(tokens[1].Data);
            var typeValue = dictionaryToken.Data["Length"];
            Assert.IsType<NumericToken>(typeValue);
        }

        [Theory]
        [InlineData("startxref")]
        [InlineData("xref")]
        public void ReadsStreamWithoutEndObjBeforeToken(string token)
        {
            var input = @$"1 0 obj
<</Length 4>>
stream
aaaa
endstream
{token}".Replace("\r\n", "\n").Replace("\n", "\r\n");

            var scanner = GetScanner(input);

            var tokens = ReadToEnd(scanner);

            Assert.Single(tokens);

            Assert.IsType<StreamToken>(tokens[0].Data);
        }

        [Theory]
        [InlineData("startxref")]
        [InlineData("xref")]
        public void ReadsDictionaryWithoutEndObjBeforeToken(string token)
        {
            var input = @$"1 0 obj
<</Type /XRef>>
{token}".Replace("\r\n", "\n").Replace("\n", "\r\n");

            var scanner = GetScanner(input);

            var tokens = ReadToEnd(scanner);

            Assert.Single(tokens);

            var dictionaryToken = Assert.IsType<DictionaryToken>(tokens[0].Data);
            var typeValue = dictionaryToken.Data["Type"];
            Assert.IsType<NameToken>(typeValue);
        }

        [Fact]
        public void ReadsStreamWithoutEndStreamBeforeEndObj()
        {
            var input = @"1 0 obj
<</Length 4>>
stream
aaaa
endobj
2 0 obj
<</Length 15>>
endobj".Replace("\r\n", "\n").Replace("\n", "\r\n");

            var scanner = GetScanner(input);

            var tokens = ReadToEnd(scanner);

            Assert.Equal(2, tokens.Count);

            Assert.IsType<StreamToken>(tokens[0].Data);

            var dictionaryToken = Assert.IsType<DictionaryToken>(tokens[1].Data);
            var lengthValue = dictionaryToken.Data["Length"];
            Assert.IsType<NumericToken>(lengthValue);
        }

        [Theory]
        [InlineData(">>")]
        [InlineData("randomstring")]
        public void ReadsIndirectObjectsDictionaryWithContentBeforeEndObj(string addedContent)
        {
            var input = @$"1 0 obj
<</Type /XRef>>
{addedContent}endobj
2 0 obj
<</Length 15>>
endobj".Replace("\r\n", "\n").Replace("\n", "\r\n");

            var strictScanner = GetScanner(input);
            
            var tokens = ReadToEnd(strictScanner);
            Assert.Empty(tokens);


            var lenientScanner = GetScanner(input, useLenientParsing: true);
            tokens = ReadToEnd(lenientScanner);

            Assert.Equal(2, tokens.Count);

            var dictionaryToken = Assert.IsType<DictionaryToken>(tokens[0].Data);
            var typeValue = dictionaryToken.Data["Type"];
            Assert.IsType<NameToken>(typeValue);

            dictionaryToken = Assert.IsType<DictionaryToken>(tokens[1].Data);
            var lengthValue = dictionaryToken.Data["Length"];
            Assert.IsType<NumericToken>(lengthValue);
        }

        [Theory]
        [InlineData(">>")]
        [InlineData("randomstring")]
        public void ReadsIndirectObjectsStreamWithAddedContentBeforeStream(string addedContent)
        {
            var input = @$"1 0 obj
<</length 4>>
{addedContent}stream
aaaa
endstream
endobj
2 0 obj
<</Length 15>>
endobj".Replace("\r\n", "\n").Replace("\n", "\r\n");

            var strictScanner = GetScanner(input);
            
            var tokens = ReadToEnd(strictScanner);
            Assert.Equal(2, tokens.Count);
            // this is linked to the parsing choosing the last token parsed in obj.
            // It can probably be challenged against taking the first one.
            var operatorToken = Assert.IsType<OperatorToken>(tokens[0].Data);
            Assert.Equal("endstream", operatorToken.Data);

            var dictionaryToken = Assert.IsType<DictionaryToken>(tokens[1].Data);
            var lengthValue = dictionaryToken.Data["Length"];
            Assert.IsType<NumericToken>(lengthValue);

            var lenientScanner = GetScanner(input, useLenientParsing:true);
            tokens = ReadToEnd(lenientScanner);

            Assert.Equal(2, tokens.Count);

            Assert.IsType<StreamToken>(tokens[0].Data);

            dictionaryToken = Assert.IsType<DictionaryToken>(tokens[1].Data);
            lengthValue = dictionaryToken.Data["Length"];
            Assert.IsType<NumericToken>(lengthValue);
        }

        [Fact]
        public void GetResolvesObjectFromXrefTableOnlyOnce()
        {
            // Issue #1390: objects located via a classic xref table were re-read and re-tokenized
            // on every lookup because only the object stream and brute force paths populated the cache.
            const string s = "12 0 obj\n<< /Type /Page >>\nendobj\n";

            var reference = new IndirectReference(12, 0);
            var scanner = GetScannerWithRealLocationProvider(s, (reference, 0));

            var first = scanner.Get(reference);
            var second = scanner.Get(reference);

            Assert.Same(first, second);
        }

        [Fact]
        public void GetDoesNotCacheStreamObjects()
        {
            // Streams are deliberately left out of the object cache. Caching them would pin the raw
            // bytes of every image and content stream ever resolved for the lifetime of the document.
            const string s = "7 0 obj\n<< /Length 11 >>\nstream\nhello world\nendstream\nendobj\n";

            var reference = new IndirectReference(7, 0);
            var scanner = GetScannerWithRealLocationProvider(s, (reference, 0));

            var first = scanner.Get(reference);
            var second = scanner.Get(reference);

            Assert.IsType<StreamToken>(first.Data);
            Assert.NotSame(first, second);
        }

        [Fact]
        public void GetKeepsXrefTableOffsetsAfterSearchForMissingObject()
        {
            // The search for object 3, which has no cross-reference entry, also finds the text of object 1 in the stream of object 2.
            const string data = "1 0 obj (old) endobj";
            var input = $"1 0 obj\n(current)\nendobj\n2 0 obj\n<< /Length {data.Length} >>\nstream\n{data}\nendstream\nendobj\n3 0 obj\n(found)\nendobj\n";
            using var scanner = GetScannerWithRealLocationProvider(
                input,
                (new IndirectReference(1, 0), 0),
                (new IndirectReference(2, 0), input.IndexOf("2 0 obj", StringComparison.Ordinal)));

            Assert.Equal("found", Assert.IsType<StringToken>(scanner.Get(new IndirectReference(3, 0))?.Data).Data);
            Assert.Equal("current", Assert.IsType<StringToken>(scanner.Get(new IndirectReference(1, 0))?.Data).Data);
        }

        [Theory]
        [InlineData("3 0 obj", 3, 0)]
        [InlineData("123 17 obj", 123, 17)]
        [InlineData("3 % generation follows\n0 % object marker follows\nobj", 3, 0)]
        public void LenientParsingRecoversEndObjectGluedToNextObjectHeader(string header, int number, int generation)
        {
            var input = $"1 0 obj\n<< /First true >>\nendobj{header}\n<< /Second true >>\nendobj";
            using var scanner = GetScanner(input, useLenientParsing: true);

            Assert.True(scanner.MoveNext());
            var first = Assert.IsType<ObjectToken>(scanner.CurrentToken);
            Assert.Equal(new IndirectReference(1, 0), first.Number);
            Assert.True(Assert.IsType<DictionaryToken>(first.Data).ContainsKey(NameToken.Create("First")));

            Assert.True(scanner.MoveNext());
            var second = Assert.IsType<ObjectToken>(scanner.CurrentToken);
            Assert.Equal(new IndirectReference(number, generation), second.Number);
            Assert.True(Assert.IsType<DictionaryToken>(second.Data).ContainsKey(NameToken.Create("Second")));
            Assert.Equal(input.IndexOf(header, StringComparison.Ordinal), second.Position.Value1);
            Assert.False(scanner.MoveNext());
        }

        [Fact]
        public void StrictParsingDoesNotRecoverEndObjectGluedToNextObjectHeader()
        {
            using var scanner = GetScanner("1 0 obj\n<< /First true >>\nendobj3 0 obj\n<< /Second true >>\nendobj");
            Assert.False(scanner.MoveNext());
        }

        [Theory]
        [InlineData("xref")]
        [InlineData("trailer")]
        [InlineData("garbage")]
        [InlineData("garbageendobj")]
        [InlineData("3foo 0 obj")]
        [InlineData("+3 0 obj")]
        [InlineData("0 0 obj")]
        [InlineData("9223372036854775808 0 obj")]
        [InlineData("3 -1 obj")]
        [InlineData("3 65536 obj")]
        [InlineData("3 0.5 obj")]
        [InlineData("3 /Zero obj")]
        [InlineData("3 0 nope")]
        [InlineData("3")]
        public void GluedEndObjectRecoveryLeavesSuffixUnreadWithoutRequiringHeader(string suffix)
        {
            var input = $"1 0 obj\n<< /First true >>\nendobj{suffix}";
            using var scanner = GetScanner(input, useLenientParsing: true);
            Assert.True(scanner.MoveNext());
            Assert.True(Assert.IsType<DictionaryToken>(Assert.IsType<ObjectToken>(scanner.CurrentToken).Data)
                .ContainsKey(NameToken.Create("First")));
            Assert.Equal(input.IndexOf("endobj", StringComparison.Ordinal) + "endobj".Length, scanner.CurrentPosition);
        }

        [Fact]
        public void GluedEndObjectRecoveryLogsWarning()
        {
            var log = new GluedEndObjectLog();
            using var scanner = GetScanner("1 0 obj true endobj3 0 obj false endobj", useLenientParsing: true, logger: log);
            Assert.True(scanner.MoveNext());
            var warning = Assert.Single(log.Warnings);
            Assert.Contains("missing separator after endobj", warning);
            Assert.Contains("offset", warning);
            Assert.True(scanner.MoveNext());
            Assert.Single(log.Warnings);
        }

        [Fact]
        public void GluedEndObjectRecoveryContinuesAfterUnrecognizedSuffix()
        {
            using var scanner = GetScanner("1 0 obj true endobjgarbage 2 0 obj 42 endobj", useLenientParsing: true);
            Assert.True(scanner.MoveNext());
            Assert.True(Assert.IsType<BooleanToken>(Assert.IsType<ObjectToken>(scanner.CurrentToken).Data).Data);
            Assert.True(scanner.MoveNext());
            var second = Assert.IsType<ObjectToken>(scanner.CurrentToken);
            Assert.Equal(new IndirectReference(2, 0), second.Number);
            Assert.Equal(42, Assert.IsType<NumericToken>(second.Data).Int);
        }

        [Theory]
        [InlineData("(endobj3 0 obj)", typeof(StringToken))]
        [InlineData("/endobj3", typeof(NameToken))]
        public void GluedEndObjectRecoveryDoesNotSplitStringsOrNames(string body, Type tokenType)
        {
            using var scanner = GetScanner($"1 0 obj {body} endobj2 0 obj 42 endobj", useLenientParsing: true);
            Assert.True(scanner.MoveNext());
            Assert.Equal(tokenType, Assert.IsType<ObjectToken>(scanner.CurrentToken).Data.GetType());
            Assert.True(scanner.MoveNext());
            Assert.Equal(new IndirectReference(2, 0), Assert.IsType<ObjectToken>(scanner.CurrentToken).Number);
        }

        [Fact]
        public void GluedEndObjectRecoveryDoesNotSplitComments()
        {
            var log = new GluedEndObjectLog();
            using var scanner = GetScanner("1 0 obj true % endobj99 0 obj\nendobj2 0 obj 42 endobj",
                useLenientParsing: true, logger: log);
            Assert.True(scanner.MoveNext());
            Assert.True(Assert.IsType<BooleanToken>(Assert.IsType<ObjectToken>(scanner.CurrentToken).Data).Data);
            Assert.Single(log.Warnings);
            Assert.True(scanner.MoveNext());
            Assert.Equal(new IndirectReference(2, 0), Assert.IsType<ObjectToken>(scanner.CurrentToken).Number);
        }

        private sealed class GluedEndObjectLog : Logging.ILog
        {
            public List<string> Warnings { get; } = new List<string>();
            public void Debug(string message) { }
            public void Debug(string message, Exception ex) { }
            public void Warn(string message) => Warnings.Add(message);
            public void Error(string message) { }
            public void Error(string message, Exception ex) { }
        }

        [Fact]
        public void GluedEndObjectRecoveryPreservesStreamData()
        {
            const string body = "endobj3 0 obj";
            var input = $"1 0 obj\n<< /Length {body.Length} >>\nstream\n{body}\nendstream\nendobj2 0 obj\n42\nendobj";
            using var scanner = GetScanner(input, useLenientParsing: true);
            Assert.True(scanner.MoveNext());
            var first = Assert.IsType<ObjectToken>(scanner.CurrentToken);
            Assert.Equal(Encoding.ASCII.GetBytes(body), Assert.IsType<StreamToken>(first.Data).Data.ToArray());
            Assert.True(scanner.MoveNext());
            Assert.Equal(42, Assert.IsType<NumericToken>(Assert.IsType<ObjectToken>(scanner.CurrentToken).Data).Int);
        }

        private static PdfTokenScanner GetScanner(string s, TestObjectLocationProvider locationProvider = null, bool useLenientParsing = false, Logging.ILog logger = null)
        {
            var input = StringBytesTestConverter.Convert(s, false);

            return new PdfTokenScanner(input.Bytes,
                locationProvider ?? new TestObjectLocationProvider(),
                new TestFilterProvider(),
                NoOpEncryptionHandler.Instance,
                new FileHeaderOffset(0),
                new ParsingOptions { UseLenientParsing = useLenientParsing, Logger = logger ?? new TestingLog() },
                new StackDepthGuard(256));
        }


        private static PdfTokenScanner GetScannerWithRealLocationProvider(string s,
            params (IndirectReference Reference, long Offset)[] offsets)
        {
            var input = StringBytesTestConverter.Convert(s, false);

            var xrefOffsets = offsets.ToDictionary(x => x.Reference, x => XrefLocation.File(x.Offset));

            return new PdfTokenScanner(input.Bytes,
                new ObjectLocationProvider(xrefOffsets, null, input.Bytes),
                new TestFilterProvider(),
                NoOpEncryptionHandler.Instance,
                new FileHeaderOffset(0),
                ParsingOptions.LenientParsingOff,
                new StackDepthGuard(256));
        }

        /// <summary>
        /// A scanner with every "N 0 obj" of <paramref name="s"/> in its cross-reference table, and <paramref name="compressed"/>
        /// as objects in object streams, in the order given.
        /// </summary>
        private static PdfTokenScanner GetScannerWithXref(string s, params (int Number, int ObjectStream)[] compressed)
            => GetScannerWithXref(s, new TestFilterProvider(), 256, compressed);

        private static PdfTokenScanner GetScannerWithXref(string s, ILookupFilterProvider filterProvider, int maxStackDepth,
            params (int Number, int ObjectStream)[] compressed)
        {
            // Like a file, the input does not end with its last object.
            var input = StringBytesTestConverter.Convert(s + "startxref\n0\n%%EOF\n", false);

            var offsets = new Dictionary<IndirectReference, XrefLocation>();
            foreach (Match match in Regex.Matches(s, @"(?m)^(\d+) 0 obj"))
            {
                offsets[new IndirectReference(int.Parse(match.Groups[1].Value), 0)] = XrefLocation.File(match.Index);
            }

            foreach (var (number, objectStream) in compressed)
            {
                var index = offsets.Values.Count(x => x.Type == XrefEntryType.ObjectStream && x.Value1 == objectStream);
                offsets[new IndirectReference(number, 0)] = XrefLocation.Stream(objectStream, index);
            }

            return new PdfTokenScanner(input.Bytes,
                new ObjectLocationProvider(offsets, null, input.Bytes),
                filterProvider,
                NoOpEncryptionHandler.Instance,
                new FileHeaderOffset(0),
                ParsingOptions.LenientParsingOff,
                new StackDepthGuard(maxStackDepth));
        }

        private static string ReadStreamData(PdfTokenScanner scanner, int number)
        {
            var stream = Assert.IsType<StreamToken>(scanner.Get(new IndirectReference(number, 0))?.Data);

            return Encoding.ASCII.GetString(stream.Data.ToArray());
        }

        private static string HexEncode(string s) => BitConverter.ToString(Encoding.ASCII.GetBytes(s)).Replace("-", string.Empty);

        /// <summary>
        /// Object streams 10 to 9 + <paramref name="count"/>, where object 30 in the first is a dictionary. The /Filter of
        /// object stream 10 + i is object 31 + i, /ASCIIHexDecode in the next object stream. The last object stream has
        /// <paramref name="lastFilter"/> or no /Filter. Object 9 is the number 1.
        /// </summary>
        private static (string Pdf, (int Number, int ObjectStream)[] Compressed) BuildObjectStreamChain(int count, string lastFilter = null)
        {
            var s = new StringBuilder("9 0 obj\n1\nendobj\n");
            var compressed = new (int Number, int ObjectStream)[count];
            for (var i = 0; i < count; i++)
            {
                var number = 30 + i;
                var header = $"{number} 0 ";
                var data = header + (i == 0 ? "<< /A 1 >>" : "/ASCIIHexDecode");
                var filter = lastFilter;
                if (i < count - 1)
                {
                    data = HexEncode(data) + ">";
                    filter = $"{number + 1} 0 R";
                }

                var filterEntry = filter is null ? string.Empty : $" /Filter {filter}";
                s.Append($"{10 + i} 0 obj\n<< /Type /ObjStm /N 1 /First {header.Length}{filterEntry} /Length {data.Length} >>\nstream\n{data}\nendstream\nendobj\n");
                compressed[i] = (number, 10 + i);
            }

            return (s.ToString(), compressed);
        }

        /// <summary>
        /// Looks filters up as a document does, and counts the streams it looks them up for.
        /// </summary>
        private sealed class CountingFilterProvider : ILookupFilterProvider
        {
            private readonly FilterProviderWithLookup inner = new FilterProviderWithLookup(DefaultFilterProvider.Instance);

            public int StreamsDecoded { get; private set; }

            public IReadOnlyList<IFilter> GetFilters(DictionaryToken dictionary, IPdfTokenScanner scanner)
            {
                StreamsDecoded++;
                return inner.GetFilters(dictionary, scanner);
            }

            public IReadOnlyList<IFilter> GetFilters(DictionaryToken dictionary) => inner.GetFilters(dictionary);

            public IReadOnlyList<IFilter> GetNamedFilters(IReadOnlyList<NameToken> names) => inner.GetNamedFilters(names);

            public IReadOnlyList<IFilter> GetAllFilters() => inner.GetAllFilters();
        }

        private static IReadOnlyList<ObjectToken> ReadToEnd(PdfTokenScanner scanner)
        {
            var result = new List<ObjectToken>();

            while (scanner.MoveNext())
            {
                if (scanner.CurrentToken is ObjectToken obj)
                {
                    result.Add(obj);
                }
                else
                {
                    throw new InvalidOperationException($"Pdf token scanner produced token which was not an object token: {scanner.CurrentToken}.");
                }
            }

            return result;
        }
    }
}
