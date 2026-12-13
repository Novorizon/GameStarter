using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;
using UnityEngine.Serialization;
#if ODIN_INSPECTOR
using Sirenix.OdinInspector;
using Sirenix.OdinInspector.Editor;
#endif

namespace Novorizon.Luban.Editor
{
    /// <summary>登记 Luban 表、同步普通表头，并调用官方生成器。</summary>
    public sealed class LubanToolWindow :
#if ODIN_INSPECTOR
        OdinEditorWindow
#else
        EditorWindow
#endif
    {
        private static readonly string[] Tabs = { "更新配置", "导出" };
        private static readonly string[] SchemaActions = { "登记新表", "同步字段", "更新 Excel 路径", "移除表登记" };
        private static readonly string[] CodeFormats = { "二进制", "JSON" };
        private const string ProjectConfig = "Data/Luban/luban.conf";
        private const string DefaultBinaryPath = "Assets/Data/Bin";
        private const string DefaultCodePath = "Assets/Scripts/Generated/Luban";
        private static readonly string[] DefaultConfigs = { ProjectConfig, "Data/luban.conf", "luban.conf" };
        private static bool busy;

        [SerializeField, HideInInspector] private int tab;
        [SerializeField, HideInInspector] private string config;
        [SerializeField, HideInInspector] private LubanSchemaAction schemaAction;
        [SerializeField, HideInInspector] private string excel;
        [SerializeField, HideInInspector] private string target = "client";
        [SerializeField, HideInInspector, FormerlySerializedAs("format")] private int previousFormat = -1;
        [SerializeField, HideInInspector] private LubanFormat outputs = LubanFormat.Binary | LubanFormat.CSharp;
        [SerializeField, HideInInspector] private bool jsonCode;
        [SerializeField, HideInInspector] private string binaryPath = DefaultBinaryPath;
        [SerializeField, HideInInspector] private string jsonPath = "Assets/Data/Json";
        [SerializeField, HideInInspector] private string codePath = DefaultCodePath;
        [SerializeField, HideInInspector] private string jsonCodePath = "Assets/Scripts/Generated/LubanJson";
        [SerializeField, HideInInspector] private bool writeManifest = true;
        [SerializeField, HideInInspector] private string lastLog;
        private string status;
        private int statusTab;
        private MessageType statusType = MessageType.Info;
        private LubanSchema preview;
        private LubanProject project;
        private LubanSchema.TableInfo[] registered = Array.Empty<LubanSchema.TableInfo>();
        private LubanSchema.TableInfo[] matches = Array.Empty<LubanSchema.TableInfo>();
        private string[] sheets = Array.Empty<string>();
        private string[] columns = Array.Empty<string>();
        private string sheet;
        private string table;
        private string bean;
        private string key;
        private string selectedTable;
        private string configError;
        private string schemaError;
        private string excelError;
        private string headerError;
        private DateTime excelWriteTime;
        private bool editNames;
        private Vector2 logScroll;
#if !ODIN_INSPECTOR
        private Vector2 windowScroll;
#endif

        [MenuItem("Luban/表工具")]
        private static void Open()
        {
            var window = GetWindow<LubanToolWindow>("Luban 表工具");
            window.minSize = new Vector2(495, 420);
            window.Show();
        }

#if ODIN_INSPECTOR
        protected override void OnEnable()
#else
        private void OnEnable()
#endif
        {
#if ODIN_INSPECTOR
            base.OnEnable();
#endif
            status = null;
            if (previousFormat >= 0)
            {
                outputs = previousFormat switch
                {
                    1 => LubanFormat.Json,
                    2 => LubanFormat.Binary | LubanFormat.Json | LubanFormat.CSharp,
                    3 => LubanFormat.Json | LubanFormat.CSharp,
                    _ => LubanFormat.Binary | LubanFormat.CSharp
                };
                jsonCode = previousFormat == 3;
                previousFormat = -1;
            }

            if (config == "Data/Localization/luban.conf" && !File.Exists(LubanProject.Resolve(config)))
            {
                config = null;
                excel = null;
                selectedTable = null;
            }

            if (string.IsNullOrWhiteSpace(config) || (config == ProjectConfig && !File.Exists(LubanProject.Resolve(config))))
            {
                config = DefaultConfigs.FirstOrDefault(path => File.Exists(LubanProject.Resolve(path)));
            }

            LoadConfig();
        }

#if ODIN_INSPECTOR
        [OnInspectorGUI]
#else
        private void OnGUI()
        {
            windowScroll = EditorGUILayout.BeginScrollView(windowScroll);
            DrawWindow();
            EditorGUILayout.EndScrollView();
        }
#endif
        private void DrawWindow()
        {
            tab = GUILayout.Toolbar(tab, Tabs);
            EditorGUILayout.Space();
            using (new EditorGUI.DisabledScope(busy || EditorApplication.isCompiling || EditorApplication.isPlayingOrWillChangePlaymode))
            {
                DrawConfig();
                if (tab == 0)
                {
                    DrawSchema();
                }
                else
                {
                    DrawExport();
                }
            }

            if (!string.IsNullOrEmpty(status) && statusTab == tab)
            {
                EditorGUILayout.HelpBox(status, statusType);
            }

            if (tab == 1)
            {
                DrawLog();
            }
        }

        private void DrawConfig()
        {
            SelectConfig(PathField("Luban 配置", config, "conf", editable: false));
            DrawError(configError);
        }

        private void SelectConfig(string path)
        {
            if (!string.IsNullOrEmpty(path) && path != config)
            {
                config = path;
                excel = null;
                selectedTable = null;
                ClearPreview();
                LoadConfig();
            }
        }

        private void LoadConfig()
        {
            configError = null;
            project = null;
            if (!string.IsNullOrEmpty(config))
            {
                try
                {
                    project = new LubanProject(config);
                    string[] targets = project.Targets;
                    if (targets.Length > 0 && !targets.Contains(target, StringComparer.Ordinal))
                    {
                        target = targets.Contains("client") ? "client" : targets[0];
                    }

                    if (config == ProjectConfig)
                    {
                        SelectProjectOutputPaths();
                    }
                }
                catch (Exception error)
                {
                    configError = error.Message;
                }
            }

            LoadRegisteredTables();
            LoadExcel();
        }

        private void SelectProjectOutputPaths()
        {
            const string binary = "Assets/Datas/Luban";
            if ((binaryPath == DefaultBinaryPath || binaryPath == "Assets/Datas/Localization") && Directory.Exists(LubanProject.Resolve(binary)))
            {
                binaryPath = binary;
            }

            const string code = "Assets/Scripts/HotGame/Generated/Data";
            if ((codePath == DefaultCodePath || codePath == "Assets/Scripts/HotGame/Generated/Localization") && Directory.Exists(LubanProject.Resolve(code)))
            {
                codePath = code;
            }
        }

        private void LoadRegisteredTables()
        {
            registered = Array.Empty<LubanSchema.TableInfo>();
            schemaError = null;
            if (project != null)
            {
                try
                {
                    registered = LubanSchema.GetTables(project);
                }
                catch (Exception error)
                {
                    schemaError = error.Message;
                }
            }
        }

        private void DrawSchema()
        {
            var action = (LubanSchemaAction)EditorGUILayout.Popup("操作", (int)schemaAction, SchemaActions);
            if (action != schemaAction)
            {
                if (action == LubanSchemaAction.ChangeInput || schemaAction == LubanSchemaAction.ChangeInput)
                {
                    excel = null;
                }

                schemaAction = action;
                selectedTable = null;
                ClearPreview();
                LoadRegisteredTables();
                LoadExcel();
            }

            DrawError(schemaError);
            if (project == null || schemaError != null)
            {
                return;
            }

            bool ready;
            switch (schemaAction)
            {
                case LubanSchemaAction.Register:
                    ready = DrawRegistration();
                    break;
                case LubanSchemaAction.SyncFields:
                    DrawExcel("源 Excel");
                    ready = excelError == null &&
                        DrawTableSelection(matches, "此 Excel 还没有登记。新表请选「登记新表」，文件已移动请选「更新 Excel 路径」。") != null;
                    break;
                case LubanSchemaAction.ChangeInput:
                    LubanSchema.TableInfo existing = DrawTableSelection(registered, "当前配置没有已登记的表。");
                    ready = false;
                    if (existing != null)
                    {
                        EditorGUILayout.LabelField("当前 Excel", existing.Input);
                        DrawExcel("新 Excel");
                        DrawSheet(false);
                        ready = excelError == null && !string.IsNullOrEmpty(sheet);
                    }

                    break;
                default:
                    ready = DrawTableSelection(registered, "当前配置没有已登记的表。") != null;
                    break;
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(!ready))
                {
                    if (GUILayout.Button("查看改动"))
                    {
                        PreviewSchema();
                    }
                }

                using (new EditorGUI.DisabledScope(!ready || preview == null || !preview.HasChanges))
                {
                    if (GUILayout.Button("确认更新"))
                    {
                        ApplySchema();
                    }
                }
            }

            if (preview != null)
            {
                EditorGUILayout.HelpBox(preview.Summary, MessageType.Info);
            }
        }

