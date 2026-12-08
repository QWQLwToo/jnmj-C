using System.Runtime.InteropServices;
using Microsoft.Win32;
#if JND_NATIVE_LAUNCHER
using Jinnangdai.Launcher.Runtime;
#else
using Jinnangdai.Common.Runtime;
#endif

namespace Jinnangdai.Launcher;

internal static class RuntimeDiscovery
{
    [StructLayout(LayoutKind.Sequential)]
    private struct HostParameters { public nuint Size; public nint HostPath; public nint DotNetRoot; }
    [UnmanagedFunctionPointer(CallingConvention.Cdecl, CharSet = CharSet.Unicode)]
    private delegate int Initialize(string configPath, ref HostParameters parameters, out nint context);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Close(nint context);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate nint SetErrorWriter(nint callback);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void ErrorWriter(nint message);
    private static readonly ErrorWriter IgnoreHostError = _ => { };
    [UnmanagedFunctionPointer(CallingConvention.StdCall, CharSet = CharSet.Unicode)]
    private delegate int GetBrowserVersion(string? browserExecutableFolder, out nint version);

    internal static IEnumerable<string> CandidateRoots()
    {
        var roots = new List<string?> { Environment.GetEnvironmentVariable("DOTNET_ROOT_X64"), Environment.GetEnvironmentVariable("DOTNET_ROOT") };
        using (var key = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64)
            .OpenSubKey(@"SOFTWARE\dotnet\Setup\InstalledVersions\x64")) roots.Add(key?.GetValue("InstallLocation") as string);
        roots.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "dotnet"));
        return roots.Where(r => !string.IsNullOrWhiteSpace(r)).Select(r => Path.GetFullPath(r!)).Distinct(StringComparer.OrdinalIgnoreCase);
    }

    // Ask the real .NET host to resolve the client's runtimeconfig. Merely finding a
    // directory named "8.0.x" would incorrectly accept x86 or incomplete runtimes.
    internal static string? FindDotNet8X64(string appDirectory)
    {
        foreach (string root in CandidateRoots())
        {
            string framework = Path.Combine(root, "shared", "Microsoft.NETCore.App");
            string host = Path.Combine(root, "host", "fxr");
            if (!Directory.Exists(framework) || !Directory.Exists(host) ||
                !Directory.EnumerateDirectories(framework).Any(p => Version.TryParse(Path.GetFileName(p), out var v) && v.Major == 8 && File.Exists(Path.Combine(p, "coreclr.dll")))) continue;
            var hosts = Directory.EnumerateDirectories(host).Select(p => (Path: p, Version: Version.TryParse(Path.GetFileName(p), out var v) ? v : new Version()))
                .OrderByDescending(p => p.Version);
            foreach (var candidate in hosts)
            {
                nint library = 0, context = 0, hostPath = 0, rootPath = 0;
                Close? close = null;
                try
                {
                    library = NativeLibrary.Load(Path.Combine(candidate.Path, "hostfxr.dll")); // x64 loader rejects x86.
                    var initialize = Marshal.GetDelegateForFunctionPointer<Initialize>(NativeLibrary.GetExport(library, "hostfxr_initialize_for_runtime_config"));
                    close = Marshal.GetDelegateForFunctionPointer<Close>(NativeLibrary.GetExport(library, "hostfxr_close"));
                    var setErrorWriter = Marshal.GetDelegateForFunctionPointer<SetErrorWriter>(NativeLibrary.GetExport(library, "hostfxr_set_error_writer"));
                    setErrorWriter(Marshal.GetFunctionPointerForDelegate(IgnoreHostError));
                    hostPath = Marshal.StringToCoTaskMemUni(Path.Combine(appDirectory, LauncherPolicy.ClientExecutable));
                    rootPath = Marshal.StringToCoTaskMemUni(root);
                    var parameters = new HostParameters { Size = (nuint)Marshal.SizeOf<HostParameters>(), HostPath = hostPath, DotNetRoot = rootPath };
                    int result = initialize(Path.Combine(appDirectory, "Jinnangdai.Client.runtimeconfig.json"), ref parameters, out context);
                    if (result >= 0 && context != 0) return root;
                }
                catch (Exception ex) when (ex is DllNotFoundException or BadImageFormatException or EntryPointNotFoundException) { }
                finally
                {
                    if (context != 0) close?.Invoke(context);
                    if (hostPath != 0) Marshal.FreeCoTaskMem(hostPath);
                    if (rootPath != 0) Marshal.FreeCoTaskMem(rootPath);
                    if (library != 0) NativeLibrary.Free(library);
                }
            }
        }
        return null;
    }

    internal static bool HasWebView2(string appDirectory)
        => ProbeWebView2(appDirectory, WebViewRuntimeSelection.ResolvePackagedFolder(appDirectory)).Version != null;

    internal static (string? Version, string? Folder) ProbeWebView2(string appDirectory, string? folder)
    {
        nint library = 0, version = 0;
        try
        {
            library = NativeLibrary.Load(Path.Combine(appDirectory, "runtimes", "win-x64", "native", "WebView2Loader.dll"));
            var getVersion = Marshal.GetDelegateForFunctionPointer<GetBrowserVersion>(NativeLibrary.GetExport(library, "GetAvailableCoreWebView2BrowserVersionString"));
            int code = getVersion(folder, out version);
            if (code == unchecked((int)0x80070002)) return (null, folder);
            if (code < 0) Marshal.ThrowExceptionForHR(code);
            string? text = version == 0 ? null : Marshal.PtrToStringUni(version);
            return (string.IsNullOrWhiteSpace(text) ? null : text, folder);
        }
        catch (Exception ex) when (ex is DllNotFoundException or BadImageFormatException or EntryPointNotFoundException)
        { throw new InvalidDataException("WebView2 加载组件缺失或架构不匹配，请修复安装。", ex); }
        finally
        {
            if (version != 0) Marshal.FreeCoTaskMem(version);
            if (library != 0) NativeLibrary.Free(library);
        }
    }
}
