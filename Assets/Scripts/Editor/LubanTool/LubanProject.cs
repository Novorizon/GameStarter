using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Novorizon.Luban.Editor
{
    internal sealed class LubanProject
    {
        [Serializable]
        private sealed class SchemaFile
        {
            public string fileName = string.Empty;
            public string type = string.Empty;
        }

        [Serializable]
        private sealed class Target
        {
            public string name = string.Empty;
        }

        [Serializable]
        private sealed class Configuration
        {
            public string dataDir = string.Empty;
            public SchemaFile[] schemaFiles = Array.Empty<SchemaFile>();
            public Target[] targets = Array.Empty<Target>();
        }

        private static readonly StringComparison PathComparison = Path.DirectorySeparatorChar == '\\'
            ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        private readonly Configuration config;

        internal static string Root => Path.GetDirectoryName(Application.dataPath);
        internal string ConfigPath { get; }
        internal string DirectoryPath => Path.GetDirectoryName(ConfigPath);
        internal string DataDirectory => Path.GetFullPath(Path.Combine(DirectoryPath, config.dataDir));
        internal string[] Targets => config.targets?.Select(target => target.name).Where(name => !string.IsNullOrWhiteSpace(name)).ToArray()
            ?? Array.Empty<string>();

        internal LubanProject(string configPath)
        {
            ConfigPath = Resolve(configPath);
            config = JsonUtility.FromJson<Configuration>(File.ReadAllText(ConfigPath));
            if (config == null || string.IsNullOrWhiteSpace(config.dataDir) || !Directory.Exists(DataDirectory))
            {
                throw new InvalidDataException("luban.conf 中的 dataDir 未指向现有目录。");
            }
        }

        internal string NewXmlPath(string table)
        {
            string[] locations = XmlLocations().ToArray();
            string directory = locations.FirstOrDefault(Directory.Exists);
            if (directory != null)
            {
                return Path.Combine(directory, table + ".xml");
            }

            string file = locations.FirstOrDefault(location => File.Exists(location) &&
                Path.GetExtension(location).Equals(".xml", StringComparison.OrdinalIgnoreCase));
            if (file == null)
            {
                throw new InvalidOperationException("请在 luban.conf 的 schemaFiles 中登记 XML 文件或定义目录。");
            }

            return file;
        }

        internal IEnumerable<string> XmlFiles()
        {
            return XmlLocations().SelectMany(path => Directory.Exists(path)
                    ? Directory.EnumerateFiles(path, "*.xml", SearchOption.AllDirectories)
                    : File.Exists(path) && Path.GetExtension(path).Equals(".xml", StringComparison.OrdinalIgnoreCase)
                        ? new[] { path } : Array.Empty<string>())
                .Distinct().OrderBy(path => path, StringComparer.Ordinal);
        }

        internal string ExcelInput(string path, string sheet)
        {
            string absolute = Resolve(path);
            if (!IsBelow(DataDirectory, absolute) || !File.Exists(absolute))
            {
                throw new InvalidOperationException("Excel 必须是 dataDir 目录下已保存的文件。");
            }

            if (!string.IsNullOrEmpty(sheet) && (sheet.Contains("@") || sheet.Contains(",")))
            {
                throw new InvalidOperationException("工作表名称不能包含 @ 或逗号。");
            }

            string relative = Relative(DataDirectory, absolute);
            if (relative.Contains("@") || relative.Contains(","))
            {
                throw new InvalidOperationException("Excel 路径不能包含 @ 或逗号。");
            }

            return string.IsNullOrEmpty(sheet) ? relative : sheet + "@" + relative;
        }

        private IEnumerable<string> XmlLocations()
        {
            return (config.schemaFiles ?? Array.Empty<SchemaFile>()).Where(file =>
                file != null && string.IsNullOrEmpty(file.type) && !string.IsNullOrWhiteSpace(file.fileName))
                .Select(file => Path.GetFullPath(Path.Combine(DirectoryPath, file.fileName)));
        }

        internal static string Resolve(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                throw new ArgumentException("请填写文件或目录路径。");
            }

            return Path.GetFullPath(Path.Combine(Root, path.Trim()));
        }

        internal static string Relative(string directory, string path) => Path.GetRelativePath(directory, path).Replace('\\', '/');

        internal static bool IsBelow(string directory, string path)
        {
            string prefix = Path.GetFullPath(directory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            return path.StartsWith(prefix, PathComparison);
        }
    }
}
