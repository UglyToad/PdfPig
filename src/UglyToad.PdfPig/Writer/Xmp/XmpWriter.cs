using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using UglyToad.PdfPig.Tokens;

namespace UglyToad.PdfPig.Writer.Xmp
{
    using System.Globalization;
    using Util;

    internal static class XmpWriter
    {
        private const string Xmptk = "Adobe XMP Core 5.6-c014 79.156797, 2014/08/20-09:53:02        ";
        private const string RdfNamespace = "http://www.w3.org/1999/02/22-rdf-syntax-ns#";

        private const string XmpMetaPrefix = "x";
        private const string XmpMetaNamespace = "adobe:ns:meta/";


        private const string DublinCorePrefix = "dc";
        private const string DublinCoreNamespace = "http://purl.org/dc/elements/1.1/";

        private const string XmpBasicPrefix = "xmp";
        private const string XmpBasicNamespace = "http://ns.adobe.com/xap/1.0/";

        // ReSharper disable UnusedMember.Local
        private const string XmpRightsManagementPrefix = "xmpRights";
        private const string XmpRightsManagementNamespace = "http://ns.adobe.com/xap/1.0/rights/";

        private const string XmpMediaManagementPrefix = "xmpMM";
        private const string XmpMediaManagementNamespace = "http://ns.adobe.com/xap/1.0/mm/";
        // ReSharper restore UnusedMember.Local

        private const string AdobePdfPrefix = "pdf";
        private const string AdobePdfNamespace = "http://ns.adobe.com/pdf/1.3/";

        private const string PdfAIdentificationExtensionPrefix = "pdfaid";
        internal const string PdfAIdentificationExtensionNamespace = "http://www.aiim.org/pdfa/ns/id/";
        
        public static StreamToken GenerateXmpStream(
            PdfDocumentBuilder.DocumentInformationBuilder builder, 
            double version,
            PdfAStandard standard, XDocument? additionalXmpMetadata)
        {
            XNamespace xmpMeta = XmpMetaNamespace;
            XNamespace rdf = RdfNamespace;

            var emptyRdfAbout = new XAttribute(rdf + "about", string.Empty);

            var rdfDescriptionElement = new XElement(rdf + "Description", emptyRdfAbout);

            // Dublin Core Schema
            AddElementsForSchema(rdfDescriptionElement, DublinCorePrefix, DublinCoreNamespace, builder,
                [
                    new SchemaMapper("format", b => "application/pdf"),
                    // XMP gives these properties array types (ISO 16684-1, 8.4), which PDF/A validators check.
                    new SchemaMapper("creator", b => ToSequence(rdf, b.Author)),
                    new SchemaMapper("description", b => ToLanguageAlternative(rdf, b.Subject)),
                    new SchemaMapper("title", b => ToLanguageAlternative(rdf, b.Title))
                ]);

            // XMP Basic Schema
            AddElementsForSchema(rdfDescriptionElement, XmpBasicPrefix, XmpBasicNamespace, builder,
                [
                    new SchemaMapper("CreatorTool", b => b.Creator),
                    new SchemaMapper("CreateDate", b => ToXmpDate(b.CreationDate)),
                    new SchemaMapper("ModifyDate", b => ToXmpDate(b.ModifiedDate))
                ]);

            // Adobe PDF Schema
            AddElementsForSchema(rdfDescriptionElement, AdobePdfPrefix, AdobePdfNamespace, builder,
                [
                    new SchemaMapper("PDFVersion", b => version.ToString("F1", CultureInfo.InvariantCulture)),
                    new SchemaMapper("Producer", b => b.Producer),
                    new SchemaMapper("Keywords", b => b.Keywords)
                ]);

            var pdfAIdContainer = GetVersionAndConformanceLevelIdentificationElement(rdf, emptyRdfAbout, standard);

            var document = MergeXmpXdocuments(new XDocument(
                new XElement(xmpMeta + "xmpmeta", GetNamespaceAttribute(XmpMetaPrefix, XmpMetaNamespace),
                    new XAttribute(xmpMeta + "xmptk", Xmptk),
                    new XElement(rdf + "RDF",
                        GetNamespaceAttribute("rdf", rdf),
                        rdfDescriptionElement,
                        pdfAIdContainer
                    )
                )
            ), additionalXmpMetadata!);

            var xml = document.ToString(SaveOptions.None).Replace("\r\n", "\n");
            xml = $"<?xpacket begin=\"\ufeff\" id=\"W5M0MpCehiHzreSzNTczkc9d\"?>\n{xml}\n<?xpacket end=\"r\"?>";

            var bytes = Encoding.UTF8.GetBytes(xml);

            return new StreamToken(new DictionaryToken(new Dictionary<NameToken, IToken>
            {
                {NameToken.Type, NameToken.Metadata},
                {NameToken.Subtype, NameToken.Xml},
                {NameToken.Length, new NumericToken(bytes.Length)}
            }), bytes);
        }

