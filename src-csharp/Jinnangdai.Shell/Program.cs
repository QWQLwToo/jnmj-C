using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Loader;
using Jinnangdai.Common.Interfaces;
using Jinnangdai.Common.Security;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;

namespace Jinnangdai.Shell;

public static class Program
{
    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    private static extern int MessageBox(IntPtr hWnd, string text, string caption, uint type);

    private const uint MB_OKCANCEL = 0x00000001;
    private const uint MB_ICONINFORMATION = 0x00000040;
    private const int IDOK = 1;

    private static bool CheckWebView2Runtime()
    {
        try
        {
            string version = Microsoft.Web.WebView2.Core.CoreWebView2Environment.GetAvailableBrowserVersionString();
            return !string.IsNullOrEmpty(version);
        }
        catch
        {
            return false;
        }
    }

    [STAThread]
    public static void Main(string[] args)
    {
        // 关键：WinUI 3 (CsWinRT) 自定义 Main 入口必须首先初始化 ComWrappers
        WinRT.ComWrappersSupport.InitializeComWrappers();

        // 检测必备的微软官方 WebView2 运行时环境
        if (!CheckWebView2Runtime())
        {
            string msg = "【运行环境提示】\n\n" +
                         "运行《锦囊妙计》微端需要微软官方的「WebView2 运行时」支持。\n" +
                         "检测到当前电脑尚未安装该基础运行组件。这不是病毒，而是运行游戏微端所必需的官方系统底层。\n\n" +
                         "点击【确定】将为您自动打开微软官方安全下载页面，安装后即可畅玩游戏！\n" +
                         "点击【取消】退出程序。";

            int res = MessageBox(IntPtr.Zero, msg, "锦囊妙计 - 缺少必要运行组件", MB_OKCANCEL | MB_ICONINFORMATION);
            if (res == IDOK)
            {
                try
                {
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("https://go.microsoft.com/fwlink/p/?LinkId=2124703")
                    {
                        UseShellExecute = true
                    });
                }
                catch { }
            }
            return;
        }

        string appDir = AppDomain.CurrentDomain.BaseDirectory;

        // 语言资源解密释放（合并为 languages.dat 后按需释放当前语言）
        try
        {
            LocaleArchiveHelper.EnsureCurrentLocale(appDir);
        }
        catch { /* 容错 */ }

        // 全局崩溃日志记录，杜绝静默闪退
        AppDomain.CurrentDomain.UnhandledException += (s, e) =>
        {
            try
            {
                string crashLog = Path.Combine(appDir, "crash.log");
                File.AppendAllText(crashLog, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] [AppDomain Unhandled] {e.ExceptionObject}\n\n");
            }
            catch { }
        };

        System.Threading.Tasks.TaskScheduler.UnobservedTaskException += (s, e) =>
        {
            e.SetObserved(); // 托底防穿透：标记任务异常已被捕获
            try
            {
                string crashLog = Path.Combine(appDir, "crash.log");
                File.AppendAllText(crashLog, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] [Task Recovered] {e.Exception}\n\n");
            }
            catch { }
        };

        string coreBinPath = Path.Combine(appDir, "Jinnangdai.Core.bin");
        string coreDllPath = Path.Combine(appDir, "Jinnangdai.Core.dll");

        byte[] coreBytes;

        if (File.Exists(coreBinPath))
        {
            try
            {
                byte[] encrypted = File.ReadAllBytes(coreBinPath);
                byte[] key = EncryptionHelper.DeriveKey();
                coreBytes = EncryptionHelper.Decrypt(encrypted, key);
            }
            catch (Exception ex)
            {
                MessageBox(IntPtr.Zero, $"解密核心组件失败：{ex.Message}", "锦囊妙计 - 启动异常", 0x10);
                return;
            }
        }
        else if (File.Exists(coreDllPath))
        {
            // 开发或未打包状态下：就地加密生成 .bin 保证后续均走加密载入
            byte[] plain = File.ReadAllBytes(coreDllPath);
            byte[] key = EncryptionHelper.DeriveKey();
            byte[] encrypted = EncryptionHelper.Encrypt(plain, key);
            try { File.WriteAllBytes(coreBinPath, encrypted); } catch { /* ignored */ }
            coreBytes = plain;
        }
        else
        {
            MessageBox(IntPtr.Zero, "找不到核心运行组件 Jinnangdai.Core.bin！请重新安装或检查更新。", "锦囊妙计 - 启动错误", 0x10);
            return;
        }

        // 内存动态载入程序集，完全不写入磁盘
        Assembly coreAssembly;
        try
        {
            using var ms = new MemoryStream(coreBytes);
            coreAssembly = AssemblyLoadContext.Default.LoadFromStream(ms);
            // 关键安全加固：即时擦除内存明文，防内存转储 (Anti-Dump)
            Array.Clear(coreBytes, 0, coreBytes.Length);
        }
        catch (Exception ex)
        {
            MessageBox(IntPtr.Zero, $"载入核心程序集失败：{ex.Message}", "锦囊妙计 - 核心错误", 0x10);
            return;
        }

        // 注册程序集解析器与 Default ALC，使得引用 Jinnangdai.Core 的代码能无缝解析内存中的 coreAssembly
        AssemblyLoadContext.Default.Resolving += (alc, an) =>
        {
            if (an.Name == "Jinnangdai.Core" || an.Name == coreAssembly.GetName().Name)
            {
                return coreAssembly;
            }
            return null;
        };

        AppDomain.CurrentDomain.AssemblyResolve += (s, e) =>
        {
            var an = new AssemblyName(e.Name).Name;
            if (an == "Jinnangdai.Core" || an == coreAssembly.GetName().Name)
            {
                return coreAssembly;
            }
            return null;
        };

        Type? coreType = coreAssembly.GetType("Jinnangdai.Core.CoreApp");
        if (coreType == null)
        {
            MessageBox(IntPtr.Zero, "核心入口类型不存在！", "锦囊妙计 - 核心错误", 0x10);
            return;
        }

        var coreInstance = (ICoreApp)Activator.CreateInstance(coreType)!;
        coreInstance.Initialize(appDir, args);

        Application.Start(p =>
        {
            var context = new DispatcherQueueSynchronizationContext(DispatcherQueue.GetForCurrentThread());
            System.Threading.SynchronizationContext.SetSynchronizationContext(context);
            _ = new App(coreInstance);
        });
    }
}
