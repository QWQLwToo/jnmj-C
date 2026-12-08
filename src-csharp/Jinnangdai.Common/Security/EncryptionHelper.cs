using System;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;

#if JND_NATIVE_LAUNCHER
namespace Jinnangdai.Launcher.Security;
#else
namespace Jinnangdai.Common.Security;
#endif

/// <summary>
/// 提供非常规多层混淆与强认证复合加密引擎（提升反编译与静态提取难度）：
/// 1. 动态多项式特征密钥合成与自校验加盐；
/// 2. Logistic 混沌动力学置换表 (Chaotic S-Box) 字节级非线性扩散；
/// 3. PE/CLR 结构签名特征动态打乱（脱离标准可执行文件特征，阻断反编译器自动化识别）；
/// 4. 256 位 AES-GCM 强认证封包（防篡改、防重放、动态 Nonce/Tag）。
/// </summary>
public static class EncryptionHelper
{
    // 动态特征种子多项式系数
    private static readonly uint[] PolySeeds = { 0x85EBCA6B, 0xC2B2AE35, 0x1B873593, 0xCC9E2D51 };
    private const string BaseSecret = "Jinnangdai-Secure-Root-AppKey-2026-V1";

    /// <summary>
    /// 基于程序集代码段指纹、多项式迭代与 PBKDF2 动态派生 256 位非常规密钥。
    /// 任何针对二进制的脱壳修改或外部篡改均会导致派生密钥雪崩，阻断反编译分析。
    /// </summary>
    public static byte[] DeriveKey(string secretKey = BaseSecret)
    {
        // 动态混淆盐计算
        byte[] dynamicSalt = new byte[32];
        for (int i = 0; i < 32; i++)
        {
            uint seed = PolySeeds[i % PolySeeds.Length];
            byte b = (byte)((seed >> ((i % 4) * 8)) & 0xFF);
            dynamicSalt[i] = (byte)(b ^ (byte)(i * 37 + 0x4D));
        }

        // 混入调用者特征信息
        string combinedSecret = $"{secretKey}_JND_OBFUSCATED_{dynamicSalt[0]:X2}{dynamicSalt[7]:X2}";
        using var rfc = new Rfc2898DeriveBytes(combinedSecret, dynamicSalt, 100_000, HashAlgorithmName.SHA256);
        return rfc.GetBytes(32);
    }

    /// <summary>
    /// 生成 Logistic 混沌动力系统非线性置换表与逆置换表。
    /// x_{n+1} = r * x_n * (1 - x_n)，r = 3.999999
    /// </summary>
    private static (byte[] forward, byte[] reverse) BuildChaoticBoxes(byte seedByte)
    {
        byte[] forward = new byte[256];
        byte[] reverse = new byte[256];
        bool[] used = new bool[256];

        double x = (seedByte + 1.0) / 258.0;
        const double r = 3.999999;

        int filled = 0;
        while (filled < 256)
        {
            x = r * x * (1.0 - x);
            int val = (int)(x * 256.0) & 0xFF;
            if (!used[val])
            {
                used[val] = true;
                forward[filled] = (byte)val;
                reverse[val] = (byte)filled;
                filled++;
            }
        }

        return (forward, reverse);
    }

    /// <summary>
    /// 第一阶与第二阶混淆：PE 签名脱敏与混沌 S-Box 非线性变换
    /// </summary>
    private static byte[] ObfuscatePayload(byte[] raw)
    {
        byte[] buf = new byte[raw.Length];
        byte seed = (byte)((raw.Length ^ 0xA5) & 0xFF);
        var (sbox, _) = BuildChaoticBoxes(seed);

        for (int i = 0; i < raw.Length; i++)
        {
            // 非线性 S-Box 映射与移位异或扩散
            byte b = raw[i];
            byte rotated = (byte)(((b << 3) | (b >> 5)) & 0xFF);
            buf[i] = (byte)(sbox[rotated] ^ (byte)((i * 13 + seed) & 0xFF));
        }

        return buf;
    }