        private bool DrawRegistration()
        {
            DrawExcel("源 Excel");
            DrawSheet(true);
            DrawError(headerError);
            if (columns.Length == 0)
            {
                return false;
            }

            editNames = EditorGUILayout.Foldout(editNames, "表名和行类型", true);
            if (editNames)
            {
                EditorGUI.BeginChangeCheck();
                table = EditorGUILayout.TextField("表名", table);
                bean = EditorGUILayout.TextField("行类型", bean);
                if (EditorGUI.EndChangeCheck())
                {
                    ClearPreview();
                }
            }
            else
            {
                EditorGUILayout.LabelField("生成名称", table + " / " + bean);
            }

            string chosen = Choose("主键列", columns, key);
            if (chosen != key)
            {
                key = chosen;
                ClearPreview();
            }

            return !string.IsNullOrEmpty(key);
        }

        private void DrawExcel(string label)
        {
            string path = PathField(label, excel, "xlsx", project.DataDirectory, editable: false);
            bool changedPath = path != excel;
            if (changedPath || (!string.IsNullOrEmpty(path) && File.GetLastWriteTimeUtc(LubanProject.Resolve(path)) != excelWriteTime))
            {
                excel = path;
                if (changedPath)
                {
                    sheet = null;
                    key = null;
                    if (schemaAction == LubanSchemaAction.SyncFields)
                    {
                        selectedTable = null;
                    }
                }

                ClearPreview();
                LoadExcel(keepNames: !changedPath);
            }

            DrawError(excelError);
        }

