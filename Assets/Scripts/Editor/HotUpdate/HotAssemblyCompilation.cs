using System;
using System.Collections.Generic;
using System.IO;
using dnlib.DotNet;
using HybridCLR.Commands;
using UnityEditor;
using UnityEngine;

namespace Game.Framework.HotUpdate.Editor
{
    // A failed Unity compilation must never make a previous DLL look like a new patch.
    /// <summary>提供Hot 程序集编译的实现。</summary>
    internal sealed class HotAssemblyCompilation : IDisposable
    {
        public string OutputPath { get; }

        public HotAssemblyCompilation()
        {
            OutputPath = Path.GetFullPath(Path.Combine("Library", "NovorizonHotUpdate", "Compile", Guid.NewGuid().ToString("N")));
        }

        public bool Compile(BuildTarget target, IReadOnlyList<string> assemblies)
        {
            Directory.CreateDirectory(OutputPath);
            CompileDllCommand.CompileDll(OutputPath, target, false);
            return ValidateOutput(OutputPath, assemblies);
        }

        /// <summary>清空默认值输出。</summary>
        internal static bool ClearDefaultOutput(string path)
        {
            string root = Path.GetFullPath("Library") + Path.DirectorySeparatorChar;
            if (!Path.GetFullPath(path).StartsWith(root, StringComparison.OrdinalIgnoreCase))
            {
                Debug.LogError("HybridCLR compilation output must be beneath the project Library folder.");
                return false;
            }
            if (Directory.Exists(path))
            {
                Directory.Delete(path, true);
            }
            return true;
        }

        /// <summary>验证输出。</summary>
        internal static bool ValidateOutput(string path, IReadOnlyList<string> assemblies)
        {
            foreach (string name in assemblies)
            {
                string file = Path.Combine(path, name + ".dll");
                if (!File.Exists(file))
                {
                    Debug.LogError("Compilation did not produce " + name + ".dll. Check Unity compiler errors.");
                    return false;
                }
                using var module = ModuleDefMD.Load(File.ReadAllBytes(file));
                if (module.Assembly == null || module.Assembly.Name.ToString() != name)
                {
                    Debug.LogError("Compiled DLL identity does not match " + name + ".");
                    return false;
                }
            }
            return true;
        }

        /// <summary>结束Hot 程序集编译对相关资源的持有，并执行该类型的清理流程。</summary>
        public void Dispose()
        {
            if (Directory.Exists(OutputPath))
            {
                Directory.Delete(OutputPath, true);
            }
        }
    }
}
