using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml.Linq;

namespace Novorizon.Luban.Editor
{
    internal enum LubanSchemaAction
    {
        Register,
        SyncFields,
        ChangeInput,
        RemoveTable
    }

    internal sealed class LubanSchema
    {
        internal sealed class TableInfo
        {
            internal string Name { get; }
            internal string Input { get; }
            internal string Sheet => InputSheet(Input);

            internal TableInfo(string name, string input)
            {
                Name = name;
                Input = input;
            }

            internal bool UsesExcel(string relative) => InputPaths(Input).Any(input => SameExcel(InputFile(input), relative));
        }

        private sealed class XmlFile
        {
            internal readonly string Path;
            internal readonly string Original;
            internal readonly XDocument Document;

            internal XmlFile(string path)
            {
                Path = path;
                Original = File.ReadAllText(path);
                Document = XDocument.Parse(Original, LoadOptions.PreserveWhitespace);
            }
        }

        private readonly struct Node
        {
            internal readonly XmlFile File;
            internal readonly XElement Element;

            internal Node(XmlFile file, XElement element)
            {
                File = file;
                Element = element;
            }

            internal string Module => string.Join(".", Element.Ancestors("module").Reverse()
                .Select(module => (string)module.Attribute("name")).Where(name => !string.IsNullOrEmpty(name)));
            internal string Name => (string)Element.Attribute("name");
            internal string FullName => Qualify(Module, Name);
            internal string Input => (string)Element.Attribute("input") ?? string.Empty;
        }

        private readonly string before;
        private readonly string after;
        private readonly string excelPath;
        private readonly DateTime excelWriteTime;
        internal string Path { get; }
        internal string Summary { get; }
        internal bool HasChanges => before != after;

        private LubanSchema(string path, string before, string after, IEnumerable<string> changes, string excelPath = null)
        {
            Path = path;
            this.before = before;
            this.after = after;
            this.excelPath = excelPath;
            excelWriteTime = excelPath == null ? default : File.GetLastWriteTimeUtc(excelPath);
            Summary = LubanProject.Relative(LubanProject.Root, path) + "\n" + string.Join("\n", changes);
        }

        internal static TableInfo[] GetTables(LubanProject project) => Nodes(project.XmlFiles().Select(path => new XmlFile(path)), "table")
            .Select(table => new TableInfo(table.FullName, table.Input)).OrderBy(table => table.Name, StringComparer.Ordinal).ToArray();

        internal static LubanSchema Preview(
            LubanProject project,
            LubanSchemaAction action,
            string excel,
            string sheet,
            string tableName,
            string beanName,
            string key)
        {
            var files = project.XmlFiles().Select(path => new XmlFile(path)).ToArray();
            var tables = Nodes(files, "table");
            var beans = Nodes(files, "bean");
            if (action == LubanSchemaAction.Register)
            {
                return Register(project, tables, beans, excel, sheet, tableName, beanName, key);
            }

            string excelPath = action == LubanSchemaAction.RemoveTable ? null : LubanProject.Resolve(excel);
            var matching = tables.Where(table => table.FullName == tableName).ToArray();
            if (matching.Length != 1)
            {
                throw new InvalidOperationException("无法唯一匹配所选表，请重新选择配置或已登记的表。");
            }

            var table = matching[0];
            var changes = new List<string>();
            XmlFile edited = table.File;
            switch (action)
            {
                case LubanSchemaAction.SyncFields:
                    edited = SyncFields(project, table, tables, beans, excelPath, changes);
                    break;
                case LubanSchemaAction.ChangeInput:
                    string original = SingleInput(table);
                    string newSheet = string.IsNullOrWhiteSpace(sheet) ? InputSheet(original) : sheet.Trim();
                    string newInput = project.ExcelInput(excelPath, newSheet);
                    if (!string.IsNullOrEmpty(newSheet) && !LubanExcel.Sheets(excelPath, false).Contains(newSheet, StringComparer.Ordinal))
                    {
                        throw new InvalidDataException("新 Excel 里没有工作表 " + newSheet + "，请从列表选择。");
                    }

                    if (original != newInput)
                    {
                        table.Element.SetAttributeValue("input", newInput);
                        changes.Add(table.FullName + " 的 input：" + original + " → " + newInput);
                    }
                    break;
                case LubanSchemaAction.RemoveTable:
                    if (table.Element.PreviousNode is XText space && string.IsNullOrWhiteSpace(space.Value))
                    {
                        space.Remove();
                    }

                    table.Element.Remove();
                    changes.Add("移除 " + table.FullName + " 的 <table> 登记。保留源 Excel 和行类型定义。");
                    changes.Add("下次完整导出时同步清理工具已记录的旧产物。");
                    break;
            }

            string after = changes.Count == 0 ? edited.Original : Serialize(edited.Document, edited.Original);
            return new LubanSchema(edited.Path, edited.Original, after, changes.Count == 0 ? new[] { "没有变化。" } : changes, excelPath);
        }