        private void LoadExcel(bool keepNames = false)
        {
            string previousSheet = sheet;
            sheets = Array.Empty<string>();
            columns = Array.Empty<string>();
            matches = Array.Empty<LubanSchema.TableInfo>();
            excelError = null;
            headerError = null;
            sheet = null;
            if (project == null || string.IsNullOrEmpty(excel) || schemaAction == LubanSchemaAction.RemoveTable)
            {
                return;
            }

            try
            {
                string path = LubanProject.Resolve(excel);
                excelWriteTime = File.GetLastWriteTimeUtc(path);
                string relative = project.ExcelInput(path, null);
                if (schemaAction == LubanSchemaAction.SyncFields)
                {
                    matches = registered.Where(item => item.UsesExcel(relative)).ToArray();
                    return;
                }

                bool registration = schemaAction == LubanSchemaAction.Register;
                sheets = LubanExcel.Sheets(path, registration);
                if (sheets.Length == 0)
                {
                    excelError = registration ? "找不到带 ##var 表头的工作表。" : "找不到工作表。";
                    return;
                }

                string preferred = registration ? previousSheet : registered.FirstOrDefault(item => item.Name == selectedTable)?.Sheet;
                sheet = sheets.Length == 1 ? sheets[0] : sheets.FirstOrDefault(name => name == preferred);
                if (registration)
                {
                    if (!keepNames || previousSheet != sheet)
                    {
                        SetNames();
                    }

                    LoadHeader();
                }
            }
            catch (Exception error)
            {
                excelError = error.Message;
            }
        }

        private void DrawSheet(bool registration)
        {
            if (sheets.Length <= 1)
            {
                return;
            }

            string chosen = Choose("工作表", sheets, sheet);
            if (chosen != sheet)
            {
                sheet = chosen;
                ClearPreview();
                if (registration)
                {
                    SetNames();
                    LoadHeader();
                }
            }
        }

        private void SetNames()
        {
            string name = Path.GetFileNameWithoutExtension(excel);
            if (sheets.Length > 1)
            {
                name += " " + sheet;
            }

            var words = Regex.Matches(name, "[A-Za-z0-9]+").Cast<Match>();
            bean = string.Concat(words.Select(word => char.ToUpperInvariant(word.Value[0]) + word.Value.Substring(1)));
            if (!LubanExcel.IsIdentifier(bean))
            {
                bean = "Row" + bean;
            }

            table = "Tb" + bean;
            key = null;
        }

        private void LoadHeader()
        {
            string previousKey = key;
            columns = Array.Empty<string>();
            key = null;
            headerError = null;
            if (!string.IsNullOrEmpty(sheet))
            {
                try
                {
                    var header = LubanExcel.Read(LubanProject.Resolve(excel), sheet);
                    columns = header.Columns.Select(column => column.Name).ToArray();
                    key = columns.Contains(previousKey) ? previousKey : new[] { "id", "key" }.FirstOrDefault(columns.Contains);
                }
                catch (Exception error)
                {
                    headerError = error.Message;
                }
            }
        }

