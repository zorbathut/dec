using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace Dec
{
    internal static class UtilXml
    {
        internal static int LineNumber(this XObject node)
        {
            if (!(node is IXmlLineInfo lineinfo))
            {
                return 0;
            }

            int line = lineinfo.LineNumber;

            // A text node starts right after the previous tag, usually on the line before its first visible character; that character's line is the useful one.
            if (node is XText text)
            {
                string value = text.Value;
                for (int i = 0; i < value.Length && char.IsWhiteSpace(value[i]); ++i)
                {
                    if (value[i] == '\n')
                    {
                        ++line;
                    }
                }
            }

            return line;
        }

        // elementsScanned falls short of the child count only when the search stops at a duplicate.
        internal static XElement ElementNamed(this XElement root, string name, Context context, out int elementsScanned)
        {
            // this is basically SingleOrDefaultChecked with an inline error message, which proved difficult to get the right way
            // A plain loop rather than a Where, which would add a closure and a second iterator on every field a Record() reads.
            XElement result = null;
            elementsScanned = 0;

            foreach (var element in root.Elements())
            {
                ++elementsScanned;
                if (element.Name.LocalName != name)
                {
                    continue;
                }

                if (result == null)
                {
                    result = element;
                }
                else
                {
                    Dbg.Err($"{context}: Multiple items named `{name}` found when only one is expected");

                    // no point in continuing
                    break;
                }
            }

            return result;
        }

        internal static XElement ElementNamedWithFallback(this XElement root, string name, Context context, string errorPrefix)
        {
            var result = ElementNamed(root, name, context, out _);
            if (result != null)
            {
                // yay
                return result;
            }

            // check to see if we have a case-insensitive match
            result = root.Elements().Where(child => string.Compare(child.Name.LocalName, name, true) == 0).FirstOrDefault();
            if (result != null)
            {
                Dbg.Err($"{context}: {errorPrefix}; falling back on `{result.Name.LocalName}`, which is not the right case!");
                return result;
            }

            if (root.Elements().Any())
            {
                Dbg.Err($"{context}: {errorPrefix}; options include [{string.Join(", ", root.Elements().Select(child => child.Name.LocalName))}]");
                return null;
            }
            else
            {
                Dbg.Err($"{context}: {errorPrefix}; no elements to use");
                return null;
            }
        }

        // All of the element's own text, CDATA included, joined across the comments and child elements that split it; null when it has none.
        internal static string GetText(this XElement element)
        {
            if (element == null)
            {
                return null;
            }

            string first = null;
            StringBuilder joined = null;
            for (var node = element.FirstNode; node != null; node = node.NextNode)
            {
                if (!(node is XText text))
                {
                    continue;
                }

                if (first == null)
                {
                    first = text.Value;
                }
                else
                {
                    joined = joined ?? new StringBuilder(first);
                    joined.Append(text.Value);
                }
            }

            return joined?.ToString() ?? first;
        }

        // Checks every text node, not just the first: a comment can split indentation from real text.
        internal static bool HasNonWhitespaceText(this XElement element)
        {
            // Walked by hand rather than through Nodes(), since this runs for every element a read parses.
            for (var node = element.FirstNode; node != null; node = node.NextNode)
            {
                if (node is XText text && !string.IsNullOrWhiteSpace(text.Value))
                {
                    return true;
                }
            }

            return false;
        }

        // XDocument.ToString's default NewLineHandling.Replace rewrites a \r in text as a newline; Entitize writes it as &#xD; so it reads back as \r, and leaves \n as it is. On Windows that leaves a \n inside a value bare while indentation uses \r\n, which reads back the same as anywhere else.
        internal static string ToStringEntitized(this XDocument doc, bool indent)
        {
            var settings = new XmlWriterSettings
            {
                OmitXmlDeclaration = true,
                Indent = indent,
                NewLineHandling = NewLineHandling.Entitize,
            };

            using (var text = new StringWriter(CultureInfo.InvariantCulture))
            {
                using (var writer = XmlWriter.Create(text, settings))
                {
                    // Node by node, as ToString does; XDocument.WriteTo would also demand a root element.
                    foreach (var node in doc.Nodes())
                    {
                        node.WriteTo(writer);
                    }
                }

                return text.ToString();
            }
        }

        internal static XDocument ParseSafely(System.IO.TextReader input, string identifier)
        {
            var settings = new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null,
                IgnoreWhitespace = false,
            };

            using (var reader = XmlReader.Create(input, settings))
            {
                // this may be a second layer of culture info scoping, but I'll live with it for now
                using (var _ = new CultureInfoScope(Config.CultureInfo))
                {
                    try
                    {
                        return XDocument.Load(reader, LoadOptions.SetLineInfo);
                    }
                    catch (System.Xml.XmlException e)
                    {
                        Dbg.Err($"{identifier}: Malformed XML: {e.Message}");
                        return null;
                    }
                }
            }
        }
    }
}
