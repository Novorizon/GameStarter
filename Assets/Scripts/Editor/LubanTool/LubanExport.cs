using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Novorizon.Luban.Editor
{
    [Flags]
    internal enum LubanFormat
    {
        Binary = 1,
        Json = 2,
        CSharp = 4
    }

    internal sealed class LubanExport
    {
        internal sealed class Output
        {
            internal readonly string Destination;
            internal readonly string Stage;
            internal readonly string Extension;

            internal Output(string path, string stage, string extension)
            {
                Destination = LubanProject.Resolve(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                if (!LubanProject.IsBelow(Path.Combine(LubanProject.Root, "Assets"), Destination) ||
                    !LubanProject.Relative(LubanProject.Root, Destination).StartsWith("Assets/", StringComparison.Ordinal))
                {
                    throw new ArgumentException("请选择 Assets 内的专用输出目录：" + path);
                }

                Stage = stage;
                Extension = extension;
            }
        }

        internal sealed class Result
        {
            internal string Log;
            internal int ChangedFiles;
        }

        internal string Conf;
        internal string Target = "client";
        internal LubanFormat Format;
        internal bool JsonCode;
        internal string BinaryPath;
        internal string JsonPath;
        internal string CodePath;
        internal string JsonCodePath;
        internal bool WriteManifest;

        internal async Task<Result> RunAsync(bool validateOnly)
        {
            var project = new LubanProject(Conf);
            string dll = FindLocalLuban();

            if (!project.Targets.Contains(Target, StringComparer.Ordinal))
            {
                throw new InvalidOperationException("目标应是 luban.conf 中的名称：" + string.Join("、", project.Targets));
            }

            var args = new[] { dll, "--conf", project.ConfigPath, "-t", Target, "--validationFailAsError" };
            if (validateOnly)
            {
                string validation = await InvokeAsync(args.Concat(new[] { "-f", "-x", "outputSaver=null" }), project.DirectoryPath);
                return new Result { Log = validation };
            }

            string stageRoot = Path.Combine(LubanProject.Root, "Library", "LubanEditor", "Stage");
            string stage = Path.Combine(stageRoot, Guid.NewGuid().ToString("N"));
            var outputs = new List<Output>();
            Output binaries = Format.HasFlag(LubanFormat.Binary) ? AddOutput(outputs, BinaryPath, Path.Combine(stage, "Bin"), ".bytes") : null;
            Output jsonFiles = Format.HasFlag(LubanFormat.Json) ? AddOutput(outputs, JsonPath, Path.Combine(stage, "Json"), ".json") : null;
            Output code = Format.HasFlag(LubanFormat.CSharp)
                ? AddOutput(outputs, JsonCode ? JsonCodePath : CodePath, Path.Combine(stage, "Code"), ".cs") : null;
            if (outputs.Count == 0)
            {
                throw new InvalidOperationException("请至少选择一种导出产物。");
            }

            Output binaryCode = JsonCode ? null : code;
            Output jsonCode = JsonCode ? code : null;
            var log = new StringBuilder();
            bool keepRecovery = false;
            try
            {
                Directory.CreateDirectory(stage);
                if (binaries != null || binaryCode != null)
                {
                    log.AppendLine(await GenerateAsync(args, project.DirectoryPath, "bin", binaries, "cs-bin", binaryCode));
                }

                if (jsonFiles != null || jsonCode != null)
                {
                    log.AppendLine(await GenerateAsync(args, project.DirectoryPath, "json", jsonFiles, "cs-simple-json", jsonCode));
                }

                string owner = LubanProject.Relative(LubanProject.Root, project.ConfigPath) + " | " + Target;
                var result = LubanPublish.Apply(outputs, owner, stage, WriteManifest);
                result.Log = log.ToString();
                return result;
            }
            catch (AggregateException)
            {
                keepRecovery = true;
                throw;
            }
            catch (Exception error)
            {
                throw new InvalidOperationException(log.ToString() + error.Message, error);
            }
            finally
            {
                if (!keepRecovery)
                {
                    try
                    {
                        if (LubanProject.IsBelow(stageRoot, stage) && Directory.Exists(stage))
                        {
                            Directory.Delete(stage, true);
                        }
                    }
                    catch (IOException)
                    {
                        // Temporary output can be removed later. Formal output has already been resolved.
                    }
                    catch (UnauthorizedAccessException)
                    {
                    }
                }
            }
        }

        private static string FindLocalLuban()
        {
            string tool = LubanProject.Resolve("Tools/Luban/Luban.dll");
            if (File.Exists(tool))
            {
                return tool;
            }

            string cache = LubanProject.Resolve("Library/Novorizon/Luban");
            string cached = Directory.Exists(cache)
                ? Directory.EnumerateFiles(cache, "Luban.dll", SearchOption.AllDirectories)
                    .OrderBy(path => path, StringComparer.Ordinal).LastOrDefault()
                : null;
            return cached ?? throw new FileNotFoundException("找不到 Luban.dll。已检查 Tools/Luban 和 Library/Novorizon/Luban。");
        }

        private static Task<string> GenerateAsync(string[] commonArgs, string directory, string dataFormat, Output data, string codeFormat, Output code)
        {
            var args = new List<string>(commonArgs);
            if (code != null)
            {
                args.AddRange(new[] { "-c", codeFormat, "-x", "outputCodeDir=" + code.Stage });
            }

            if (data == null)
            {
                args.Add("-f");
            }
            else
            {
                args.AddRange(new[] { "-d", dataFormat, "-x", "outputDataDir=" + data.Stage });
                if (dataFormat == "bin")
                {
                    args.AddRange(new[] { "-x", "bin.fileExt=bytes" });
                }
            }

            return InvokeAsync(args, directory);
        }

        private static Output AddOutput(List<Output> outputs, string path, string stage, string extension)
        {
            var output = new Output(path, stage, extension);
            if (outputs.Any(other => other.Destination.Equals(output.Destination, StringComparison.OrdinalIgnoreCase) ||
                LubanProject.IsBelow(other.Destination, output.Destination) || LubanProject.IsBelow(output.Destination, other.Destination)))
            {
                throw new ArgumentException("数据和代码的输出目录必须独立。");
            }

            outputs.Add(output);
            return output;
        }

        private static Task<string> InvokeAsync(IEnumerable<string> args, string workingDirectory)
        {
            string arguments = string.Join(" ", args.Select(Quote));
            return Task.Run(async () =>
            {
                var info = new ProcessStartInfo("dotnet")
                {
                    Arguments = arguments,
                    WorkingDirectory = workingDirectory,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    StandardOutputEncoding = Encoding.UTF8,
                    StandardErrorEncoding = Encoding.UTF8
                };
                using var process = Process.Start(info) ?? throw new InvalidOperationException("无法启动 dotnet。");
                Task<string> output = process.StandardOutput.ReadToEndAsync();
                Task<string> errors = process.StandardError.ReadToEndAsync();
                process.WaitForExit();
                string log = "dotnet " + arguments + "\n" + await output + await errors;
                if (process.ExitCode != 0)
                {
                    throw new InvalidOperationException("Luban 退出码：" + process.ExitCode + "\n" + log);
                }

                return log;
            });
        }

        private static string Quote(string argument)
        {
            var quoted = new StringBuilder("\"");
            int slashes = 0;
            foreach (char character in argument)
            {
                if (character == '\\')
                {
                    slashes++;
                    continue;
                }

                quoted.Append('\\', character == '"' ? slashes * 2 + 1 : slashes).Append(character);
                slashes = 0;
            }

            return quoted.Append('\\', slashes * 2).Append('"').ToString();
        }
    }
}