        private LubanSchema.TableInfo DrawTableSelection(LubanSchema.TableInfo[] options, string emptyMessage)
        {
            if (options.Length == 0)
            {
                if (schemaAction != LubanSchemaAction.SyncFields || !string.IsNullOrEmpty(excel))
                {
                    EditorGUILayout.HelpBox(emptyMessage, MessageType.Info);
                }

                return null;
            }

            string chosen;
            if (schemaAction == LubanSchemaAction.SyncFields && options.Length == 1)
            {
                chosen = options[0].Name;
                EditorGUILayout.LabelField("匹配到的表", chosen);
            }
            else
            {
                chosen = Choose("已登记的表", options.Select(item => item.Name).ToArray(), selectedTable);
            }

            if (chosen != selectedTable)
            {
                selectedTable = chosen;
                ClearPreview();
                if (schemaAction == LubanSchemaAction.ChangeInput)
                {
                    excel = null;
                    LoadExcel();
                }
            }

            return options.FirstOrDefault(item => item.Name == chosen);
        }

        private static string Choose(string label, string[] options, string value)
        {
            int current = Array.IndexOf(options, value);
            int chosen = EditorGUILayout.Popup(label, current + 1, new[] { "请选择" }.Concat(options).ToArray());
            return chosen == 0 ? null : options[chosen - 1];
        }

        private void ClearPreview()
        {
            preview = null;
            if (statusTab == 0)
            {
                status = null;
            }
        }

        private void PreviewSchema()
        {
            preview = null;
            try
            {
                var existing = registered.FirstOrDefault(item => item.Name == selectedTable);
                bool explicitSheet = sheets.Length > 1 || (schemaAction == LubanSchemaAction.ChangeInput && !string.IsNullOrEmpty(existing?.Sheet));
                string name = schemaAction == LubanSchemaAction.Register ? table?.Trim() : selectedTable;
                preview = LubanSchema.Preview(project, schemaAction, excel, explicitSheet ? sheet : null, name, bean?.Trim(), key);
                status = null;
            }
            catch (Exception error)
            {
                Report(error.Message, MessageType.Error);
            }
        }

        private void ApplySchema()
        {
            try
            {
                preview.Apply();
                preview = null;
                LoadRegisteredTables();
                if (schemaAction == LubanSchemaAction.SyncFields)
                {
                    LoadExcel();
                }

                Report("配置已更新。可以切到「导出」校验或生成产物。", MessageType.Info);
            }
            catch (Exception error)
            {
                preview = null;
                Report(error.Message, MessageType.Error);
            }
        }

