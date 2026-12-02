using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace ChangPai.EditorTools
{
    /// <summary>
    /// 面板脚本生成器：选择一个已排好层级的 UI 预制件，点击“创建”即可在指定目录生成
    /// 继承 UIPanel 的脚本，并自动生成控件查找代码，只包含 Awake / OnOpen / OnClose 三个函数。
    /// </summary>
    public class PanelScriptGenerator : EditorWindow
    {
        /// <summary>节点名前缀与查找组件类型、字段后缀的对应关系。</summary>
        private sealed class NamingRule
        {
            public string Prefix;
            public string FieldSuffix;
            public Type[] Types;
        }

        private static readonly NamingRule[] NamingRules =
        {
            new NamingRule { Prefix = "_btn", FieldSuffix = "Button", Types = new[] { typeof(Button) } },
            new NamingRule { Prefix = "_txt", FieldSuffix = "Text", Types = new[] { typeof(TMP_Text), typeof(Text) } },
            new NamingRule { Prefix = "_img", FieldSuffix = "Image", Types = new[] { typeof(Image) } },
            new NamingRule { Prefix = "_tog", FieldSuffix = "Toggle", Types = new[] { typeof(Toggle) } },
            new NamingRule { Prefix = "_sil", FieldSuffix = "Slider", Types = new[] { typeof(Slider) } },
            new NamingRule { Prefix = "_scr", FieldSuffix = "Scroll", Types = new[] { typeof(ScrollRect) } },
            new NamingRule { Prefix = "_tr", FieldSuffix = "Trans", Types = new[] { typeof(Transform) } },
            new NamingRule { Prefix = "_input", FieldSuffix = "Input", Types = new[] { typeof(TMP_InputField), typeof(InputField) } },
        };

        private const string FieldRegionTitle = "自动生成：控件引用（刷新会整体替换）";
        private const string AssignRegionTitle = "自动生成：控件获取（刷新会整体替换）";

        private GameObject _prefab;
        private string _className = string.Empty;
        private string _namespace = "ChangPai.Game";
        private string _outputFolder = "Assets/Scripts/Game/Lobby/Panels";

        [MenuItem("长牌/面板脚本生成器", false, 20)]
        private static void Open()
        {
            var window = GetWindow<PanelScriptGenerator>("面板脚本生成器");
            window.minSize = new Vector2(560f, 260f);
            window.Show();
        }

        private void OnGUI()
        {
            EditorGUILayout.LabelField("根据预制件层级生成 UIPanel 脚本", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("只生成 Awake / OnOpen / OnClose 三个函数；按节点名前缀匹配控件：_btn / _txt / _img / _tog / _sil / _scr / _tr / _input，组件先在节点自身查找，找不到再查子节点。", MessageType.Info);
            EditorGUILayout.Space();

            EditorGUI.BeginChangeCheck();
            _prefab = (GameObject)EditorGUILayout.ObjectField("预制件", _prefab, typeof(GameObject), false);
            if (EditorGUI.EndChangeCheck() && _prefab != null)
                _className = BuildClassName(_prefab.name);

            _className = EditorGUILayout.TextField("类名", _className);
            _namespace = EditorGUILayout.TextField("命名空间", _namespace);
            _outputFolder = EditorGUILayout.TextField("输出目录", _outputFolder);

            EditorGUILayout.Space();

            using (new EditorGUI.DisabledScope(_prefab == null))
            {
                if (GUILayout.Button("创建", GUILayout.Height(36f)))
                    CreateScript();
            }

            if (_prefab != null)
            {
                int count = CollectComponents(_prefab.transform, out _).Count;
                EditorGUILayout.LabelField($"将生成 {count} 个控件引用", EditorStyles.miniLabel);
            }
        }

        private void CreateScript()
        {
            if (_prefab == null)
            {
                EditorUtility.DisplayDialog("提示", "请先拖入一个 UI 预制件。", "好");
                return;
            }

            if (!AssetDatabase.Contains(_prefab) || !AssetDatabase.GetAssetPath(_prefab).EndsWith(".prefab", StringComparison.OrdinalIgnoreCase))
            {
                EditorUtility.DisplayDialog("提示", "请选择 Project 面板中的预制件资源（.prefab），不要选场景里的实例。", "好");
                return;
            }

            string folder = NormalizeFolder(_outputFolder);
            if (!folder.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase))
            {
                EditorUtility.DisplayDialog("提示", "输出目录必须位于 Assets 下，例如 Assets/Scripts/Game/Lobby/Panels。", "好");
                return;
            }

            string className = SanitizeIdentifier(_className, "GeneratedPanel");
            string ns = SanitizeNamespace(_namespace);
            if (string.IsNullOrEmpty(ns))
            {
                EditorUtility.DisplayDialog("提示", "命名空间不能为空。", "好");
                return;
            }

            EnsureFolder(folder);
            string path = $"{folder}/{className}.cs";
            if (File.Exists(path) &&
                !EditorUtility.DisplayDialog("文件已存在", $"{path}\n是否覆盖？", "覆盖", "取消"))
            {
                return;
            }

            var entries = CollectComponents(_prefab.transform, out var warnings);
            foreach (var warning in warnings)
                Debug.LogWarning($"[面板脚本生成] {warning}");

            File.WriteAllText(path, BuildCode(className, ns, entries, _prefab.name), new UTF8Encoding(false));
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);

            var script = AssetDatabase.LoadAssetAtPath<MonoScript>(path);
            Selection.activeObject = script;
            EditorGUIUtility.PingObject(script);
            Debug.Log($"[面板脚本生成] {path}，共生成 {entries.Count} 个控件引用。");
        }

        // ============================== 层级扫描 ==============================

        private sealed class ComponentEntry
        {
            public string TypeName;
            public string FieldName;
            public string Path;
        }

        private static List<ComponentEntry> CollectComponents(Transform root, out List<string> warnings)
        {
            var entries = new List<ComponentEntry>();
            var usedNames = new HashSet<string>(StringComparer.Ordinal);
            warnings = new List<string>();
            CollectNode(root, root, entries, usedNames, warnings);
            return entries;
        }

        private static void CollectNode(Transform root, Transform node, List<ComponentEntry> entries,
            HashSet<string> usedNames, List<string> warnings)
        {
            for (int i = 0; i < node.childCount; i++)
            {
                var child = node.GetChild(i);
                var rule = MatchRule(child.name);

                if (rule != null)
                {
                    var component = FindComponent(child, rule.Types);
                    if (component == null)
                    {
                        warnings.Add($"{GetPath(child, root)} 使用前缀 {rule.Prefix}，但自身及子节点都没有 {GetTypeNames(rule.Types)} 组件。");
                    }
                    else
                    {
                        entries.Add(new ComponentEntry
                        {
                            TypeName = GetTypeName(component),
                            FieldName = MakeUniqueFieldName(child.name, rule, usedNames),
                            Path = GetPath(component.transform, root),
                        });
                    }
                }

                CollectNode(root, child, entries, usedNames, warnings);
            }
        }

        /// <summary>按节点名前缀匹配控件规则，未命中返回 null。</summary>
        private static NamingRule MatchRule(string nodeName)
        {
            foreach (var rule in NamingRules)
            {
                if (nodeName.StartsWith(rule.Prefix, StringComparison.OrdinalIgnoreCase))
                    return rule;
            }

            return null;
        }

        /// <summary>先在节点自身查找组件，找不到再查找子节点。</summary>
        private static Component FindComponent(Transform node, Type[] types)
        {
            foreach (var type in types)
            {
                var component = node.GetComponent(type);
                if (component != null) return component;
            }

            foreach (var type in types)
            {
                var component = node.GetComponentInChildren(type, true);
                if (component != null) return component;
            }

            return null;
        }

        private static string GetTypeName(Component component)
        {
            return component is TMP_Text ? "TMP_Text" : component.GetType().Name;
        }

        private static string GetTypeNames(Type[] types)
        {
            var names = new List<string>();
            foreach (var type in types)
                names.Add(type == typeof(TMP_Text) ? "TMP_Text" : type.Name);

            return string.Join("/", names);
        }

        private static string GetPath(Transform node, Transform root)
        {
            var parts = new List<string>();
            var current = node;
            while (current != null && current != root)
            {
                parts.Add(current.name);
                current = current.parent;
            }

            parts.Reverse();
            return string.Join("/", parts);
        }

        private static string MakeUniqueFieldName(string nodeName, NamingRule rule, HashSet<string> usedNames)
        {
            string rawName = nodeName.Substring(rule.Prefix.Length);
            string baseName = SanitizeIdentifier(rawName, "item");
            baseName = char.ToLowerInvariant(baseName[0]) + baseName.Substring(1);
            if (!baseName.EndsWith(rule.FieldSuffix, StringComparison.OrdinalIgnoreCase))
                baseName += rule.FieldSuffix;

            string fieldName = "_" + baseName;
            string unique = fieldName;
            int index = 2;
            while (!usedNames.Add(unique))
            {
                unique = fieldName + index;
                index++;
            }

            return unique;
        }

        // ============================== 代码生成 ==============================

        private static string BuildCode(string className, string ns, List<ComponentEntry> entries, string prefabName)
        {
            var sb = new StringBuilder();
            sb.AppendLine("// -----------------------------------------------------------------------------");
            sb.AppendLine($"// 自动生成：PanelScriptGenerator（预制件：{prefabName}）");
            sb.AppendLine("// 重新生成会覆盖本文件，请在此模板基础上补充业务逻辑。");
            sb.AppendLine("// -----------------------------------------------------------------------------");
            sb.AppendLine("using ChangPai.UI;");
            if (entries.Exists(entry => entry.TypeName == "TMP_Text" || entry.TypeName == "TMP_InputField"))
                sb.AppendLine("using TMPro;");
            sb.AppendLine("using UnityEngine;");
            sb.AppendLine("using UnityEngine.UI;");
            sb.AppendLine();
            sb.AppendLine($"namespace {ns}");
            sb.AppendLine("{");
            sb.AppendLine("    /// <summary>");
            sb.AppendLine($"    /// {className}：由预制件 {prefabName} 自动生成的面板脚本。");
            sb.AppendLine("    /// 说明：在此补充界面用途与业务逻辑概述。");
            sb.AppendLine("    /// </summary>");
            sb.AppendLine($"    public class {className} : UIPanel");
            sb.AppendLine("    {");

            sb.AppendLine($"        #region {FieldRegionTitle}");
            foreach (var entry in entries)
            {
                sb.AppendLine($"        /// <summary>控件：{entry.Path}（{entry.TypeName}），用途：待补充。</summary>");
                sb.AppendLine($"        private {entry.TypeName} {entry.FieldName};");
            }
            sb.AppendLine("        #endregion");
            sb.AppendLine();

            sb.AppendLine("        /// <summary>初始化：获取界面控件引用，绑定基础交互。</summary>");
            sb.AppendLine("        protected override void Awake()");
            sb.AppendLine("        {");
            sb.AppendLine("            base.Awake();");
            sb.AppendLine();
            sb.AppendLine($"            #region {AssignRegionTitle}");
            foreach (var entry in entries)
                sb.AppendLine($"            {entry.FieldName} = this.FindComponent<{entry.TypeName}>(\"{entry.Path}\");");
            sb.AppendLine("            #endregion");

            sb.AppendLine("        }");
            sb.AppendLine();
            sb.AppendLine("        /// <summary>打开界面：刷新数据显示、绑定按钮事件。</summary>");
            sb.AppendLine("        /// <param name=\"args\">打开参数，可为 null。</param>");
            sb.AppendLine("        protected override void OnOpen(object args)");
            sb.AppendLine("        {");
            sb.AppendLine("        }");
            sb.AppendLine();
            sb.AppendLine("        /// <summary>关闭界面：解绑事件、停止协程与计时器。</summary>");
            sb.AppendLine("        protected override void OnClose()");
            sb.AppendLine("        {");
            sb.AppendLine("        }");
            sb.AppendLine("    }");
            sb.AppendLine("}");

            return sb.ToString();
        }

        // ============================== 刷新已有脚本 ==============================

        private static readonly Regex DeclaredFieldPattern =
            new Regex(@"private\s+[\w\.<>\[\],\s]+\s+(_\w+)\s*;", RegexOptions.Compiled);

        /// <summary>
        /// 按当前预制件刷新已有面板脚本：重写控件字段与 Awake 中的生成式获取语句，
        /// 保留 OnOpen / OnClose 以及 Awake 里的自定义业务代码。
        /// </summary>
        public static bool RefreshFromPrefab(string prefabPath, string scriptPath)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (prefab == null)
            {
                Debug.LogError($"[面板脚本] 未找到预制件：{prefabPath}");
                return false;
            }

            if (!File.Exists(scriptPath))
            {
                Debug.LogError($"[面板脚本] 未找到脚本：{scriptPath}");
                return false;
            }

            var entries = CollectComponents(prefab.transform, out var warnings);
            foreach (var warning in warnings)
                Debug.LogWarning($"[面板脚本] {warning}");

            string code = File.ReadAllText(scriptPath);
            string patched = PatchGeneratedMembers(code, entries);
            if (patched == null)
            {
                Debug.LogError($"[面板脚本] {Path.GetFileName(scriptPath)} 未找到 protected override void Awake()，无法刷新。");
                return false;
            }

            File.WriteAllText(scriptPath, patched, new UTF8Encoding(false));
            AssetDatabase.ImportAsset(scriptPath);
            Debug.Log($"[面板脚本] 已刷新 {Path.GetFileName(scriptPath)}：控件 {entries.Count} 个。");
            return true;
        }

        private static string PatchGeneratedMembers(string code, List<ComponentEntry> entries)
        {
            var lines = new List<string>(code.Replace("\r\n", "\n").Split('\n'));

            int awake = lines.FindIndex(line => line.Contains("protected override void Awake()"));
            if (awake < 0) return null;

            // ---- 字段区：有 region 就整体替换，没有则兼容旧脚本并补上 region ----
            int fieldRegion = FindRegionStart(lines, FieldRegionTitle);
            if (fieldRegion >= 0)
            {
                int end = FindRegionEnd(lines, fieldRegion);
                if (end < 0) return null;

                var outside = CollectDeclaredFields(lines, fieldRegion, end);
                lines.RemoveRange(fieldRegion + 1, end - fieldRegion - 1);
                lines.InsertRange(fieldRegion + 1, BuildFieldLines(entries, outside));
            }
            else
            {
                // 旧脚本：移除“控件：”注释生成字段，保留手写字段
                var cleaned = new List<string>();
                for (int i = 0; i < lines.Count; i++)
                {
                    string trimmed = lines[i].TrimStart();
                    if (trimmed.StartsWith("/// <summary>控件：", StringComparison.Ordinal) &&
                        i + 1 < lines.Count && lines[i + 1].TrimStart().StartsWith("private ", StringComparison.Ordinal))
                    {
                        i++;
                        continue;
                    }

                    cleaned.Add(lines[i]);
                }

                lines = cleaned;
                awake = lines.FindIndex(line => line.Contains("protected override void Awake()"));
                if (awake < 0) return null;

                int fieldAnchor = awake;
                while (fieldAnchor > 0 && lines[fieldAnchor - 1].TrimStart().StartsWith("///", StringComparison.Ordinal))
                    fieldAnchor--;

                var block = new List<string> { $"        #region {FieldRegionTitle}" };
                block.AddRange(BuildFieldLines(entries, CollectDeclaredFields(lines, -1, -1)));
                block.Add("        #endregion");
                block.Add(string.Empty);
                lines.InsertRange(fieldAnchor, block);
            }

            // ---- Awake 获取区：有 region 就整体替换，没有则兼容旧脚本并补上 region ----
            awake = lines.FindIndex(line => line.Contains("protected override void Awake()"));
            if (awake < 0) return null;

            int assignRegion = FindRegionStart(lines, AssignRegionTitle, awake);
            if (assignRegion >= 0)
            {
                int end = FindRegionEnd(lines, assignRegion);
                if (end < 0) return null;

                lines.RemoveRange(assignRegion + 1, end - assignRegion - 1);
                lines.InsertRange(assignRegion + 1, BuildAssignmentLines(entries));
            }
            else
            {
                int openBrace = lines.FindIndex(awake, line => line.Contains("{"));
                if (openBrace < 0) return null;
                int closeBrace = FindClosingBrace(lines, openBrace);
                if (closeBrace < 0) return null;

                var body = new List<string>();
                for (int i = openBrace + 1; i < closeBrace; i++)
                {
                    if (IsGeneratedAssignment(lines[i])) continue;
                    body.Add(lines[i]);
                }

                TrimBlankLines(body);
                if (!body.Exists(line => line.Contains("base.Awake();")))
                    body.Insert(0, "            base.Awake();");

                int baseIndex = body.FindIndex(line => line.Contains("base.Awake();"));
                var block = new List<string>
                {
                    string.Empty,
                    $"            #region {AssignRegionTitle}",
                };
                block.AddRange(BuildAssignmentLines(entries));
                block.Add("            #endregion");
                block.Add(string.Empty);
                body.InsertRange(baseIndex + 1, block);

                var rebuilt = new List<string>();
                rebuilt.AddRange(lines.GetRange(0, openBrace + 1));
                rebuilt.AddRange(body);
                rebuilt.Add(lines[closeBrace]);
                rebuilt.AddRange(lines.GetRange(closeBrace + 1, lines.Count - closeBrace - 1));
                lines = rebuilt;
            }

            // ---- 需要时补齐 using TMPro ----
            bool needsTmp = entries.Exists(entry => entry.TypeName == "TMP_Text" || entry.TypeName == "TMP_InputField");
            if (needsTmp && !lines.Exists(line => line.Trim() == "using TMPro;"))
            {
                int lastUsing = lines.FindLastIndex(line => line.StartsWith("using ", StringComparison.Ordinal));
                if (lastUsing >= 0) lines.Insert(lastUsing + 1, "using TMPro;");
            }

            CollapseBlankLines(lines);
            return string.Join("\n", lines);
        }

        private static List<string> BuildFieldLines(List<ComponentEntry> entries, HashSet<string> skip)
        {
            var result = new List<string>();
            foreach (var entry in entries)
            {
                if (skip != null && skip.Contains(entry.FieldName)) continue;

                result.Add($"        /// <summary>控件：{entry.Path}（{entry.TypeName}），用途：待补充。</summary>");
                result.Add($"        private {entry.TypeName} {entry.FieldName};");
            }

            return result;
        }

        private static List<string> BuildAssignmentLines(List<ComponentEntry> entries)
        {
            var result = new List<string>();
            foreach (var entry in entries)
                result.Add($"            {entry.FieldName} = this.FindComponent<{entry.TypeName}>(\"{entry.Path}\");");

            return result;
        }

        private static HashSet<string> CollectDeclaredFields(List<string> lines, int skipStart, int skipEnd)
        {
            var declared = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < lines.Count; i++)
            {
                if (i >= skipStart && i <= skipEnd) continue;

                var match = DeclaredFieldPattern.Match(lines[i]);
                if (match.Success) declared.Add(match.Groups[1].Value);
            }

            return declared;
        }

        private static int FindRegionStart(List<string> lines, string title, int start = 0)
        {
            for (int i = start; i < lines.Count; i++)
            {
                if (lines[i].Contains("#region") && lines[i].Contains(title))
                    return i;
            }

            return -1;
        }

        private static int FindRegionEnd(List<string> lines, int regionStart)
        {
            for (int i = regionStart + 1; i < lines.Count; i++)
            {
                if (lines[i].Contains("#endregion")) return i;
            }

            return -1;
        }

        private static void CollapseBlankLines(List<string> lines)
        {
            for (int i = lines.Count - 1; i > 0; i--)
            {
                if (string.IsNullOrWhiteSpace(lines[i]) && string.IsNullOrWhiteSpace(lines[i - 1]))
                    lines.RemoveAt(i);
            }
        }

        /// <summary>是否为生成器写入的「字段 = this.FindComponent&lt;T&gt;("路径");」语句。</summary>
        private static bool IsGeneratedAssignment(string line)
        {
            string trimmed = line.TrimStart();
            int assign = trimmed.IndexOf(" = this.FindComponent<", StringComparison.Ordinal);
            return assign > 1 && trimmed.StartsWith("_", StringComparison.Ordinal);
        }

        private static int FindClosingBrace(List<string> lines, int openLine)
        {
            int depth = 0;
            for (int i = openLine; i < lines.Count; i++)
            {
                foreach (char c in lines[i])
                {
                    if (c == '{') depth++;
                    else if (c == '}')
                    {
                        depth--;
                        if (depth == 0) return i;
                    }
                }
            }

            return -1;
        }

        private static void TrimBlankLines(List<string> lines)
        {
            while (lines.Count > 0 && string.IsNullOrWhiteSpace(lines[0])) lines.RemoveAt(0);
            while (lines.Count > 0 && string.IsNullOrWhiteSpace(lines[lines.Count - 1])) lines.RemoveAt(lines.Count - 1);
        }

        // ============================== 工具方法 ==============================

        private static string BuildClassName(string prefabName)
        {
            string name = prefabName;
            if (name.StartsWith("Panel_", StringComparison.Ordinal) && name.Length > "Panel_".Length)
                name = name.Substring("Panel_".Length) + "Panel";

            return SanitizeIdentifier(name, "GeneratedPanel");
        }

        private static string SanitizeIdentifier(string raw, string fallback)
        {
            if (string.IsNullOrEmpty(raw)) return fallback;

            var sb = new StringBuilder(raw.Length);
            foreach (char c in raw)
            {
                if (char.IsLetterOrDigit(c) || c == '_') sb.Append(c);
            }

            if (sb.Length == 0) return fallback;
            if (char.IsDigit(sb[0])) sb.Insert(0, 'n');
            return sb.ToString();
        }

        private static string SanitizeNamespace(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return string.Empty;

            var parts = raw.Split('.');
            for (int i = 0; i < parts.Length; i++)
                parts[i] = SanitizeIdentifier(parts[i].Trim(), "Generated");

            return string.Join(".", parts);
        }

        private static string NormalizeFolder(string folder)
        {
            return folder.Replace('\\', '/').Trim().TrimEnd('/');
        }

        private static void EnsureFolder(string folder)
        {
            if (AssetDatabase.IsValidFolder(folder)) return;

            var parts = folder.Split('/');
            string current = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = current + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next))
                    AssetDatabase.CreateFolder(current, parts[i]);
                current = next;
            }
        }
    }
}