        private static XAttribute GetNamespaceAttribute(string prefix, XNamespace ns) => new XAttribute(XNamespace.Xmlns + prefix, ns);

        private static void AddElementsForSchema(XElement parent, string prefix, string ns, PdfDocumentBuilder.DocumentInformationBuilder builder,
            List<SchemaMapper> mappers)
        {
            var xns = XNamespace.Get(ns);
            parent.Add(GetNamespaceAttribute(prefix, xns));

            foreach (var mapper in mappers)
            {
                var value = mapper.ValueFunc(builder);

                if (value is null)
                {
                    continue;
                }

                if (value is string text)
                {
                    value = RemoveInvalidCharacters(text);
                }

                parent.Add(new XElement(xns + mapper.Name, value));
            }
        }

        private static string RemoveInvalidCharacters(string value)
        {
            var result = new StringBuilder(value.Length);
            for (var i = 0; i < value.Length; i++)
            {
                if (XmlConvert.IsXmlChar(value[i]))
                {
                    result.Append(value[i]);
                }
                else if (i + 1 < value.Length && XmlConvert.IsXmlSurrogatePair(value[i + 1], value[i]))
                {
                    result.Append(value, i, 2);
                    i++;
                }
            }

            return result.ToString();
        }

        private static XElement? ToLanguageAlternative(XNamespace rdf, string? value)
        {
            if (value is null)
            {
                return null;
            }

            return new XElement(rdf + "Alt",
                new XElement(rdf + "li", new XAttribute(XNamespace.Xml + "lang", "x-default"), RemoveInvalidCharacters(value)));
        }

        private static XElement? ToSequence(XNamespace rdf, string? value)
        {
            if (value is null)
            {
                return null;
            }

            // PDF/A-1 requires a single entry holding the whole of the Author string.
            return new XElement(rdf + "Seq", new XElement(rdf + "li", RemoveInvalidCharacters(value)));
        }

        private static string? ToXmpDate(string? pdfDate)
        {
            if (pdfDate is null || !DateFormatHelper.TryParseDateTimeOffset(pdfDate, out var date))
            {
                return null;
            }

            // A PDF date without a time zone is read as UT, both here and by veraPDF, so the offset is always written.
            return date.ToString("yyyy-MM-dd'T'HH:mm:sszzz", CultureInfo.InvariantCulture);
        }

        private static XElement GetVersionAndConformanceLevelIdentificationElement(XNamespace rdf, XAttribute emptyRdfAbout, PdfAStandard standard)
        {
            /*
             * The only mandatory XMP entries are those which indicate that the file is a PDF/A-1 file and its conformance level. 
             * The PDF/A version and conformance level of a file shall be specified using the PDF/A Identification extension schema. 
             */
            XNamespace pdfaid = PdfAIdentificationExtensionNamespace;
            var pdfAidContainer = new XElement(rdf + "Description", emptyRdfAbout, GetNamespaceAttribute(PdfAIdentificationExtensionPrefix, pdfaid));

            int part;
            string conformance;
            switch (standard)
            {
                case PdfAStandard.A1B:
                    part = 1;
                    conformance = "B";
                    break;
                case PdfAStandard.A1A:
                    part = 1;
                    conformance = "A";
                    break;
                case PdfAStandard.A2B:
                    part = 2;
                    conformance = "B";
                    break;
                case PdfAStandard.A2A:
                    part = 2;
                    conformance = "A";
                    break;
                case PdfAStandard.A3A:
                    part = 3;
                    conformance = "A";
                    break;
                case PdfAStandard.A3B:
                    part = 3;
                    conformance = "B";
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(standard), standard, null);
            }

            pdfAidContainer.Add(new XElement(pdfaid + "part", part));
            pdfAidContainer.Add(new XElement(pdfaid + "conformance", conformance));

            return pdfAidContainer;
        }

