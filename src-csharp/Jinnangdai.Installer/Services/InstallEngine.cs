using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Win32;
using Jinnangdai.Common;
using Jinnangdai.Common.Installation;

namespace Jinnangdai.Installer.Services;

public static class InstallEngine
{
    private const string AppName = "锦囊妙计 · 三国杀微端";
    private const string RegistryKeyName = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\Jinnangdai";

    public static bool IsInstalled(out string? installPath)
    {
        installPath = null;
        using var key = Registry.CurrentUser.OpenSubKey(RegistryKeyName);
        if (key != null)
        {
            installPath = key.GetValue("InstallLocation") as string;
            return !string.IsNullOrEmpty(installPath) && Directory.Exists(installPath);
        }
        return false;
    }

    public static void CloseRunningProcesses()
    {
        foreach (var name in new[] { "Jinnangdai.Client", "Jinnangdai.Shell" })
        {
            var processes = Process.GetProcessesByName(name);
            foreach (var p in processes)
            {
                using (p)
                {
                    if (p.SessionId != Process.GetCurrentProcess().SessionId) continue;
                    p.CloseMainWindow();
                    if (!p.WaitForExit(15000)) throw new IOException("客户端尚未关闭，请先关闭所有游戏窗口后重试安装或卸载。");
                }
            }
        }
    }

    public static void ExecuteInstall(string targetDir, bool createShortcuts = true, bool isSilent = false, Action<int, string>? onProgress = null)
    {
        string sourceDir = AppDomain.CurrentDomain.BaseDirectory;
        targetDir = Path.GetFullPath(targetDir);
        InstallPayloadPolicy.ValidateSeparateDirectories(sourceDir, targetDir);
        InstallPayloadPolicy.ValidateDirectory(sourceDir);
        ReleasePackage.PreflightTarget(targetDir, sourceDir);
        if (File.Exists(Path.Combine(sourceDir, ReleasePackage.ManifestName))) ReleasePackage.Validate(sourceDir);
        onProgress?.Invoke(10, "正在检查运行中的程序...");
        CloseRunningProcesses();

        onProgress?.Invoke(25, "正在准备安装目录...");
        Directory.CreateDirectory(targetDir);

        onProgress?.Invoke(50, "正在安装核心程序与加密二进制文件...");

        InstallerMaintenance.RetireLegacyUiAssets(targetDir, Path.Combine(targetDir, ReleasePackage.ManifestName),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "jinnangdai-micro", "retired-assets"));
        // 复制 Shell 与依赖
        var copyFailures = new List<string>();
        CopyDirectoryFiles(sourceDir, targetDir, copyFailures);
        if (copyFailures.Count > 0)
        {
            throw new IOException($"安装文件复制失败（{copyFailures.Count} 项）：{string.Join("; ", copyFailures.Take(5))}");
        }
        // 覆盖旧目录时也验证最终内容，绝不把历史残留的工程文件留在安装目录里。
        InstallPayloadPolicy.ValidateDirectory(targetDir);

        ReleasePackage.RetireLegacyAssets(targetDir);

        string exePath = Path.Combine(targetDir, "Jinnangdai.exe");
        if (!File.Exists(exePath))
        {
            exePath = Path.Combine(targetDir, "Jinnangdai.Client.exe");
        if (!File.Exists(exePath)) exePath = Path.Combine(targetDir, "Jinnangdai.Shell.exe");
        }

        // 复制自身为卸载器
        string currentExe = Process.GetCurrentProcess().MainModule?.FileName ?? "";
        string uninstallerPath = Path.Combine(targetDir, "Uninstall.exe");
        if (!string.IsNullOrEmpty(currentExe) && File.Exists(currentExe))
        {
            try { File.Copy(currentExe, uninstallerPath, true); } catch { /* ignored */ }
        }

