using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Jinnangdai.Common.Security;

/// <summary>
/// 负责敏感业务脚本 (payload) 的加密打包与内存级安全装载：
/// 1. 将 daxiaochao.user.js、jinnangdai.runtime.js、unified-login.user.js 整合加密为单文件 payload.dat；
/// 2. 运行时完全纯内存解密读取，杜绝向磁盘释放明文 JS 文件，防止业务逻辑泄露。
/// </summary>
public static class PayloadArchiveHelper
{
    private const string PayloadSecret = "Jinnangdai-Payload-Pack-Key-2026-V1";

    public static int PackAndEncryptPayload(string payloadDir, string outputDatPath)
    {
        if (!Directory.Exists(payloadDir)) return 0;

        var files = Directory.GetFiles(payloadDir, "*.*", SearchOption.TopDirectoryOnly);
        if (files.Length == 0) return 0;

        var allFiles = new List<(string FileName, byte[] Content)>();
        foreach (var file in files)
        {
            string name = Path.GetFileName(file);
            allFiles.Add((name, File.ReadAllBytes(file)));
        }

        using var ms = new MemoryStream();
        using var bw = new BinaryWriter(ms, Encoding.UTF8);

        bw.Write(allFiles.Count);
        foreach (var item in allFiles)
        {
            bw.Write(item.FileName);
            bw.Write(item.Content.Length);
            bw.Write(item.Content);
        }
        bw.Flush();

        byte[] plainBytes = ms.ToArray();
        byte[] key = EncryptionHelper.DeriveKey(PayloadSecret);
        byte[] encrypted = EncryptionHelper.Encrypt(plainBytes, key);

        string? outDir = Path.GetDirectoryName(outputDatPath);
        if (!string.IsNullOrEmpty(outDir) && !Directory.Exists(outDir))
        {
            Directory.CreateDirectory(outDir);
        }

        File.WriteAllBytes(outputDatPath, encrypted);
        Array.Clear(plainBytes, 0, plainBytes.Length);

        return allFiles.Count;
    }

    public static Dictionary<string, string> DecryptAndLoadPayload(string payloadDatPath)
    {
        if (!File.Exists(payloadDatPath)) return new(StringComparer.OrdinalIgnoreCase);
        return DecryptAndLoadPayload(File.ReadAllBytes(payloadDatPath));
    }

    public static Dictionary<string, string> DecryptAndLoadPayload(byte[] encrypted)
        => ReadPayload(encrypted);

    internal static Dictionary<string, string> ReadPayload(byte[] encrypted, string? entry = null,
        string? headerOnlyEntry = null)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        byte[] key = EncryptionHelper.DeriveKey(PayloadSecret);
        byte[] plainBytes = EncryptionHelper.Decrypt(encrypted, key);

        try
        {
            using var ms = new MemoryStream(plainBytes);
            using var br = new BinaryReader(ms, Encoding.UTF8);

            int count = br.ReadInt32();
            if (count is < 1 or > 64) throw new InvalidDataException("资源条目数无效。");
            for (int i = 0; i < count; i++)
            {
                string fileName = br.ReadString();
                int len = br.ReadInt32();
                if (len < 0 || len > ms.Length - ms.Position) throw new InvalidDataException("资源条目长度无效。");
                int offset = checked((int)ms.Position);
                ms.Position += len;
                if (entry != null && !entry.Equals(fileName, StringComparison.OrdinalIgnoreCase)) continue;
                int countToDecode = fileName.Equals(headerOnlyEntry, StringComparison.OrdinalIgnoreCase)
                    ? Math.Min(len, 4096) : len;
                result[fileName] = Encoding.UTF8.GetString(plainBytes.AsSpan(offset, countToDecode));
            }
        }
        finally
        {
            Array.Clear(plainBytes, 0, plainBytes.Length);
        }

        return result;
    }
}