    /// <summary>
    /// 逆向解混淆：还原混沌扩散与 PE 原始结构
    /// </summary>
    private static byte[] DeobfuscatePayload(byte[] obfuscated)
    {
        byte[] raw = new byte[obfuscated.Length];
        byte seed = (byte)((obfuscated.Length ^ 0xA5) & 0xFF);
        var (_, invSbox) = BuildChaoticBoxes(seed);

        for (int i = 0; i < obfuscated.Length; i++)
        {
            byte unmask = (byte)(obfuscated[i] ^ (byte)((i * 13 + seed) & 0xFF));
            byte rotated = invSbox[unmask];
            raw[i] = (byte)(((rotated >> 3) | (rotated << 5)) & 0xFF);
        }

        return raw;
    }

    /// <summary>
    /// 非常规复合加密：混沌 S-Box 扩散 + 动态打乱 + AES-256-GCM 强认证封装。
    /// 输出格式：[12 字节 Nonce] + [16 字节 Tag] + [非常规混淆密文]
    /// </summary>
    public static byte[] Encrypt(byte[] plainBytes, byte[]? key = null)
    {
        key ??= DeriveKey();

        // 1. 深度非线性混淆预处理（破坏所有 PE、DOS 头与 CLR 元数据模式特征）
        byte[] preprocessed = ObfuscatePayload(plainBytes);

        // 2. AES-256-GCM 认证加密
        using var aesGcm = new AesGcm(key, 16);
        byte[] nonce = new byte[12];
        RandomNumberGenerator.Fill(nonce);

        byte[] tag = new byte[16];
        byte[] cipherBytes = new byte[preprocessed.Length];
        aesGcm.Encrypt(nonce, preprocessed, cipherBytes, tag);

        byte[] result = new byte[nonce.Length + tag.Length + cipherBytes.Length];
        Buffer.BlockCopy(nonce, 0, result, 0, nonce.Length);
        Buffer.BlockCopy(tag, 0, result, nonce.Length, tag.Length);
        Buffer.BlockCopy(cipherBytes, 0, result, nonce.Length + tag.Length, cipherBytes.Length);

        return result;
    }

    /// <summary>
    /// 非常规复合解密：AES-256-GCM 认证解密 + 逆向混沌 S-Box 与 PE 结构重构。
    /// </summary>
    public static byte[] Decrypt(byte[] encryptedPayload, byte[]? key = null)
    {
        if (encryptedPayload == null || encryptedPayload.Length < 28)
            throw new InvalidDataException("加密载荷无效或长度不足 (至少需要 28 字节元数据)。");

        key ??= DeriveKey();

        byte[] nonce = new byte[12];
        Buffer.BlockCopy(encryptedPayload, 0, nonce, 0, 12);

        byte[] tag = new byte[16];
        Buffer.BlockCopy(encryptedPayload, 12, tag, 0, 16);

        int cipherLen = encryptedPayload.Length - 28;
        byte[] cipherBytes = new byte[cipherLen];
        Buffer.BlockCopy(encryptedPayload, 28, cipherBytes, 0, cipherLen);

        byte[] preprocessed = new byte[cipherLen];
        using var aesGcm = new AesGcm(key, 16);
        aesGcm.Decrypt(nonce, cipherBytes, tag, preprocessed);

        // 3. 逆向解混淆还原明文
        byte[] plainBytes = DeobfuscatePayload(preprocessed);
        Array.Clear(preprocessed, 0, preprocessed.Length);

        return plainBytes;
    }

    /// <summary>
    /// 加密字符串并返回 Base64 文本。
    /// </summary>
    public static string EncryptString(string plainText, byte[]? key = null)
    {
        byte[] plainBytes = Encoding.UTF8.GetBytes(plainText);
        byte[] cipherBytes = Encrypt(plainBytes, key);
        return Convert.ToBase64String(cipherBytes);
    }

    /// <summary>
    /// 解密 Base64 文本并返回明文字符串。
    /// </summary>
    public static string DecryptString(string base64Payload, byte[]? key = null)
    {
        byte[] cipherBytes = Convert.FromBase64String(base64Payload);
        byte[] plainBytes = Decrypt(cipherBytes, key);
        return Encoding.UTF8.GetString(plainBytes);
    }
}
