using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using Jinnangdai.Common.Installation;

namespace Jinnangdai.SetupHost;

public static class SetupOperations
{
    public static void WriteResult(string path, IReadOnlyDictionary<string, string> values, bool log = true)
    {
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        string content = "[result]\r\n" + string.Join("\r\n", values.Select(p =>
            p.Key + "=" + p.Value.Replace('\r', ' ').Replace('\n', ' '))) + "\r\n";
        File.WriteAllText(temporary, content, Encoding.Unicode);
        try
        {
            for (int attempt = 0; ; attempt++)
            {
                try { File.Move(temporary, path, overwrite: true); break; }
                catch (IOException) when (attempt < 10) { Thread.Sleep(20); }
            }
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
        if (log) File.AppendAllText(path + ".log", DateTimeOffset.UtcNow.ToString("O") + " " + content, Encoding.UTF8);
    }

    public static async Task DownloadInstallerAsync(Uri url, string destination, Action<long, long?> progress,
        TimeSpan? inactivityTimeout = null, TimeSpan? totalTimeout = null, CancellationToken cancellationToken = default,
        bool allowLoopbackForTests = false)
    {
        static bool Official(Uri address) => address.Scheme == "https" &&
            (address.Host.EndsWith(".microsoft.com", StringComparison.OrdinalIgnoreCase) || address.Host.Equals("microsoft.com", StringComparison.OrdinalIgnoreCase) ||
             address.Host.Equals("download.visualstudio.microsoft.com", StringComparison.OrdinalIgnoreCase));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(totalTimeout ?? TimeSpan.FromMinutes(15));
        var token = deadline.Token;
        string partial = destination + ".partial";
        try
        {
            using var handler = new SocketsHttpHandler { AllowAutoRedirect = false, ConnectTimeout = TimeSpan.FromSeconds(20) };
            using var client = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
            HttpResponseMessage? response = null;
            try
            {
                for (int redirects = 0; redirects <= 10; redirects++)
                {
                    if (!Official(url) && !(allowLoopbackForTests && url.IsLoopback)) throw new InvalidDataException("依赖下载地址不是微软官方 HTTPS 地址。");
                    response?.Dispose();
                    response = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, token)
                        .WaitAsync(inactivityTimeout ?? TimeSpan.FromMinutes(1), token);
                    if ((int)response.StatusCode is >= 300 and < 400)
                    {
                        url = new Uri(url, response.Headers.Location ?? throw new InvalidDataException("依赖下载重定向无效。"));
                        continue;
                    }
                    break;
                }
                response!.EnsureSuccessStatusCode();
                long? total = response.Content.Headers.ContentLength;
                if (total is > 500L * 1024 * 1024) throw new InvalidDataException("依赖安装程序超过大小限制。");
                await using var input = await response.Content.ReadAsStreamAsync(token);
                await using (var output = new FileStream(partial, FileMode.Create, FileAccess.Write, FileShare.None, 65536, useAsync: true))
                {
                    var buffer = new byte[65536];
                    long downloaded = 0;
                    progress(0, total);
                    while (true)
                    {
                        int read = await input.ReadAsync(buffer, token).AsTask().WaitAsync(inactivityTimeout ?? TimeSpan.FromMinutes(1), token);
                        if (read == 0) break;
                        downloaded += read;
                        if (downloaded > 500L * 1024 * 1024) throw new InvalidDataException("依赖安装程序超过大小限制。");
                        await output.WriteAsync(buffer.AsMemory(0, read), token);
                        progress(downloaded, total);
                    }
                    if (downloaded == 0 || total.HasValue && downloaded != total.Value) throw new InvalidDataException("依赖下载不完整，请重试。");
                    await output.FlushAsync(token);
                }
            }
            finally { response?.Dispose(); }
            token.ThrowIfCancellationRequested();
            File.Move(partial, destination, overwrite: true);
        }
        finally { if (File.Exists(partial)) File.Delete(partial); }
    }

    public static async Task<int?> WaitForProcessAsync(Process process, TimeSpan timeout, bool terminateOnTimeout,
        CancellationToken cancellationToken = default)
    {
        try
        {
            await process.WaitForExitAsync(cancellationToken).WaitAsync(timeout, cancellationToken);
            return process.ExitCode;
        }
        catch (TimeoutException)
        {
            // Only our own maintenance workers may be terminated. Never kill
            // the Microsoft installer, Windows Installer service or game processes.
            if (terminateOnTimeout && !process.HasExited)
            {
                process.Kill(entireProcessTree: true);
                await process.WaitForExitAsync(cancellationToken).WaitAsync(TimeSpan.FromSeconds(5), cancellationToken);
            }
            return null;
        }
    }

