using System.Linq;
using UnityEditor;
using UnityEditor.Compilation;

namespace Novorizon.Luban.Editor
{
    [InitializeOnLoad]
    internal static class LubanCompilation
    {
        private const string State = "Novorizon.Luban.Export.Compilation";
        private const string Error = "Novorizon.Luban.Export.CompilationError";
        private const string Waiting = "等待 Unity 脚本编译";

        static LubanCompilation()
        {
            CompilationPipeline.assemblyCompilationFinished += OnAssemblyFinished;
            CompilationPipeline.compilationFinished += OnCompilationFinished;
        }

        internal static string Status => SessionState.GetString(State, string.Empty);

        internal static void Expect()
        {
            SessionState.SetString(State, Waiting);
            SessionState.EraseString(Error);
        }

        private static void OnAssemblyFinished(string assembly, CompilerMessage[] messages)
        {
            if (Status != Waiting || SessionState.GetString(Error, string.Empty).Length > 0)
            {
                return;
            }

            var failure = messages.FirstOrDefault(message => message.type == CompilerMessageType.Error);
            if (failure.type == CompilerMessageType.Error && !string.IsNullOrEmpty(failure.message))
            {
                SessionState.SetString(Error, failure.message);
            }
        }

        private static void OnCompilationFinished(object context)
        {
            if (Status == Waiting)
            {
                string error = SessionState.GetString(Error, string.Empty);
                SessionState.SetString(State, error.Length == 0 ? "Unity 脚本编译成功。" : "Unity 脚本编译失败：" + error);
            }
        }
    }
}
