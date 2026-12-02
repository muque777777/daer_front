using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using UnityEditor;
using UnityEngine;
using WeChatWASM;
using Debug = UnityEngine.Debug;

namespace ChangPai.EditorTools
{
    /// <summary>
    /// 微信小游戏一键构建：调用官方 SDK 的 DoExport（WebGL 构建 + 转小游戏），
    /// 成功后用微信开发者工具打开产物目录。
    /// </summary>
    public static class WeChatMiniGamePublisher
    {
        private const string ConfigAssetPath = "Assets/WX-WASM-SDK-V2/Editor/MiniGameConfig.asset";
        private const string OutputFolder = "wxbuild";
        private const string CliPathPrefKey = "ChangPai.WeChatDevTools.CliPath";

        [MenuItem("长牌/微信小游戏/一键构建并打开微信开发者工具", false, 30)]
        public static void BuildAndOpen()
        {
            if (!Build()) return;

            string projectDir = ResolveProjectDirectory(Path.Combine(ProjectRoot, OutputFolder));
            OpenInDevTools(projectDir);
        }

        [MenuItem("长牌/微信小游戏/设置微信开发者工具路径…", false, 31)]
        public static void SelectDevToolsCli()
        {
            string current = EditorPrefs.GetString(CliPathPrefKey, string.Empty);
            string startDir = string.IsNullOrEmpty(current)
                ? Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86)
                : Path.GetDirectoryName(current);

            string picked = EditorUtility.OpenFilePanel("选择微信开发者工具 cli.bat", startDir, "bat");
            if (string.IsNullOrEmpty(picked)) return;

            EditorPrefs.SetString(CliPathPrefKey, picked);
            Debug.Log("[微信小游戏] 已保存开发者工具路径：" + picked);
        }

        private static bool Build()
        {
            string activeTarget = EditorUserBuildSettings.activeBuildTarget.ToString();
            Debug.Log("[微信小游戏] 当前构建平台：" + activeTarget);
            if (!activeTarget.Contains("MiniGame"))
            {
                EditorUtility.DisplayDialog(
                    "微信小游戏",
                    "当前构建平台是 " + activeTarget + "。\n请先在 Build Settings 切换到“微信小游戏”平台。",
                    "知道了");
                return false;
            }

            string outputDir = Path.Combine(ProjectRoot, OutputFolder);
            if (!ApplyExportPath(outputDir))
            {
                EditorUtility.DisplayDialog("微信小游戏", "没有找到或无法写入 MiniGameConfig.asset 的导出路径配置。", "知道了");
                return false;
            }

            // 官方 SDK 的完整导出流程：构建 WebGL -> 转换为微信小游戏工程
            // 微信小游戏（GLES2）不支持 Linear 色彩空间，构建期间临时切到 Gamma
            ColorSpace originalColorSpace = PlayerSettings.colorSpace;
            bool colorSpaceChanged = originalColorSpace != ColorSpace.Gamma;
            if (colorSpaceChanged)
            {
                Debug.LogWarning("[微信小游戏] 微信小游戏需要 Gamma 色彩空间，构建期间临时切换，结束后恢复 " + originalColorSpace + "。");
                PlayerSettings.colorSpace = ColorSpace.Gamma;
            }

            WXConvertCore.WXExportError result;
            try
            {
                result = WXConvertCore.DoExport();
            }
            finally
            {
                if (colorSpaceChanged)
                    PlayerSettings.colorSpace = originalColorSpace;
            }
            if (result != WXConvertCore.WXExportError.SUCCEED)
            {
                Debug.LogError("[微信小游戏] 导出失败：" + result + "，详见 Console。");
                EditorUtility.DisplayDialog("微信小游戏", "导出失败：" + result + "\n请查看 Console 了解原因。", "知道了");
                return false;
            }

            Debug.Log("[微信小游戏] 导出完成：" + outputDir);
            return true;
        }

        /// <summary>把导出路径写入 SDK 配置，DoExport 依赖 relativeDST 非空。</summary>
        private static bool ApplyExportPath(string absoluteOutputDir)
        {
            var config = AssetDatabase.LoadAssetAtPath<ScriptableObject>(ConfigAssetPath);
            if (config == null)
            {
                Debug.LogError("[微信小游戏] 找不到配置文件：" + ConfigAssetPath);
                return false;
            }

            var serialized = new SerializedObject(config);
            SerializedProperty relativeDst = serialized.FindProperty("ProjectConf.relativeDST");
            SerializedProperty dst = serialized.FindProperty("ProjectConf.DST");
            if (relativeDst == null || dst == null)
            {
                Debug.LogError("[微信小游戏] MiniGameConfig 中缺少 ProjectConf.relativeDST / DST 字段。");
                return false;
            }

            relativeDst.stringValue = OutputFolder;
            dst.stringValue = absoluteOutputDir;
            serialized.ApplyModifiedProperties();

            EditorUtility.SetDirty(config);
            AssetDatabase.SaveAssets();
            return true;
        }