    public static void VerifyMicrosoftInstaller(string path, string expectedSha512)
    {
        var info = new FileInfo(path);
        if (info.Length is < 1024 or > 500L * 1024 * 1024) throw new InvalidDataException("依赖安装程序大小无效。");
        if (expectedSha512.Length != 0)
        {
            if (expectedSha512.Length != 128 || !expectedSha512.All(Uri.IsHexDigit)) throw new InvalidDataException("官方校验值无效。");
            using var input = File.OpenRead(path);
            if (!Convert.ToHexString(SHA512.HashData(input)).Equals(expectedSha512, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("下载文件校验失败，请重新下载。");
        }
        VerifyTrust(path);
        using var certificate = new X509Certificate2(X509Certificate.CreateFromSignedFile(path));
        if (!HasMicrosoftPublisher(certificate.SubjectName))
            throw new InvalidDataException("依赖安装程序的发布者不是 Microsoft Corporation。");
    }

    internal static bool HasMicrosoftPublisher(X500DistinguishedName subject)
    {
        // Microsoft's .NET packages use CN=.NET, O=Microsoft Corporation.
        // Read the actual organization attribute, never a display name substring.
        string? organization = null;
        foreach (var attribute in subject.EnumerateRelativeDistinguishedNames())
        {
            if (attribute.HasMultipleElements) return false;
            if (attribute.GetSingleElementType().Value != "2.5.4.10") continue;
            if (organization != null) return false;
            organization = attribute.GetSingleElementValue();
        }
        return organization == "Microsoft Corporation";
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct TrustFile { public uint Size; public nint Path, File, KnownSubject; }
    [StructLayout(LayoutKind.Sequential)]
    private struct TrustData
    {
        public uint Size; public nint Policy, Sip; public uint Ui, Revocation, Choice;
        public nint File; public uint StateAction; public nint State, Url; public uint Flags, Context; public nint SignatureSettings;
    }
    [DllImport("wintrust.dll", ExactSpelling = true)]
    private static extern int WinVerifyTrust(nint window, in Guid action, ref TrustData data);

    private static void VerifyTrust(string path)
    {
        nint text = Marshal.StringToCoTaskMemUni(Path.GetFullPath(path));
        nint file = Marshal.AllocCoTaskMem(Marshal.SizeOf<TrustFile>());
        var action = new Guid("00AAC56B-CD44-11D0-8CC2-00C04FC295EE");
        var data = new TrustData { Size = (uint)Marshal.SizeOf<TrustData>(), Ui = 2, Choice = 1,
            File = file, StateAction = 1, Flags = 0x1000 }; // Cached chain verification: no unbounded network inside WinVerifyTrust.
        try
        {
            Marshal.StructureToPtr(new TrustFile { Size = (uint)Marshal.SizeOf<TrustFile>(), Path = text }, file, false);
            int result = WinVerifyTrust((nint)(-1), in action, ref data);
            if (result != 0) throw new InvalidDataException($"微软安装程序数字签名验证失败（0x{result:X8}）。");
        }
        finally
        {
            data.StateAction = 2;
            _ = WinVerifyTrust((nint)(-1), in action, ref data);
            Marshal.FreeCoTaskMem(file);
            Marshal.FreeCoTaskMem(text);
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ProcessEntry
    {
        public uint Size, Usage, Pid; public nuint Heap; public uint Module, Threads, Parent;
        public int Priority; public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string Name;
    }
    [DllImport("kernel32.dll", SetLastError = true)] private static extern nint CreateToolhelp32Snapshot(uint flags, uint pid);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "Process32FirstW")] private static extern bool ProcessFirst(nint snapshot, ref ProcessEntry entry);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "Process32NextW")] private static extern bool ProcessNext(nint snapshot, ref ProcessEntry entry);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(nint handle);

    public static async Task<int> CloseTargetProcessesAsync(string directory, bool close = true)
    {
        var parents = new Dictionary<int, int>();
        nint snapshot = CreateToolhelp32Snapshot(2, 0);
        if (snapshot == (nint)(-1)) throw new IOException("无法检查正在运行的客户端。");
        try
        {
            var entry = new ProcessEntry { Size = (uint)Marshal.SizeOf<ProcessEntry>(), Name = "" };
            if (ProcessFirst(snapshot, ref entry)) do { parents[(int)entry.Pid] = (int)entry.Parent; } while (ProcessNext(snapshot, ref entry));
        }
        finally { CloseHandle(snapshot); }
        var owned = new HashSet<int>();
        var processes = new List<Process>();
        try
        {
            foreach (string name in new[] { "Jinnangdai", "Jinnangdai.Client" })
            foreach (var process in Process.GetProcessesByName(name))
            {
                processes.Add(process);
                try
                {
                    if (process.SessionId == Process.GetCurrentProcess().SessionId && process.MainModule?.FileName is { } executable &&
                        InstallerMaintenance.OwnsExecutable(directory, executable)) owned.Add(process.Id);
                }
                catch (InvalidOperationException) { }
                catch (System.ComponentModel.Win32Exception) { throw new IOException("无法确认运行中客户端的所属目录，请手动关闭游戏后重试。"); }
            }
            // The launcher supervises a client running from its per-user resource
            // cache. Include that actual child without matching unrelated clients.
            foreach (var process in processes)
                if (parents.TryGetValue(process.Id, out int parent) && owned.Contains(parent)) owned.Add(process.Id);
            if (!close) return owned.Count;
            foreach (var process in processes.Where(p => owned.Contains(p.Id)))
            {
                try { if (!process.HasExited && process.MainWindowHandle != 0) process.CloseMainWindow(); }
                catch (InvalidOperationException) { }
            }
            var timer = Stopwatch.StartNew();
            while (processes.Any(p => owned.Contains(p.Id) && !p.HasExited))
            {
                if (timer.Elapsed > TimeSpan.FromSeconds(15)) throw new IOException("客户端尚未关闭，请保存游戏并关闭该安装目录的客户端后重试。");
                await Task.Delay(100);
            }
            return 0;
        }
        finally { foreach (var process in processes) process.Dispose(); }
    }
}
