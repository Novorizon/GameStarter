using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace Novorizon.Luban.Editor
{
    internal static class LubanPublish
    {
        [Serializable]
        private sealed class Receipt
        {
            public string owner;
            public string[] files;
        }

        [Serializable]
        private sealed class Manifest
        {
            public int version = 1;
            public string format = "bin";
            public ManifestFile[] files;
        }

        [Serializable]
        private sealed class ManifestFile
        {
            public string name;
            public string location;
        }

        private sealed class Change
        {
            internal string Path;
            internal string Source;
            internal string Backup;
        }

        internal static LubanExport.Result Apply(IEnumerable<LubanExport.Output> outputs, string owner, string stage, bool writeManifest)
        {
            var changes = new List<Change>();
            foreach (var output in outputs)
            {
                AddChanges(output, owner, stage, writeManifest, changes);
            }

            if (changes.Count == 0)
            {
                return new LubanExport.Result();
            }

            string assets = System.IO.Path.Combine(LubanProject.Root, "Assets");
            bool codeChanged = changes.Any(change => LubanProject.IsBelow(assets, change.Path) &&
                System.IO.Path.GetExtension(change.Path).Equals(".cs", StringComparison.OrdinalIgnoreCase));
            int assetChanges = changes.Count(change => LubanProject.IsBelow(assets, change.Path) &&
                !change.Path.EndsWith(".meta", StringComparison.OrdinalIgnoreCase));
            Backup(changes, stage);
            AssetDatabase.StartAssetEditing();
            try
            {
                Commit(changes);
                if (codeChanged)
                {
                    LubanCompilation.Expect();
                }
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
            }

            return new LubanExport.Result { ChangedFiles = assetChanges };
        }

        private static void AddChanges(LubanExport.Output output, string owner, string stage, bool writeManifest, List<Change> changes)
        {
            if (!Directory.Exists(output.Stage))
            {
                throw new IOException("Luban 未产生预期的输出目录：" + output.Stage);
            }

            var files = Directory.EnumerateFiles(output.Stage, "*" + output.Extension, SearchOption.AllDirectories)
                .Select(path => LubanProject.Relative(output.Stage, path)).OrderBy(path => path, StringComparer.Ordinal).ToArray();
            if ((output.Extension == ".cs" && files.Length == 0) ||
                files.Any(file => new FileInfo(Path.Combine(output.Stage, file)).Length == 0))
            {
                throw new InvalidDataException("Luban 生成的 " + output.Extension + " 文件为空。");
            }

            string relative = LubanProject.Relative(LubanProject.Root, output.Destination);
            string registry = Path.Combine(LubanProject.Root, "Library", "LubanEditor", "Outputs", PathKey(relative) + ".json");
            Receipt receipt = File.Exists(registry) ? JsonUtility.FromJson<Receipt>(File.ReadAllText(registry)) : null;
            if (receipt != null && receipt.owner != owner)
            {
                throw new InvalidOperationException(relative + " 已由另一份 Luban 配置或目标管理。请选择独立输出目录。\n" + receipt.owner);
            }

            var previous = new HashSet<string>(receipt?.files ?? Array.Empty<string>(), StringComparer.OrdinalIgnoreCase);
            string manifestPath = Path.Combine(output.Destination, "manifest.json");
            if (output.Extension == ".bytes" && writeManifest)
            {
                AddPreviousBinaryFiles(output, manifestPath, previous);
                string manifestSource = Path.Combine(output.Stage, "manifest.json");
                var manifest = new Manifest
                {
                    files = files.Select(file => new ManifestFile
                    {
                        name = file.Substring(0, file.Length - ".bytes".Length),
                        location = relative + "/" + file
                    }).ToArray()
                };
                File.WriteAllText(manifestSource, JsonUtility.ToJson(manifest, true) + "\n", new UTF8Encoding(false));
                files = files.Append("manifest.json").ToArray();
            }

            var current = new HashSet<string>(files, StringComparer.OrdinalIgnoreCase);
            foreach (string file in files)
            {
                string path = OutputFile(output.Destination, file);
                if (output.Extension == ".cs" && !previous.Contains(file) && File.Exists(path) &&
                    !File.ReadAllText(path).Contains("<auto-generated>"))
                {
                    throw new IOException("输出路径上有手写 C# 文件：" + path);
                }

                AddIfChanged(changes, path, OutputFile(output.Stage, file));
            }

            foreach (string stale in previous.Where(file => !current.Contains(file)))
            {
                if (!Path.GetExtension(stale).Equals(output.Extension, StringComparison.OrdinalIgnoreCase) &&
                    !(output.Extension == ".bytes" && stale == "manifest.json"))
                {
                    throw new IOException("导出记录包含非生成文件：" + stale);
                }

                string path = OutputFile(output.Destination, stale);
                AddIfChanged(changes, path, null);
                AddIfChanged(changes, path + ".meta", null);
            }

            string record = Path.Combine(stage, Path.GetFileName(registry));
            File.WriteAllText(record, JsonUtility.ToJson(new Receipt { owner = owner, files = files }, true), new UTF8Encoding(false));
            AddIfChanged(changes, registry, record);
        }

        private static void AddPreviousBinaryFiles(LubanExport.Output output, string manifestPath, HashSet<string> previous)
        {
            if (!File.Exists(manifestPath))
            {
                return;
            }

            var manifest = JsonUtility.FromJson<Manifest>(File.ReadAllText(manifestPath));
            if (manifest?.files == null || manifest.version != 1 || manifest.format != "bin")
            {
                return;
            }

            string prefix = LubanProject.Relative(LubanProject.Root, output.Destination) + "/";
            foreach (var entry in manifest.files)
            {
                string location = entry?.location;
                if (location != null && location.StartsWith(prefix, StringComparison.Ordinal) &&
                    location.EndsWith(".bytes", StringComparison.OrdinalIgnoreCase))
                {
                    previous.Add(location.Substring(prefix.Length));
                }
            }
        }

        private static string OutputFile(string directory, string file)
        {
            string path = Path.GetFullPath(Path.Combine(directory, file));
            if (!LubanProject.IsBelow(directory, path))
            {
                throw new IOException("输出文件超出了指定目录：" + file);
            }

            return path;
        }

        private static string PathKey(string path)
        {
            using var hash = SHA256.Create();
            if (Path.DirectorySeparatorChar == '\\')
            {
                path = path.ToUpperInvariant();
            }

            return BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(path))).Replace("-", string.Empty);
        }

        private static void AddIfChanged(List<Change> changes, string path, string source)
        {
            for (string current = path; current != null && LubanProject.IsBelow(LubanProject.Root, current); current = Path.GetDirectoryName(current))
            {
                if ((File.Exists(current) || Directory.Exists(current)) && (File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                {
                    throw new IOException("请选择实际输出目录，路径经过符号链接或 junction：" + current);
                }
            }

            bool exists = File.Exists(path);
            if (source == null ? exists : !exists || !SameContents(path, source))
            {
                changes.Add(new Change { Path = path, Source = source });
            }
        }

        private static bool SameContents(string left, string right)
        {
            using var first = File.OpenRead(left);
            using var second = File.OpenRead(right);
            if (first.Length != second.Length)
            {
                return false;
            }

            using var hash = SHA256.Create();
            return hash.ComputeHash(first).SequenceEqual(hash.ComputeHash(second));
        }

        private static void Backup(IReadOnlyList<Change> changes, string stage)
        {
            string backupDirectory = Path.Combine(stage, "Backup");
            Directory.CreateDirectory(backupDirectory);
            for (int index = 0; index < changes.Count; index++)
            {
                var change = changes[index];
                if (File.Exists(change.Path))
                {
                    change.Backup = Path.Combine(backupDirectory, index.ToString());
                    File.Copy(change.Path, change.Backup);
                }
            }
        }

        private static void Commit(List<Change> changes)
        {
            int attempted = 0;
            try
            {
                foreach (var change in changes)
                {
                    attempted++;
                    Write(change.Path, change.Source);
                }
            }
            catch (Exception error)
            {
                var errors = new List<Exception> { error };
                for (int index = attempted - 1; index >= 0; index--)
                {
                    var change = changes[index];
                    try
                    {
                        Write(change.Path, change.Backup);
                    }
                    catch (Exception recovery)
                    {
                        errors.Add(new IOException("恢复失败：" + change.Path + "，备份：" + change.Backup, recovery));
                    }
                }

                if (errors.Count > 1)
                {
                    throw new AggregateException("同步失败，部分备份需要手动恢复。", errors);
                }

                throw;
            }
        }

        private static void Write(string path, string source)
        {
            if (source == null)
            {
                File.Delete(path);
                return;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.Copy(source, path, true);
        }
    }
}
