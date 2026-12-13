using System;
using System.Linq;
using UnityEditor;

namespace Game.Framework.Analytics.Editor
{
    /// <summary>提供统计 SDK 配置的实现。</summary>
    public static class AnalyticsSdkSetup
    {
        /// <summary>检查厂商程序集已导入，再为当前构建目标添加编译符号。</summary>
        public static void EnableInstalled(string assembly, string symbol)
        {
            if (!AppDomain.CurrentDomain.GetAssemblies().Any(value => value.GetName().Name == assembly))
            {
                throw new InvalidOperationException("Import the supported official SDK first: " + assembly);
            }
            var target = EditorUserBuildSettings.selectedBuildTargetGroup;
            if (target == BuildTargetGroup.Unknown)
            {
                throw new InvalidOperationException("Select a build target first.");
            }
            var values = PlayerSettings.GetScriptingDefineSymbolsForGroup(target).Split(';').Where(value => !string.IsNullOrWhiteSpace(value)).ToList();
            if (!values.Contains(symbol))
            {
                values.Add(symbol);
                PlayerSettings.SetScriptingDefineSymbolsForGroup(target, string.Join(";", values));
            }
        }
    }
}
