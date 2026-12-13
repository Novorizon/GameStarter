using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Game.Editor
{
    /// <summary>描述可选模块及依赖，并计算先装依赖、后装模块的安装顺序。</summary>
    [Serializable]
    internal sealed class ModuleCatalog
    {
        public ModuleSpec[] modules = Array.Empty<ModuleSpec>();

        /// <summary>校验模块条目，按依赖拓扑顺序生成去重后的安装计划。</summary>
        internal ModuleSpec[] Plan(IEnumerable<string> selection)
        {
            var map = new Dictionary<string, ModuleSpec>(StringComparer.Ordinal);
            foreach (var module in modules)
            {
                if (string.IsNullOrWhiteSpace(module.id) || string.IsNullOrWhiteSpace(module.version) || string.IsNullOrWhiteSpace(module.source))
                {
                    throw new InvalidDataException("Module id, version and source are required.");
                }

                if (!map.TryAdd(module.id, module))
                {
                    throw new InvalidDataException("Duplicate module: " + module.id);
                }
            }
            var result = new List<ModuleSpec>();
            var visiting = new HashSet<string>();
            var visited = new HashSet<string>();
            // 递归访问依赖，使用当前路径检测循环，依赖全部排定后再加入本模块。
            void Visit(string id)
            {
                if (visited.Contains(id))
                {
                    return;
                }

                if (!map.TryGetValue(id, out var module))
                {
                    throw new InvalidDataException("Unknown dependency: " + id);
                }

                if (!visiting.Add(id))
                {
                    throw new InvalidDataException("Circular dependency: " + id);
                }

                foreach (string dependency in module.dependencies ?? Array.Empty<string>())
                {
                    Visit(dependency);
                }

                visiting.Remove(id);
                visited.Add(id);
                result.Add(module);
            }
            foreach (string id in selection)
            {
                Visit(id);
            }

            return result.ToArray();
        }
    }

    /// <summary>可选模块的安装元数据，包括固定版本、依赖、替换项和可选配置入口。</summary>
    [Serializable]
    internal sealed class ModuleSpec
    {
        public string id;
        public string title;
        public string version;
        public string source;
        public string description;
        public string[] dependencies = Array.Empty<string>();
        public string[] replaces = Array.Empty<string>();
        public bool hidden;
        public bool embed;
        public string setupType;
        public string setupMethod;

    }
}
