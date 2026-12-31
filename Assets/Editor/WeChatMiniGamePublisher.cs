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
            if (!BuildInternal(true)) return;

            string projectDir = ResolveProjectDirectory(Path.Combine(ProjectRoot, OutputFolder));
            OpenInDevTools(projectDir);
        }

        /// <summary>只执行导出构建，不打开开发者工具（供命令行/自动化验证使用）。</summary>
        public static void BuildOnly()
        {
            if (!BuildInternal(false) && Application.isBatchMode) EditorApplication.Exit(1);
        }

        /// <summary>
        /// 外部自动化入口：创建 Temp/wxbuild.flag 即可让编辑器执行一次一键构建，
        /// 结果写入 Temp/wxbuild.result（SUCCEED / FAILED）。
        /// </summary>
        [InitializeOnLoadMethod]
        private static void WatchBuildFlag()
        {
            EditorApplication.update += CheckBuildFlag;
        }

        private static int _flagCheckCountdown;

        private static void CheckBuildFlag()
        {
            // 每 30 帧检查一次即可，避免每帧访问磁盘
            if (++_flagCheckCountdown < 30) return;
            _flagCheckCountdown = 0;

            string flagPath = Path.Combine(ProjectRoot, "Temp/wxbuild.flag");
            if (!File.Exists(flagPath)) return;

            File.Delete(flagPath);
            Debug.Log("[微信小游戏] 检测到 wxbuild.flag，开始一键构建");

            bool ok;
            try
            {
                ok = BuildInternal(false);
            }
            catch (Exception exception)
            {
                Debug.LogError("[微信小游戏] 自动构建异常：" + exception);
                ok = false;
            }
            File.WriteAllText(Path.Combine(ProjectRoot, "Temp/wxbuild.result"), ok ? "SUCCEED" : "FAILED");
            Debug.Log("[微信小游戏] 自动构建结束：" + (ok ? "SUCCEED" : "FAILED"));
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

        /// <summary>
        /// 允许 WebGL 使用 HTTP 明文请求，否则局域网调试会被 Unity 的
        /// “Insecure connection not allowed” 拦截。正式环境应改用 HTTPS。
        /// </summary>
        private static void EnsureInsecureHttpAllowed()
        {
            var assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset");
            if (assets == null || assets.Length == 0) return;

            var settings = new SerializedObject(assets[0]);
            var property = settings.FindProperty("insecureHttpOption");
            if (property == null || property.intValue == 2) return;

            property.intValue = 2; // 0=禁止 1=仅开发构建 2=始终允许
            settings.ApplyModifiedProperties();
            AssetDatabase.SaveAssets();
            Debug.Log("[微信小游戏] 已允许 WebGL 明文 HTTP 请求（仅用于局域网调试，正式环境请改用 HTTPS）。");
        }

        private static bool BuildInternal(bool interactive)
        {
            string activeTarget = EditorUserBuildSettings.activeBuildTarget.ToString();
            Debug.Log("[微信小游戏] 当前构建平台：" + activeTarget);
            if (!activeTarget.Contains("MiniGame"))
            {
                const string message = "当前构建平台不是微信小游戏，请先在 Build Settings 切换平台。";
                Debug.LogError("[微信小游戏] " + message);
                if (interactive) EditorUtility.DisplayDialog("微信小游戏", message, "知道了");
                return false;
            }

            string outputDir = Path.Combine(ProjectRoot, OutputFolder);
            if (!ApplyExportPath(outputDir))
            {
                const string message = "没有找到或无法写入 MiniGameConfig.asset 的导出路径配置。";
                if (interactive) EditorUtility.DisplayDialog("微信小游戏", message, "知道了");
                return false;
            }

            EnsureInsecureHttpAllowed();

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
                string message = "导出失败：" + result + "，详见 Console。";
                Debug.LogError("[微信小游戏] " + message);
                if (interactive) EditorUtility.DisplayDialog("微信小游戏", "导出失败：" + result + "\n请查看 Console 了解原因。", "知道了");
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