        /// <summary>找到产物里可直接被开发者工具导入的目录（含 game.js）。</summary>
        public static string ResolveProjectDirectory(string outputPath)
        {
            if (string.IsNullOrEmpty(outputPath)) return null;

            if (File.Exists(Path.Combine(outputPath, "game.js")))
                return outputPath;

            string minigameDir = Path.Combine(outputPath, "minigame");
            if (File.Exists(Path.Combine(minigameDir, "game.js")))
                return minigameDir;

            if (!Directory.Exists(outputPath)) return null;

            foreach (string dir in Directory.GetDirectories(outputPath))
            {
                if (File.Exists(Path.Combine(dir, "game.js")))
                    return dir;
            }

            return null;
        }

        /// <summary>用微信开发者工具打开指定小游戏工程目录。</summary>
        public static void OpenInDevTools(string projectDir)
        {
            if (string.IsNullOrEmpty(projectDir))
            {
                Debug.LogError("[微信小游戏] 没有找到含 game.js 的产物目录，无法打开开发者工具。");
                return;
            }

            string cli = FindDevToolsCli();
            if (cli == null)
            {
                bool openDownloadPage = EditorUtility.DisplayDialog(
                    "未找到微信开发者工具",
                    "没有检测到微信开发者工具（cli.bat）。\n请先安装开发者工具，或用菜单“长牌/微信小游戏/设置微信开发者工具路径…”手动指定。\n\n是否打开官方下载页？",
                    "打开下载页",
                    "取消");
                if (openDownloadPage)
                    Application.OpenURL("https://developers.weixin.qq.com/miniprogram/dev/devtools/download.html");
                return;
            }

            try
            {
                // cli.bat 需要通过 cmd 调用，才能正确接收参数
                var startInfo = new ProcessStartInfo
                {
                    FileName = "cmd.exe",
                    Arguments = "/c \"\"" + cli + "\" open --project \"" + projectDir + "\"\"",
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                };

                using (Process process = Process.Start(startInfo))
                {
                    if (process == null)
                    {
                        Debug.LogError("[微信小游戏] 启动开发者工具失败。");
                        return;
                    }

                    string stdout = process.StandardOutput.ReadToEnd();
                    string stderr = process.StandardError.ReadToEnd();
                    process.WaitForExit();

                    string message = stdout + stderr;

                    // cli.bat 出错时退出码也可能是 0，所以优先按输出内容判断
                    if (message.Contains("service port") || message.Contains("服务端口"))
                    {
                        bool openGuide = EditorUtility.DisplayDialog(
                            "微信开发者工具未就绪",
                            "开发者工具的“服务端口”未开启，无法用命令行打开工程。\n\n请在开发者工具中：设置 → 安全设置 → 开启“服务端口”，并确认已登录。\n\n是否打开命令行调用说明？",
                            "打开说明",
                            "取消");
                        if (openGuide)
                            Application.OpenURL("https://developers.weixin.qq.com/miniprogram/dev/devtools/cli.html");
                        return;
                    }

                    if (process.ExitCode != 0 || message.Contains("[error]"))
                    {
                        Debug.LogError("[微信小游戏] 开发者工具打开失败（exit " + process.ExitCode + "）：" + message);
                        return;
                    }

                    Debug.Log("[微信小游戏] 已用微信开发者工具打开：" + projectDir);
                }
            }
            catch (Exception exception)
            {
                Debug.LogError("[微信小游戏] 调用开发者工具异常：" + exception.Message);
            }
        }

        private static string FindDevToolsCli()
        {
            string saved = EditorPrefs.GetString(CliPathPrefKey, string.Empty);
            if (!string.IsNullOrEmpty(saved) && File.Exists(saved))
                return saved;

            foreach (string candidate in CandidateCliPaths())
            {
                if (File.Exists(candidate))
                {
                    EditorPrefs.SetString(CliPathPrefKey, candidate);
                    return candidate;
                }
            }

            return null;
        }

        private static IEnumerable<string> CandidateCliPaths()
        {
            var roots = new List<string>
            {
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                @"D:\Program Files (x86)",
                @"D:\Program Files",
                @"D:\",
                @"E:\",
                @"C:\",
            };

            var folderNames = new[] { "微信web开发者工具", "微信开发者工具" };

            foreach (string root in roots)
            {
                if (string.IsNullOrEmpty(root)) continue;

                foreach (string folderName in folderNames)
                {
                    yield return Path.Combine(root, "Tencent", folderName, "cli.bat");
                    yield return Path.Combine(root, folderName, "cli.bat");
                }
            }
        }

        private static string ProjectRoot =>
            Directory.GetParent(Application.dataPath).FullName;
    }
}
