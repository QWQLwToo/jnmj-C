using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace Jinnangdai.Common.Installation;

// Fail closed when the current installation supplies no trusted publisher.
// No user-controlled subject-name comparison and no importing certificates.
public static class UpdatePackageTrust
{
    public static void VerifyHash(string path, string expected)
    {
        if (expected.Length != 64 || !expected.All(Uri.IsHexDigit))
            throw new InvalidDataException("官方 Release 未提供有效 SHA-256，已阻止安装；请等待可验证的更新包。");
        using var input = File.OpenRead(path);
        if (!Convert.ToHexString(SHA256.HashData(input)).Equals(expected, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("更新包 SHA-256 不一致，请重新下载。");
    }
    public static void VerifyPublisher(string candidate, string installedClient)
    {
        VerifyAuthenticode(installedClient);
        VerifyAuthenticode(candidate);
        using var installed = new X509Certificate2(X509Certificate.CreateFromSignedFile(installedClient));
        using var update = new X509Certificate2(X509Certificate.CreateFromSignedFile(candidate));
        if (!CryptographicOperations.FixedTimeEquals(SHA256.HashData(installed.PublicKey.ExportSubjectPublicKeyInfo()),
                SHA256.HashData(update.PublicKey.ExportSubjectPublicKeyInfo())))
            throw new InvalidDataException("更新包签名发布者与当前可信客户端不一致，已阻止安装。");
    }
    public static void VerifyAuthenticode(string path)
    {
        nint text = Marshal.StringToCoTaskMemUni(Path.GetFullPath(path));
        nint file = Marshal.AllocCoTaskMem(Marshal.SizeOf<TrustFile>());
        var action = new Guid("00AAC56B-CD44-11D0-8CC2-00C04FC295EE");
        var data = new TrustData { Size = (uint)Marshal.SizeOf<TrustData>(), Ui = 2, Choice = 1,
            File = file, StateAction = 1, Flags = 0x1000 | 0x80 }; // Cached chain, revocation except root.
        try
        {
            Marshal.StructureToPtr(new TrustFile { Size = (uint)Marshal.SizeOf<TrustFile>(), Path = text }, file, false);
            int result = WinVerifyTrust((nint)(-1), in action, ref data);
            if (result != 0) throw new InvalidDataException($"数字签名不可信或撤销状态不可用（0x{result:X8}），已阻止安装。");
        }
        finally
        {
            data.StateAction = 2;
            _ = WinVerifyTrust((nint)(-1), in action, ref data);
            Marshal.FreeCoTaskMem(file); Marshal.FreeCoTaskMem(text);
        }
    }
    [StructLayout(LayoutKind.Sequential)] private struct TrustFile { public uint Size; public nint Path, File, KnownSubject; }
    [StructLayout(LayoutKind.Sequential)] private struct TrustData
    {
        public uint Size; public nint Policy, Sip; public uint Ui, Revocation, Choice;
        public nint File; public uint StateAction; public nint State, Url; public uint Flags, Context; public nint SignatureSettings;
    }
    [DllImport("wintrust.dll", ExactSpelling = true)] private static extern int WinVerifyTrust(nint window, in Guid action, ref TrustData data);
}