        private static LubanSchema Register(
            LubanProject project,
            Node[] tables,
            Node[] beans,
            string excel,
            string sheet,
            string tableName,
            string beanName,
            string key)
        {
            if (!LubanExcel.IsIdentifier(tableName) || !LubanExcel.IsIdentifier(beanName) || tableName == beanName)
            {
                throw new InvalidDataException("请填写两个不同的 C# 标识符作为表名和行类型。");
            }

            if (tables.Concat(beans).Any(node => node.FullName == tableName || node.FullName == beanName))
            {
                throw new InvalidOperationException("登记里已经存在同名的表或类型。");
            }

            string excelPath = LubanProject.Resolve(excel);
            string input = project.ExcelInput(excelPath, sheet);
            string relative = InputFile(input);
            if (tables.SelectMany(Inputs).Any(existing => SameExcel(InputFile(existing), relative) &&
                (InputSheet(existing).Length == 0 || InputSheet(input).Length == 0 || InputSheet(existing) == InputSheet(input))))
            {
                throw new InvalidOperationException("这个 Excel 输入已经登记。请选择「同步字段」。");
            }

            LubanExcel header = LubanExcel.Read(excelPath, sheet);
            if (!header.Columns.Any(column => column.Name == key))
            {
                throw new InvalidDataException("主键应是 Excel 表头中的一列，例如 id。");
            }

            var bean = new XElement("bean", new XAttribute("name", beanName), header.Columns.Select(CreateField));
            var table = new XElement("table", new XAttribute("name", tableName), new XAttribute("value", beanName),
                new XAttribute("input", input), new XAttribute("index", key));
            var lines = new List<string> { "登记 " + tableName + " ← " + input + "，主键 " + key };
            lines.AddRange(header.Columns.Select(column => "新增字段 " + column.Name + "  " + column.Type));
            string xml = project.NewXmlPath(tableName);
            if (!File.Exists(xml))
            {
                var root = new XElement("module", new XAttribute("name", ""), bean, table);
                return new LubanSchema(xml, null, root + "\n", lines, excelPath);
            }

            var existing = new XmlFile(xml);
            XElement module = existing.Document.Root;
            if (module == null || module.Name != "module" || !string.IsNullOrEmpty((string)module.Attribute("name")))
            {
                throw new InvalidOperationException("请在已登记的无名 XML 模块或单独的定义目录中新增表。");
            }

            if (module.LastNode is XText space && string.IsNullOrWhiteSpace(space.Value))
            {
                space.AddBeforeSelf(new XText("\n    "), bean, new XText("\n    "), table);
            }
            else
            {
                module.Add(new XText("\n    "), bean, new XText("\n    "), table, new XText("\n"));
            }

            return new LubanSchema(xml, existing.Original, Serialize(existing.Document, existing.Original), lines, excelPath);
        }

        private static XmlFile SyncFields(
            LubanProject project,
            Node table,
            Node[] tables,
            Node[] beans,
            string excel,
            List<string> changes)
        {
            string input = SingleInput(table);
            if (!SameExcel(InputFile(input), project.ExcelInput(excel, null)))
            {
                throw new InvalidOperationException("选中的 Excel 与登记里的 input 不一致。请先修改输入路径。");
            }

            var header = LubanExcel.Read(excel, InputSheet(input));
            var candidates = beans.Where(bean => BeanMatches(table, bean)).ToArray();
            if (candidates.Length != 1)
            {
                throw new InvalidOperationException("登记没有唯一的显式 <bean>。请检查 value 或 readSchemaFromFile。");
            }

            var beanNode = candidates[0];
            var bean = beanNode.Element;
            if (bean.Attribute("parent") != null || bean.Elements("bean").Any())
            {
                throw new InvalidOperationException("带继承或子类型的 bean 请在 XML 中维护。");
            }

            var fields = bean.Elements("var").ToDictionary(field => (string)field.Attribute("name"), StringComparer.Ordinal);
            var fieldNames = new HashSet<string>(header.Columns.Select(column => column.Name), StringComparer.Ordinal);
            string index = (string)table.Element.Attribute("index");
            if (index != null && index.Split(',', '+').Any(key => !fieldNames.Contains(key.Trim())))
            {
                throw new InvalidDataException("Excel 缺少现有索引字段。请先确认主键调整。");
            }

            foreach (var column in header.Columns)
            {
                if (!fields.TryGetValue(column.Name, out var field))
                {
                    var added = CreateField(column);
                    if (bean.LastNode is XText whitespace && string.IsNullOrWhiteSpace(whitespace.Value))
                    {
                        whitespace.AddBeforeSelf(new XText(FieldIndent(bean)), added);
                    }
                    else
                    {
                        bean.Add(added);
                    }

                    changes.Add("新增 " + column.Name + "  " + column.Type);
                    continue;
                }

                UpdateField(field, column, header.HasGroups, changes);
            }

            foreach (var field in fields.Where(pair => !fieldNames.Contains(pair.Key)))
            {
                if (field.Value.PreviousNode is XText space && string.IsNullOrWhiteSpace(space.Value))
                {
                    space.Remove();
                }

                field.Value.Remove();
                changes.Add("删除 " + field.Key);
            }

            if (changes.Count > 0 && tables.Count(candidate => BeanMatches(candidate, beanNode)) > 1)
            {
                throw new InvalidOperationException("此 bean 被多张表共用。请先确认其他表的字段，再在 XML 中修改。");
            }

            return beanNode.File;
        }

