using System.IO.Compression;
using System.Xml;
using System.Xml.Linq;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;

internal record Passage(string Locator, string Text, int? Page = null);

internal static class Extraction
{
    public static Passage[] Read(string name, byte[] content)
    {
        List<Passage> output = [];
        void Add(string location, string text, int? page = null)
        {
            text = text.Trim();
            for (int start = 0; start < text.Length; start += 1000)
            {
                if (output.Count >= 500) throw new InvalidDataException();
                var end = Math.Min(text.Length, start + 1150);
                output.Add(new(location, text[start..end], page));
                if (end == text.Length) break;
            }
        }

        if (name.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
        {
            using var pdf = PdfDocument.Open(content);
            if (pdf.NumberOfPages > 250) throw new InvalidDataException();
            foreach (var page in pdf.GetPages())
                Add($"Page {page.Number}", ContentOrderTextExtractor.GetText(page), page.Number);
        }
        else
        {
            using var zip = new ZipArchive(new MemoryStream(content));
            if (zip.Entries.Count > 2000 || zip.Entries.Sum(e => e.Length) > 40_000_000 ||
                zip.Entries.Any(e => e.Name.Equals("vbaProject.bin", StringComparison.OrdinalIgnoreCase)))
                throw new InvalidDataException();
            XDocument Xml(string path)
            {
                using var stream = (zip.GetEntry(path) ?? throw new InvalidDataException()).Open();
                using var reader = XmlReader.Create(stream, new XmlReaderSettings
                {
                    DtdProcessing = DtdProcessing.Prohibit,
                    XmlResolver = null,
                    MaxCharactersInDocument = 20_000_000
                });
                return XDocument.Load(reader);
            }
            if (name.EndsWith(".docx", StringComparison.OrdinalIgnoreCase))
            {
                XNamespace w = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
                int n = 0;
                string heading = "";
                foreach (var paragraph in Xml("word/document.xml").Descendants(w + "p"))
                {
                    n++;
                    var text = string.Concat(paragraph.Descendants(w + "t").Select(t => t.Value)).Trim();
                    if (text.Length == 0) continue;
                    var style = (string?)paragraph.Element(w + "pPr")?.Element(w + "pStyle")?.Attribute(w + "val");
                    if (style?.StartsWith("Heading", StringComparison.OrdinalIgnoreCase) == true)
                        heading = text[..Math.Min(160, text.Length)] + " — ";
                    Add($"Paragraph {n}", heading.Length > 0 && !heading.StartsWith(text) ? heading + text : text);
                }
            }
            else
            {
                XNamespace x = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
                XNamespace r = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
                string Text(XElement element) => string.Concat(element.Descendants(x + "t").Select(t => t.Value));
                var strings = zip.GetEntry("xl/sharedStrings.xml") == null ? [] :
                    Xml("xl/sharedStrings.xml").Descendants(x + "si").Select(Text).ToArray();
                var paths = Xml("xl/_rels/workbook.xml.rels").Root!.Elements()
                    .Where(e => (string?)e.Attribute("TargetMode") != "External")
                    .ToDictionary(e => e.Attribute("Id")!.Value, e => e.Attribute("Target")!.Value);
                foreach (var sheet in Xml("xl/workbook.xml").Descendants(x + "sheet"))
                {
                    if (((string?)sheet.Attribute("state") ?? "visible") != "visible") continue;
                    var target = paths[sheet.Attribute(r + "id")!.Value];
                    var path = target.StartsWith('/') ? target[1..] : "xl/" + target;
                    if (!path.StartsWith("xl/worksheets/", StringComparison.Ordinal)) continue;
                    Dictionary<string, string> header = [];
                    int rowNumber = 0;
                    foreach (var row in Xml(path).Descendants(x + "row"))
                    {
                        rowNumber = (int?)row.Attribute("r") ?? rowNumber + 1;
                        if ((bool?)row.Attribute("hidden") == true) continue;
                        Dictionary<string, string> cells = [];
                        foreach (var cell in row.Elements(x + "c"))
                        {
                            var col = new string(((string?)cell.Attribute("r") ?? "").TakeWhile(char.IsLetter).ToArray());
                            var value = cell.Element(x + "v")?.Value ?? "";
                            value = (string?)cell.Attribute("t") switch
                            {
                                "s" => strings[int.Parse(value)],
                                "inlineStr" => Text(cell),
                                _ => value
                            };
                            if (value.Length > 0) cells[col] = value;
                        }
                        if (cells.Count == 0) continue;
                        var label = sheet.Attribute("name")!.Value;
                        var text = string.Join(" | ", cells.Select(c => header.GetValueOrDefault(c.Key, c.Key) + ": " + c.Value));
                        Add($"{label} · Row {rowNumber}", label + " — " + text);
                        if (header.Count == 0) header = cells;
                    }
                }
            }
        }
        return output.ToArray();
    }
}
