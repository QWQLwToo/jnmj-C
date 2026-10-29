using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace Jinnangdai.Common.Security;

/// <summary>
/// 负责语言包资源的加密打包与按需动态释放：
/// 1. 将散乱语言目录递归整合为单个二进制归档；
/// 2. 使用非常规多阶混沌映射与 AES-256-GCM 进行全包加密；
/// 3. 运行时按当前操作系统 UI 语言按需即时解密提取，确保零散乱文件夹且不损失多语言体验。
/// </summary>
public static class LocaleArchiveHelper
{
    private const string LocaleSecret = "Jinnangdai-Locales-Pack-Key-2026-V1";

    /// <summary>
    /// 打包指定的发布目录下的所有语言文件夹为单文件 languages.dat，并使用非常规混淆算法加密。
    /// </summary>
    public static int PackAndEncryptLocales(string baseDir, string outputDatPath, bool removeSourceDirs = true)
    {
        var dirInfo = new DirectoryInfo(baseDir);
        if (!dirInfo.Exists) return 0;

        // 识别包含 .mui 资源文件的语言目录（如 zh-CN, en-us, af-ZA 等）
        var langDirs = dirInfo.GetDirectories()
            .Where(d => d.GetFiles("*.mui", SearchOption.AllDirectories).Length > 0)
            .ToList();

        if (langDirs.Count == 0) return 0;

        var allFiles = new List<(string RelativePath, byte[] Content)>();
        foreach (var dir in langDirs)
        {
            foreach (var file in dir.GetFiles("*", SearchOption.AllDirectories))
            {
                string rel = Path.GetRelativePath(baseDir, file.FullName);
                allFiles.Add((rel, File.ReadAllBytes(file.FullName)));
            }
        }

        using var ms = new MemoryStream();
        using var bw = new BinaryWriter(ms);

        bw.Write(allFiles.Count);
        foreach (var item in allFiles)
        {
            bw.Write(item.RelativePath);
            bw.Write(item.Content.Length);
            bw.Write(item.Content);
        }
        bw.Flush();

        byte[] plainBytes = ms.ToArray();
        byte[] key = EncryptionHelper.DeriveKey(LocaleSecret);
        byte[] encrypted = EncryptionHelper.Encrypt(plainBytes, key);

        string? outDir = Path.GetDirectoryName(outputDatPath);
        if (!string.IsNullOrEmpty(outDir) && !Directory.Exists(outDir))
        {
            Directory.CreateDirectory(outDir);
        }

        File.WriteAllBytes(outputDatPath, encrypted);

        if (removeSourceDirs)
        {
            foreach (var dir in langDirs)
            {
                try
                {
                    dir.Delete(true);
                }
                catch
                {
                    // 忽略占用
                }
            }
        }

        return allFiles.Count;
    }

    /// <summary>
    /// 检查并按需解密释放当前用户文化（默认包含 zh-CN 与当前系统文化）的语言资源。
    /// </summary>
    public static void EnsureCurrentLocale(string appDir)
    {
        string datPath = Path.Combine(appDir, "languages.dat");
        if (!File.Exists(datPath)) return;

        string currentCulture = CultureInfo.CurrentUICulture.Name;
        // 常用预设：优先确保 zh-CN 与当前系统文化可用
        var targetCultures = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "zh-CN" };
        if (!string.IsNullOrEmpty(currentCulture))
        {
            targetCultures.Add(currentCulture);
        }

        bool needExtract = targetCultures.Any(c => !Directory.Exists(Path.Combine(appDir, c)));
        if (!needExtract) return;

        try
        {
            byte[] encrypted = File.ReadAllBytes(datPath);
            byte[] key = EncryptionHelper.DeriveKey(LocaleSecret);
            byte[] plain = EncryptionHelper.Decrypt(encrypted, key);

            using var ms = new MemoryStream(plain);
            using var br = new BinaryReader(ms);

            int fileCount = br.ReadInt32();
            for (int i = 0; i < fileCount; i++)
            {
                string relPath = br.ReadString();
                int len = br.ReadInt32();
                byte[] content = br.ReadBytes(len);

                // 判断是否属于需要释放的目标语言
                string firstSegment = relPath.Split(new[] { '/', '\\' }, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "";
                if (targetCultures.Contains(firstSegment))
                {
                    string targetFile = Path.Combine(appDir, relPath);
                    string? targetFolder = Path.GetDirectoryName(targetFile);
                    if (!string.IsNullOrEmpty(targetFolder) && !Directory.Exists(targetFolder))
                    {
                        Directory.CreateDirectory(targetFolder);
                    }
                    if (!File.Exists(targetFile))
                    {
                        File.WriteAllBytes(targetFile, content);
                    }
                }
            }

            // 安全清理明文
            Array.Clear(plain, 0, plain.Length);
        }
        catch
        {
            // 容错降级
        }
    }
}
