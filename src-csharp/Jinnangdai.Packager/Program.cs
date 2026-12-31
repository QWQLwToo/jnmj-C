using System;
using System.IO;
using Jinnangdai.Common.Security;

namespace Jinnangdai.Packager;

public static class Program
{
    public static int Main(string[] args)
    {
        if (args.Length == 3 && args[0] == "--preflight-update")
        {
            try { Jinnangdai.Common.Installation.ReleasePackage.PreflightTarget(args[1], args[2]); return 0; }
            catch (Exception ex) { Console.Error.WriteLine(ex.Message); return 1; }
        }
        if (args.Length == 2 && args[0] == "--retire-legacy")
        {
            try { Jinnangdai.Common.Installation.ReleasePackage.RetireLegacyAssets(args[1]); return 0; }
            catch (Exception ex) { Console.Error.WriteLine(ex.Message); return 1; }
        }
        if (args.Length == 3 && args[0] == "--pack-ui")
        {
            try { UiResourceArchive.Pack(args[1], args[2]); return 0; }
            catch (Exception ex) { Console.Error.WriteLine(ex.Message); return 1; }
        }
        if (args.Length == 3 && args[0] == "--assemble-login")
        {
            try { Jinnangdai.Common.Runtime.LoginBridgeBundle.Write(args[1], args[2]); return 0; }
            catch (Exception ex) { Console.Error.WriteLine(ex.Message); return 1; }
        }
        if (args.Length == 3 && args[0] == "--pack-native-resources")
        {
            try { RuntimeResourceArchive.Pack(args[1], args[2], removeSource: true); return 0; }
            catch (Exception ex) { Console.Error.WriteLine(ex.Message); return 1; }
        }
        if (args.Length >= 2 && args[0] is "--write-manifest" or "--validate-release" or "--installer-include")
        {
            try
            {
                if (args[0] == "--write-manifest")
                {
                    RuntimeResourceArchive.ReadFromAssembly(Path.Combine(args[1], "Jinnangdai.Resources.dll"));
                    Jinnangdai.Common.Installation.ReleasePackage.WriteManifest(args[1]);
                }
                else if (args[0] == "--installer-include") Jinnangdai.Common.Installation.ReleasePackage.WriteInstallerInclude(args[1], args[2]);
                else Jinnangdai.Common.Installation.ReleasePackage.Validate(args[1]);
                return 0;
            }
            catch (Exception ex) { Console.Error.WriteLine(ex.Message); return 1; }
        }
        Console.WriteLine("========================================");
        Console.WriteLine(" 锦囊妙计 核心资源非常规加密打包工具 ");
        Console.WriteLine("========================================");

        if (args.Length > 0 && (args[0] == "--pack-languages" || args[0] == "--pack-locales"))
        {
            string distDir = args.Length > 1 ? args[1] : "dist-win-x64";
            string outputDat = args.Length > 2 ? args[2] : Path.Combine(distDir, "languages.dat");

            Console.WriteLine($"[1/2] 正在扫描并打包语言包子目录: {distDir} -> {outputDat}");
            try
            {
                int fileCount = LocaleArchiveHelper.PackAndEncryptLocales(distDir, outputDat, removeSourceDirs: true);
                Console.ForegroundColor = ConsoleColor.Green;
                Console.WriteLine($"[2/2] 成功整合并非常规加密 {fileCount} 个语言文件至 {outputDat}！");
                Console.ResetColor();
                return 0;
            }
            catch (Exception ex)
            {
                Console.ForegroundColor = ConsoleColor.Red;
                Console.WriteLine($"[异常] 语言包打包失败: {ex.Message}");
                Console.ResetColor();
                return 3;
            }
        }

        if (args.Length > 0 && args[0] == "--pack-payload")
        {
            string payloadDir = args.Length > 1 ? args[1] : "payload";
            string outputDat = args.Length > 2 ? args[2] : "payload.dat";

            Console.WriteLine($"[1/2] 正在扫描并混沌加密敏感脚本: {payloadDir} -> {outputDat}");
            try
            {
                int fileCount = PayloadArchiveHelper.PackAndEncryptPayload(payloadDir, outputDat);
                Console.ForegroundColor = ConsoleColor.Green;
                Console.WriteLine($"[2/2] 成功打包并非常规加密 {fileCount} 个敏感业务脚本至 {outputDat}！");
                Console.ResetColor();
                return 0;
            }
            catch (Exception ex)
            {
                Console.ForegroundColor = ConsoleColor.Red;
                Console.WriteLine($"[异常] 敏感脚本打包失败: {ex.Message}");
                Console.ResetColor();
                return 4;
            }
        }

        string inputDll = args.Length > 0 ? args[0] : "Jinnangdai.Core.dll";
        string outputBin = args.Length > 1 ? args[1] : "Jinnangdai.Core.bin";

        if (!File.Exists(inputDll))
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine($"[错误] 找不到输入 DLL 文件: {inputDll}");
            Console.ResetColor();
            return 1;
        }

        try
        {
            Console.WriteLine($"[1/3] 正在读取原始程序集: {inputDll}");
            byte[] plainBytes = File.ReadAllBytes(inputDll);
            Console.WriteLine($"      大小: {plainBytes.Length} 字节");

            Console.WriteLine("[2/3] 正在使用 Logistic 混沌 S-Box 与非常规 AES-256-GCM 混淆算法加密核心二进制...");
            byte[] key = EncryptionHelper.DeriveKey();
            byte[] encryptedBytes = EncryptionHelper.Encrypt(plainBytes, key);
            Console.WriteLine($"      密文大小: {encryptedBytes.Length} 字节");

            Console.WriteLine($"[3/3] 正在写入加密二进制文件: {outputBin}");
            string? outDir = Path.GetDirectoryName(outputBin);
            if (!string.IsNullOrEmpty(outDir) && !Directory.Exists(outDir))
            {
                Directory.CreateDirectory(outDir);
            }
            File.WriteAllBytes(outputBin, encryptedBytes);

            Console.ForegroundColor = ConsoleColor.Green;
            Console.WriteLine("[成功] 核心二进制 DLL 加密完成！");
            Console.ResetColor();
            return 0;
        }
        catch (Exception ex)
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine($"[异常] 加密打包失败: {ex.Message}");
            Console.ResetColor();
            return 2;
        }
    }
}