        private static void UpdateField(XElement field, LubanExcel.Column column, bool syncGroups, List<string> changes)
        {
            string type = (string)field.Attribute("type");
            if (type != column.Type)
            {
                field.SetAttributeValue("type", column.Type);
                changes.Add(column.Name + " 类型：" + type + " → " + column.Type);
            }

            string group = (string)field.Attribute("group") ?? string.Empty;
            if (syncGroups && group != column.Group)
            {
                field.SetAttributeValue("group", column.Group.Length == 0 ? null : column.Group);
                changes.Add(column.Name + " 分组：" + group + " → " + column.Group);
            }
        }

        private static XElement CreateField(LubanExcel.Column column)
        {
            var field = new XElement("var", new XAttribute("name", column.Name), new XAttribute("type", column.Type));
            if (column.Group.Length > 0)
            {
                field.SetAttributeValue("group", column.Group);
            }

            return field;
        }

        private static string FieldIndent(XElement bean)
        {
            var space = bean.Elements("var").FirstOrDefault()?.PreviousNode as XText;
            return space != null && space.Value.Contains("\n") ? space.Value : "\n        ";
        }

        private static Node[] Nodes(IEnumerable<XmlFile> files, string name) => files
            .SelectMany(file => file.Document.Descendants(name).Where(element => element.Parent?.Name == "module").Select(element => new Node(file, element)))
            .ToArray();

        private static string Qualify(string module, string name) => string.IsNullOrEmpty(module) ? name : module + "." + name;

        private static bool BeanMatches(Node table, Node bean)
        {
            string value = (string)table.Element.Attribute("value");
            return value != null && (value == bean.FullName || Qualify(table.Module, value) == bean.FullName);
        }

        private static string[] Inputs(Node table) => InputPaths(table.Input);
        private static string[] InputPaths(string input) => input.Split(',').Select(path => path.Trim().Replace('\\', '/')).ToArray();
        private static string InputFile(string input) => input.Substring(input.IndexOf('@') + 1);
        private static string InputSheet(string input) => input.IndexOf('@') >= 0 ? input.Substring(0, input.IndexOf('@')) : string.Empty;
        private static bool SameExcel(string left, string right) => string.Equals(left, right, System.IO.Path.DirectorySeparatorChar == '\\'
            ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

        private static string SingleInput(Node table)
        {
            string[] inputs = Inputs(table);
            if (inputs.Length != 1 || !System.IO.Path.GetExtension(InputFile(inputs[0])).Equals(".xlsx", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("此登记使用多个输入、目录或其他格式，请在 XML 中维护。");
            }

            return inputs[0];
        }

        private static string Serialize(XDocument document, string original)
        {
            string xml = document.ToString(SaveOptions.DisableFormatting).Replace("\r\n", "\n");
            if (document.Declaration != null)
            {
                xml = document.Declaration + "\n" + xml;
            }

            if (original.EndsWith("\n", StringComparison.Ordinal) && !xml.EndsWith("\n", StringComparison.Ordinal))
            {
                xml += "\n";
            }

            return original.Contains("\r\n") ? xml.Replace("\n", "\r\n") : xml;
        }

        internal void Apply()
        {
            string current = File.Exists(Path) ? File.ReadAllText(Path) : null;
            if (current != before || (excelPath != null && (!File.Exists(excelPath) || File.GetLastWriteTimeUtc(excelPath) != excelWriteTime)))
            {
                throw new IOException("XML 或 Excel 已在预览后变化，请重新预览。");
            }

            string temporary = Path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temporary, after, new UTF8Encoding(false));
                if (before == null)
                {
                    File.Move(temporary, Path);
                }
                else
                {
                    File.Replace(temporary, Path, null);
                }
            }
            finally
            {
                if (File.Exists(temporary))
                {
                    File.Delete(temporary);
                }
            }
        }
    }
}
