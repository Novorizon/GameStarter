using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Novorizon.Luban.Editor
{
    internal sealed class LubanExcel
    {
        internal sealed class Column
        {
            internal string Name;
            internal string Type;
            internal string Group;
        }

        private static readonly XNamespace SheetNamespace = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        private static readonly XNamespace OfficeRelationships = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        private static readonly XNamespace PackageRelationships = "http://schemas.openxmlformats.org/package/2006/relationships";
        private static readonly Regex Identifier = new Regex("^[A-Za-z_][A-Za-z0-9_]*$");
        internal IReadOnlyList<Column> Columns { get; }
        internal bool HasGroups { get; }

        private LubanExcel(IReadOnlyList<Column> columns, bool hasGroups)
        {
            Columns = columns;
            HasGroups = hasGroups;
        }

        internal static bool IsIdentifier(string name) => !string.IsNullOrEmpty(name) && Identifier.IsMatch(name);

        internal static LubanExcel Read(string path, string requestedSheet)
        {
            var headers = ReadHeaders(path, requestedSheet);
            if (headers.Count != 1)
            {
                throw new InvalidDataException(headers.Count == 0 ? "找不到带 ##var 表头的工作表。" :
                    "工作簿有多个 Luban 工作表，请选择要登记的工作表。");
            }

            var selected = headers[0];
            return Parse(selected.Name, selected.Rows);
        }

        internal static string[] Sheets(string path, bool requireHeader = true)
        {
            if (requireHeader)
            {
                return ReadHeaders(path, null).Select(header => header.Name).ToArray();
            }

            using var file = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var zip = new ZipArchive(file, ZipArchiveMode.Read);
            return WorkbookSheets(zip).Select(sheet => (string)sheet.Attribute("name")).ToArray();
        }

        private static IEnumerable<XElement> WorkbookSheets(ZipArchive zip) =>
            Load(zip.GetEntry("xl/workbook.xml")).Descendants(SheetNamespace + "sheet");

        private static List<(string Name, List<Dictionary<int, string>> Rows)> ReadHeaders(string path, string requestedSheet)
        {
            if (!Path.GetExtension(path).Equals(".xlsx", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException("字段同步支持 .xlsx 工作簿。");
            }

            using var file = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var zip = new ZipArchive(file, ZipArchiveMode.Read);
            XDocument relationships = Load(zip.GetEntry("xl/_rels/workbook.xml.rels"));
            var sharedStrings = zip.GetEntry("xl/sharedStrings.xml");
            string[] strings = sharedStrings == null ? Array.Empty<string>() : Load(sharedStrings).Root
                .Elements(SheetNamespace + "si").Select(Text).ToArray();
            var found = new List<(string Name, List<Dictionary<int, string>> Rows)>();
            foreach (XElement sheet in WorkbookSheets(zip))
            {
                string name = (string)sheet.Attribute("name");
                if (!string.IsNullOrEmpty(requestedSheet) && name != requestedSheet)
                {
                    continue;
                }

                string id = (string)sheet.Attribute(OfficeRelationships + "id");
                string target = (string)relationships.Root.Elements(PackageRelationships + "Relationship")
                    .Single(element => (string)element.Attribute("Id") == id).Attribute("Target");
                string entry = new Uri(new Uri("file:///xl/workbook.xml"), target).AbsolutePath.TrimStart('/');
                var rows = ReadHeader(zip.GetEntry(Uri.UnescapeDataString(entry)), strings);
                if (rows.Any(row => Value(row, 1) == "##var"))
                {
                    found.Add((name, rows));
                }
            }

            return found;
        }

        private static List<Dictionary<int, string>> ReadHeader(ZipArchiveEntry entry, string[] strings)
        {
            var rows = new List<Dictionary<int, string>>();
            foreach (XElement row in Load(entry).Descendants(SheetNamespace + "row"))
            {
                var values = new Dictionary<int, string>();
                foreach (XElement cell in row.Elements(SheetNamespace + "c"))
                {
                    int column = ColumnNumber((string)cell.Attribute("r"));
                    string value = cell.Element(SheetNamespace + "v")?.Value ?? string.Empty;
                    switch ((string)cell.Attribute("t"))
                    {
                        case "s":
                            value = strings[int.Parse(value, CultureInfo.InvariantCulture)];
                            break;
                        case "inlineStr":
                            value = Text(cell);
                            break;
                    }

                    if (!string.IsNullOrWhiteSpace(value))
                    {
                        values.Add(column, value.Trim());
                    }
                }

                if (!Value(values, 1).StartsWith("##", StringComparison.Ordinal))
                {
                    break;
                }

                rows.Add(values);
            }

            return rows;
        }

        private static LubanExcel Parse(string sheet, List<Dictionary<int, string>> rows)
        {
            var names = rows.Where(row => Value(row, 1) == "##var").ToArray();
            var types = rows.Where(row => Value(row, 1) == "##type").ToArray();
            var groups = rows.FirstOrDefault(row => Value(row, 1) == "##group");
            if (names.Length != 1 || types.Length != 1 || rows.Any(row => Value(row, 1) is "##+" or "##column" or "##vertical"))
            {
                throw new InvalidDataException(sheet + " 需要各一行 ##var 和 ##type。多层表头、纵表和多行字段请维护 XML。");
            }

            var columns = new List<Column>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var pair in names[0].OrderBy(pair => pair.Key).Where(pair => pair.Key > 1 && !pair.Value.StartsWith("#", StringComparison.Ordinal)))
            {
                string name = pair.Value.Split('#')[0].Trim();
                string type = Value(types[0], pair.Key);
                if (!IsIdentifier(name) || !seen.Add(name) || string.IsNullOrEmpty(type))
                {
                    throw new InvalidDataException(sheet + " 的字段名无效、重复或缺少类型。请检查列 " + pair.Key + "（" + pair.Value + "）。");
                }

                columns.Add(new Column { Name = name, Type = type, Group = Value(groups, pair.Key) });
            }

            if (columns.Count == 0)
            {
                throw new InvalidDataException(sheet + " 的表头没有可同步的字段。");
            }

            return new LubanExcel(columns, groups != null);
        }

        private static XDocument Load(ZipArchiveEntry entry)
        {
            if (entry == null)
            {
                throw new InvalidDataException("工作簿缺少必需的 XLSX 部件。");
            }

            using var stream = entry.Open();
            return XDocument.Load(stream);
        }

        private static string Text(XElement element) => string.Concat(element.Descendants(SheetNamespace + "t").Select(text => text.Value));

        private static string Value(Dictionary<int, string> row, int column)
        {
            return row != null && row.TryGetValue(column, out string value) ? value : string.Empty;
        }

        private static int ColumnNumber(string address)
        {
            int number = 0;
            foreach (char character in address ?? string.Empty)
            {
                if (character < 'A' || character > 'Z')
                {
                    break;
                }

                number = number * 26 + character - 'A' + 1;
            }

            if (number == 0)
            {
                throw new InvalidDataException("工作簿中有无效的单元格地址。");
            }

            return number;
        }
    }
}
