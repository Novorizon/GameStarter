using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Game.Framework.HotUpdate.Editor
{
    // Build-time graph, independent of Unity's assembly representation for deterministic validation.
    /// <summary>提供程序集计划的实现。</summary>
    public static class AssemblyPlan
    {
        /// <summary>根据传入参数取得指令。</summary>
        public static string[] Order(IReadOnlyDictionary<string, string[]> dependencies, string entry)
        {
            if (!dependencies.ContainsKey(entry))
            {
                Debug.LogError("Entry assembly is outside the hot update folder: " + entry);
                return null;
            }

            var states = new Dictionary<string, int>(StringComparer.Ordinal);
            var ordered = new List<string>();
            // 遍历程序集计划。
            bool Visit(string name)
            {
                if (states.TryGetValue(name, out int state))
                {
                    if (state == 1)
                    {
                        Debug.LogError("Circular hot update assembly dependency: " + name);
                        return false;
                    }

                    return true;
                }
                states[name] = 1;
                foreach (string dependency in dependencies[name].Where(dependencies.ContainsKey).OrderBy(n => n, StringComparer.Ordinal))
                {
                    if (!Visit(dependency))
                    {
                        return false;
                    }
                }

                states[name] = 2;
                ordered.Add(name);
                return true;
            }
            foreach (string name in dependencies.Keys.OrderBy(n => n, StringComparer.Ordinal))
            {
                if (!Visit(name))
                {
                    return null;
                }
            }

            return ordered.ToArray();
        }
    }
}