        // Potentially required for further PDF/A versions.
        // ReSharper disable once UnusedMember.Local
        private static XElement GetExtensionSchemasElement(XNamespace rdf, XAttribute emptyRdfAbout)
        {
            const string pdfAExtensionSchemaContainerSchemaPrefix = "pdfaExtension";
            const string pdfAExtensionSchemaContainerSchemaUri = "http://www.aiim.org/pdfa/ns/extension/";
            const string pdfASchemaValueTypePrefix = "pdfaSchema";
            const string pdfASchemaValueTypeUri = "http://www.aiim.org/pdfa/ns/schema#";
            const string pdfAPropertyValueTypePrefix = "pdfaProperty";
            const string pdfAPropertyValueTypeUri = "http://www.aiim.org/pdfa/ns/property#";

            XNamespace pdfaExtension = pdfAExtensionSchemaContainerSchemaUri;
            XNamespace pdfaSchema = pdfASchemaValueTypeUri;
            XNamespace pdfaProperty = pdfAPropertyValueTypeUri;

            var pdfaSchemaContainer = new XElement(rdf + "Description", emptyRdfAbout, 
                GetNamespaceAttribute(pdfAExtensionSchemaContainerSchemaPrefix, pdfaExtension),
                GetNamespaceAttribute(pdfASchemaValueTypePrefix, pdfaSchema),
                GetNamespaceAttribute(pdfAPropertyValueTypePrefix, pdfaProperty));

            var schemaBag = new XElement(pdfaExtension + "schemas",
                new XElement(rdf + "Bag"));

            var individualSchemaContainer = new XElement(rdf + "li", new XAttribute(rdf + "parseType", "Resource"));

            individualSchemaContainer.Add(new XElement(pdfaSchema + "namespaceURI", PdfAIdentificationExtensionNamespace));
            individualSchemaContainer.Add(new XElement(pdfaSchema + "prefix", PdfAIdentificationExtensionPrefix));
            individualSchemaContainer.Add(new XElement(pdfaSchema + "schema", "PDF/A ID Schema"));

            var seqContainer = new XElement(pdfaSchema + "property", new XElement(rdf + "Seq"));

            var seq = seqContainer.Elements().Last();

            seq.Add(GetSchemaPropertyListItem(rdf, pdfaProperty, "part", "Part of PDF/A standard", "internal", "Integer"));
            seq.Add(GetSchemaPropertyListItem(rdf, pdfaProperty, "amd", "Amendment of PDF/A standard"));
            seq.Add(GetSchemaPropertyListItem(rdf, pdfaProperty, "conformance", "Conformance level of PDF/A standard"));

            individualSchemaContainer.Add(seqContainer);

            schemaBag.Elements().Last().Add(individualSchemaContainer);

            pdfaSchemaContainer.Add(schemaBag);

            return pdfaSchemaContainer;
        }

        private static XElement GetSchemaPropertyListItem(XNamespace rdfNs,
            XNamespace pdfaPropertyNs, string name, string description, string category = "internal", string valueType = "Text")
        {
            var li = new XElement(rdfNs + "li", new XAttribute(rdfNs + "parseType", "Resource"));

            li.Add(new XElement(pdfaPropertyNs + "category", category));
            li.Add(new XElement(pdfaPropertyNs + "description", description));
            li.Add(new XElement(pdfaPropertyNs + "name", name));
            li.Add(new XElement(pdfaPropertyNs + "valueType", valueType));

            return li;
        }

        private sealed class SchemaMapper
        {
            public string Name { get; }

            public Func<PdfDocumentBuilder.DocumentInformationBuilder, object?> ValueFunc { get; }

            public SchemaMapper(string name, Func<PdfDocumentBuilder.DocumentInformationBuilder, object?> valueFunc)
            {
                Name = name;
                ValueFunc = valueFunc;
            }
        }

        /// <summary>
        /// Merge multiple System.Xml.Linq.XDocument objects.
        /// Nodes in rdf:Description nodes of XDocuments with higher array index which already occur in rdf:Description nodes of XDocuments
        /// with a lower index won't be inserted. This leads to a simple XML merge, where no duplicate pdf:PDFVersion or pdfaid:conformance
        /// nodes will occur.
        /// </summary>
        private static XDocument MergeXmpXdocuments(params XDocument[] xDocuments)
        {
            XDocument document = new XDocument(xDocuments.FirstOrDefault());
            foreach (XDocument xdocOriginal in xDocuments.Skip(1).Where(doc => doc != null))
            {
                XDocument xdoc = new XDocument(xdocOriginal);
                XElement rdfMainNode = document.Descendants(XNamespace.Get(RdfNamespace) + "RDF").First();
                XElement rdfCurrentNode = xdoc.Descendants(XNamespace.Get(RdfNamespace) + "RDF").First();

                // Remove all children and attributes of rdf:Description which are already existing in the main node
                var existingNames = new HashSet<XName>(
                    rdfMainNode
                        .Descendants(XNamespace.Get(RdfNamespace) + "Description")
                        .SelectMany(d => d.Elements())
                        .Select(e => e.Name));
                var allDescriptions = rdfCurrentNode.Elements().ToList();
                foreach (var description in allDescriptions)
                {
                    description.Elements().Where(x => existingNames.Contains(x.Name)).Remove();
                    description.Attributes().Where(x => existingNames.Contains(x.Name)).Remove();
                }

                rdfMainNode.Add(allDescriptions);
            }
            return document;
        }
    }
}