        if (createShortcuts && File.Exists(exePath))
        {
            onProgress?.Invoke(80, "正在创建桌面与开始菜单快捷方式...");
            CreateShortcut(exePath, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), $"{AppName}.lnk"));
            string startMenuDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.StartMenu), "Programs");
            CreateShortcut(exePath, Path.Combine(startMenuDir, $"{AppName}.lnk"));
        }

        onProgress?.Invoke(90, "正在注册系统卸载信息...");
        RegisterUninstaller(targetDir, exePath, uninstallerPath);

        onProgress?.Invoke(100, "安装与覆盖升级完成！");
    }

    private static void CopyDirectoryFiles(string sourceDir, string targetDir, List<string> failures)
    {
        foreach (var file in Directory.GetFiles(sourceDir))
        {
            string fileName = Path.GetFileName(file);
            if (fileName.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)) continue;
            if (fileName.Equals("Installer.exe", StringComparison.OrdinalIgnoreCase)) continue;
            if (fileName.Equals("crash.log", StringComparison.OrdinalIgnoreCase)) continue;
            try
            {
                File.Copy(file, Path.Combine(targetDir, fileName), true);
            }
            catch (Exception ex) { failures.Add($"{fileName}: {ex.Message}"); }
        }

        foreach (var dir in Directory.GetDirectories(sourceDir))
        {
            string dirName = Path.GetFileName(dir);
            if (dirName.Equals("installer_publish", StringComparison.OrdinalIgnoreCase)) continue;

            string destSubDir = Path.Combine(targetDir, dirName);
            Directory.CreateDirectory(destSubDir);
            CopyDirectoryFiles(dir, destSubDir, failures);
        }
    }

    public static void CreateShortcut(string targetPath, string shortcutPath)
    {
        try
        {
            string vbs = $@"Set oWS = WScript.CreateObject(""WScript.Shell"")
sLinkFile = ""{shortcutPath}""
Set oLink = oWS.CreateShortcut(sLinkFile)
oLink.TargetPath = ""{targetPath}""
oLink.WorkingDirectory = ""{Path.GetDirectoryName(targetPath)}""
oLink.Description = ""{AppName} - 锦囊妙计""
oLink.Save";
            string tmpVbs = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.vbs");
            File.WriteAllText(tmpVbs, vbs);
            var psi = new ProcessStartInfo("cscript.exe", $"//nologo \"{tmpVbs}\"")
            {
                CreateNoWindow = true,
                UseShellExecute = false
            };
            var proc = Process.Start(psi);
            proc?.WaitForExit();
            File.Delete(tmpVbs);
        }
        catch { /* ignored */ }
    }

    private static void RegisterUninstaller(string installDir, string exePath, string uninstallerPath)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(RegistryKeyName);
            key.SetValue("DisplayName", $"{AppName} (锦囊妙计)");
            key.SetValue("DisplayVersion", ClientVersionInfo.RawVersion);
            key.SetValue("Publisher", "Jinnangdai Team");
            key.SetValue("InstallLocation", installDir);
            key.SetValue("UninstallString", $"\"{uninstallerPath}\" /U");
            key.SetValue("DisplayIcon", exePath);
        }
        catch { /* ignored */ }
    }

    public static void ExecuteUninstall()
    {
        CloseRunningProcesses();

        string? installPath = null;
        using (var key = Registry.CurrentUser.OpenSubKey(RegistryKeyName))
        {
            if (key != null)
            {
                installPath = key.GetValue("InstallLocation") as string;
            }
        }

        // 移除快捷方式
        string desktopLnk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), $"{AppName}.lnk");
        if (File.Exists(desktopLnk)) File.Delete(desktopLnk);

        string startMenuLnk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.StartMenu), "Programs", $"{AppName}.lnk");
        if (File.Exists(startMenuLnk)) File.Delete(startMenuLnk);

        // 移除注册表
        try { Registry.CurrentUser.DeleteSubKeyTree(RegistryKeyName); } catch { /* ignored */ }

        // Remove only unchanged product files from a validated manifest. Unknown
        // files and modified binaries remain available for the user to inspect.
        if (!string.IsNullOrEmpty(installPath) && Directory.Exists(installPath))
        {
            OwnedFileUninstaller.RemoveOwnedFiles(installPath);
        }
    }
}
