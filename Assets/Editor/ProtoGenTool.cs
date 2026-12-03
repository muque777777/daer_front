using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using Debug = UnityEngine.Debug;

/// <summary>
/// 一键把 Assets/Protos 下的所有 .proto 生成 C# 到 Assets/Scripts/Net/Generated。
/// 新增协议时只需把 .proto 放进 Assets/Protos（可含子目录），再点菜单即可全量重新生成。
/// </summary>
public static class ProtoGenTool
{
    private const string ProtoDirName = "Assets/Protos";
    private const string OutDirName = "Assets/Scripts/Net/Generated";
    private const string ProtocPrefsKey = "ChangPai.ProtocPath";

    [MenuItem("长牌/协议/一键生成 C# 协议代码", false, 1)]
    public static void GenerateFromMenu()
    {
        try
        {
            Generate(true);
        }
        catch (Exception e)
        {
            Debug.LogError("[ProtoGen] 生成失败：" + e.Message);
            EditorUtility.DisplayDialog("协议生成失败", e.Message, "确定");
        }
    }

    /// <summary>命令行入口：Unity.exe -batchmode -quit -projectPath ... -executeMethod ProtoGenTool.GenerateBatch</summary>
    public static void GenerateBatch()
    {
        Generate(false);
    }

    [MenuItem("长牌/协议/打开 Generated 目录", false, 2)]
    public static void OpenOutDir()
    {
        var dir = Path.Combine(ProjectRoot, OutDirName);
        Directory.CreateDirectory(dir);
        EditorUtility.RevealInFinder(dir);
    }

    [MenuItem("长牌/协议/设置 protoc.exe 路径", false, 20)]
    public static void PickProtocPath()
    {
        var path = EditorUtility.OpenFilePanel("选择 protoc.exe", "", "exe");
        if (string.IsNullOrEmpty(path)) return;
        EditorPrefs.SetString(ProtocPrefsKey, path);
        Debug.Log("[ProtoGen] 已保存 protoc 路径：" + path);
    }

    private static string ProjectRoot => Path.GetFullPath(Path.Combine(Application.dataPath, ".."));

    private static void Generate(bool interactive)
    {
        var protoDir = Path.Combine(ProjectRoot, ProtoDirName);
        var outDir = Path.Combine(ProjectRoot, OutDirName);

        if (!Directory.Exists(protoDir))
            throw new Exception("找不到协议目录：" + protoDir);

        var protos = Directory.GetFiles(protoDir, "*.proto", SearchOption.AllDirectories);
        if (protos.Length == 0)
            throw new Exception("协议目录下没有 .proto 文件：" + protoDir);

        var protoc = FindProtoc();
        if (protoc == null)
        {
            const string msg = "未找到 protoc.exe。\n\n" +
                               "请把 protoc.exe 放到 Tools/protoc/bin/protoc.exe，\n" +
                               "或用菜单「长牌/协议/设置 protoc.exe 路径」指定。";
            if (interactive) EditorUtility.DisplayDialog("缺少 protoc", msg, "确定");
            throw new Exception(msg);
        }

        Directory.CreateDirectory(outDir);

        // 先输出到临时目录：protoc 失败时不会破坏现有 Generated 代码。
        var tempOut = Path.Combine(Path.GetTempPath(), "cp-protogen-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempOut);
        try
        {
            var args = BuildArguments(protoDir, tempOut, protos);
            var result = RunProcess(protoc, args);
            if (result.exitCode != 0)
            {
                var error = string.IsNullOrEmpty(result.stderr) ? result.stdout : result.stderr;
                throw new Exception("protoc 返回 " + result.exitCode + "：\n" + error);
            }

            // 生成成功后再替换旧文件，保持 Generated 目录始终可用。
            RemoveStaleGenerated(outDir);
            foreach (var file in Directory.GetFiles(tempOut, "*.cs", SearchOption.AllDirectories))
            {
                string relative = file.Substring(tempOut.Length)
                    .TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                string dest = Path.Combine(outDir, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(dest));
                File.Copy(file, dest, true);
            }
        }
        finally
        {
            try { Directory.Delete(tempOut, true); } catch { /* 临时目录清理失败不影响结果 */ }
        }

        AssetDatabase.Refresh();
        Debug.Log("[ProtoGen] 生成完成：protoc=" + protoc + "\n输出=" + outDir + "\n协议数=" + protos.Length);

        if (interactive)
            EditorUtility.DisplayDialog("协议生成完成", "已生成 " + protos.Length + " 个 .proto 到\n" + OutDirName, "好的");
    }

    /// <summary>protoc 查找顺序：编辑器设置 -> 工程内置 -> 系统 PATH。</summary>
    private static string FindProtoc()
    {
        var saved = EditorPrefs.GetString(ProtocPrefsKey, string.Empty);
        if (!string.IsNullOrEmpty(saved) && File.Exists(saved)) return saved;

        var bundled = Path.Combine(ProjectRoot, "Tools/protoc/bin/protoc.exe");
        if (File.Exists(bundled)) return bundled;

        try
        {
            var result = RunProcess("where", "protoc");
            if (result.exitCode == 0 && !string.IsNullOrEmpty(result.stdout))
            {
                var first = result.stdout.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                if (first.Length > 0 && File.Exists(first[0].Trim())) return first[0].Trim();
            }
        }
        catch
        {
            // 忽略 PATH 探测失败
        }

        return null;
    }

    /// <summary>只删除本工具生成的文件，避免误删手写代码。</summary>
    private static void RemoveStaleGenerated(string outDir)
    {
        foreach (var file in Directory.GetFiles(outDir, "*.cs", SearchOption.AllDirectories))
        {
            string head;
            using (var reader = new StreamReader(file, Encoding.UTF8))
            {
                var buffer = new char[256];
                int read = reader.Read(buffer, 0, buffer.Length);
                head = new string(buffer, 0, read);
            }

            if (head.Contains("// <auto-generated>") || head.Contains("Generated by the protocol buffer compiler"))
            {
                File.Delete(file);
                var meta = file + ".meta";
                if (File.Exists(meta)) File.Delete(meta);
            }
        }
    }

    private static string BuildArguments(string protoDir, string outDir, string[] protos)
    {
        var sb = new StringBuilder();
        sb.Append("-I \"").Append(protoDir).Append("\" ");
        sb.Append("--csharp_out=\"").Append(outDir).Append("\" ");
        foreach (var proto in protos)
            sb.Append('"').Append(proto).Append("\" ");
        return sb.ToString();
    }

    private static (int exitCode, string stdout, string stderr) RunProcess(string fileName, string arguments)
    {
        var psi = new ProcessStartInfo
        {
            FileName = fileName,
            Arguments = arguments,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            WorkingDirectory = ProjectRoot,
        };

        using (var process = Process.Start(psi))
        {
            if (process == null) return (-1, string.Empty, "无法启动进程：" + fileName);
            string stdout = process.StandardOutput.ReadToEnd();
            string stderr = process.StandardError.ReadToEnd();
            process.WaitForExit();
            return (process.ExitCode, stdout, stderr);
        }
    }
}