        private void DrawExport()
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.PrefixLabel("生成格式");
                DrawOutputToggle("二进制", LubanFormat.Binary, EditorStyles.miniButtonLeft);
                DrawOutputToggle("JSON", LubanFormat.Json, EditorStyles.miniButtonMid);
                DrawOutputToggle("C#", LubanFormat.CSharp, EditorStyles.miniButtonRight);
            }

            bool binary = outputs.HasFlag(LubanFormat.Binary);
            bool json = outputs.HasFlag(LubanFormat.Json);
            if (binary)
            {
                binaryPath = PathField("二进制目录", binaryPath);
                writeManifest = EditorGUILayout.Toggle("生成预读清单", writeManifest);
            }

            if (json)
            {
                jsonPath = PathField("JSON 目录", jsonPath);
            }

            if (outputs.HasFlag(LubanFormat.CSharp))
            {
                if (binary == json)
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        EditorGUILayout.PrefixLabel("C# 读取格式");
                        jsonCode = GUILayout.Toolbar(jsonCode ? 1 : 0, CodeFormats) == 1;
                    }
                }
                else
                {
                    jsonCode = json;
                    EditorGUILayout.LabelField("C# 读取格式", CodeFormats[jsonCode ? 1 : 0]);
                }

                if (jsonCode)
                {
                    jsonCodePath = PathField("C# 目录", jsonCodePath);
                }
                else
                {
                    codePath = PathField("C# 目录", codePath);
                }
            }

            string[] targets = project?.Targets ?? Array.Empty<string>();
            if (targets.Length > 1)
            {
                int index = Mathf.Max(0, Array.IndexOf(targets, target));
                target = targets[EditorGUILayout.Popup("导出目标", index, targets)];
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(project == null || targets.Length == 0))
                {
                    if (GUILayout.Button("仅校验"))
                    {
                        Run(true);
                    }

                    using (new EditorGUI.DisabledScope(outputs == 0))
                    {
                        if (GUILayout.Button("导出"))
                        {
                            Run(false);
                        }
                    }
                }
            }
        }

        private void DrawOutputToggle(string label, LubanFormat option, GUIStyle style)
        {
            if (GUILayout.Toggle(outputs.HasFlag(option), label, style))
            {
                outputs |= option;
            }
            else
            {
                outputs &= ~option;
            }
        }

        private void DrawLog()
        {
            string compilation = LubanCompilation.Status;
            if (!string.IsNullOrEmpty(compilation))
            {
                EditorGUILayout.HelpBox(compilation, compilation.StartsWith("Unity 脚本编译失败", StringComparison.Ordinal)
                    ? MessageType.Error : MessageType.Info);
            }

            if (!string.IsNullOrEmpty(lastLog))
            {
                logScroll = EditorGUILayout.BeginScrollView(logScroll, GUILayout.Height(150));
                EditorGUILayout.SelectableLabel(lastLog, EditorStyles.textArea, GUILayout.ExpandHeight(true));
                EditorGUILayout.EndScrollView();
                if (GUILayout.Button("复制日志"))
                {
                    EditorGUIUtility.systemCopyBuffer = lastLog;
                }
            }
        }

        private async void Run(bool validateOnly)
        {
            if (busy)
            {
                return;
            }

            var export = new LubanExport
            {
                Conf = config,
                Target = target?.Trim(),
                Format = outputs,
                JsonCode = jsonCode,
                BinaryPath = binaryPath,
                JsonPath = jsonPath,
                CodePath = codePath,
                JsonCodePath = jsonCodePath,
                WriteManifest = writeManifest
            };
            busy = true;
            lastLog = null;
            Report(validateOnly ? "Luban 正在校验…" : "Luban 正在生成…", MessageType.Info, 1);
            EditorApplication.LockReloadAssemblies();
            try
            {
                var result = await export.RunAsync(validateOnly);
                lastLog = result.Log;
                if (result.ChangedFiles > 0)
                {
                    AssetDatabase.Refresh();
                }

                string message = validateOnly ? "Luban 校验通过。" : "Luban 导出完成。更新 " + result.ChangedFiles + " 个 Unity 文件。";
                Report(message, MessageType.Info, 1);
                Debug.Log(message);
            }
            catch (Exception error)
            {
                lastLog = error.ToString();
                Report("Luban 操作失败。详细信息见导出日志。", MessageType.Error, 1);
                Debug.LogError(lastLog);
            }
            finally
            {
                busy = false;
                EditorApplication.UnlockReloadAssemblies();
            }
        }

        private void Report(string text, MessageType type, int page = 0)
        {
            status = text;
            statusTab = page;
            statusType = type;
            if (this != null)
            {
                Repaint();
            }
        }

        private static void DrawError(string error)
        {
            if (!string.IsNullOrEmpty(error))
            {
                EditorGUILayout.HelpBox(error, MessageType.Error);
            }
        }

        private static string PathField(string label, string value, string extension = null, string fallback = null, bool editable = true)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(!editable))
                {
                    string text = EditorGUILayout.TextField(label, value ?? string.Empty);
                    if (editable)
                    {
                        value = text;
                    }
                }

                if (GUILayout.Button("浏览…", GUILayout.Width(56)))
                {
                    return PickPath("选择" + label, value, extension, fallback) ?? value;
                }

                return value;
            }
        }

        private static string PickPath(string title, string current, string extension, string fallback = null)
        {
            string directory = FindInitialDirectory(current, fallback ?? LubanProject.Root);
            string chosen = extension == null
                ? EditorUtility.OpenFolderPanel(title, directory, string.Empty)
                : EditorUtility.OpenFilePanel(title, directory, extension);
            if (string.IsNullOrEmpty(chosen))
            {
                return null;
            }

            chosen = Path.GetFullPath(chosen);
            return LubanProject.IsBelow(LubanProject.Root, chosen) ? LubanProject.Relative(LubanProject.Root, chosen) : chosen;
        }

        private static string FindInitialDirectory(string current, string fallback)
        {
            if (string.IsNullOrWhiteSpace(current) || current.IndexOfAny(Path.GetInvalidPathChars()) >= 0)
            {
                return fallback;
            }

            string directory = LubanProject.Resolve(current);
            while (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
            {
                directory = Path.GetDirectoryName(directory);
            }

            return directory ?? fallback;
        }
    }
}
