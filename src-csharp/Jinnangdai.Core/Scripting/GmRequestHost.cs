using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
#if !NETFRAMEWORK
using Jinnangdai.Core.Logging;
using Jinnangdai.Common.Diagnostics;
#endif
using Jinnangdai.Core.Services;

namespace Jinnangdai.Core.Scripting;

public class GmRequestHost : IDisposable
{
    private readonly HttpClient _client;
#if NETFRAMEWORK
    private readonly Action<string> _log;
#else
    private readonly IDirectedTransport _transport;
    private NetworkResilienceController? _networkResilience;
#endif
    private readonly CancellationTokenSource _lifetime = new();
    private int _disposed;
    public void AbortAll() { foreach (string key in _pending.Keys) AbortRequest(key); }
    public void AbortPrefix(string prefix) { foreach (string key in _pending.Keys) if (key.StartsWith(prefix, StringComparison.Ordinal)) AbortRequest(key); }
#if !NETFRAMEWORK
    public IDirectedTransport Transport => _transport;
#endif
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        _lifetime.Cancel();
        AbortAll();
        _client.Dispose();
        lock (_cookieGate) { _loginCookies.Clear(); _cookieScopes.Clear(); }
    }
    private readonly CookieContainer _cookies = new();
    private readonly Dictionary<string, CookieContainer> _loginCookies = new();
    private readonly Queue<string> _cookieScopes = new();
    private readonly object _cookieGate = new();
    private CookieContainer CookiesFor(string? scope)
    {
        if (scope is null or "") return _cookies;
        if (scope.Length > 128 || scope.Any(c => c is not (>= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or '-' or '_')))
            throw new ArgumentException("Invalid login cookie scope");
        lock (_cookieGate)
        {
            if (_loginCookies.TryGetValue(scope, out var cookies)) return cookies;
            // Abandoned attempts cannot retain cookies indefinitely.
            while (_cookieScopes.Count >= 8) _loginCookies.Remove(_cookieScopes.Dequeue());
            cookies = new CookieContainer(128, 32, 4096); _loginCookies[scope] = cookies; _cookieScopes.Enqueue(scope); return cookies;
        }
    }
    private readonly ConcurrentDictionary<string, CancellationTokenSource> _pending = new();
    public int PendingRequestCount => _pending.Count;

    private static readonly HashSet<string> PermanentAllowedHosts = new(StringComparer.OrdinalIgnoreCase)
    {
        "web.sanguosha.com",
        "sanguosha.com",
        "sh-sgs.net",
        "web-login-api.sanguosha.com",
        "web-login-apitest.sanguosha.com",
        "10th-ly-login.sanguosha.com",
        "10th-sdk-login.sanguosha.com",
        "qq.com",
        "openmobile.qq.com",
        "ptlogin2.qq.com",
        "ssl.ptlogin2.qq.com",
        "xui.ptlogin2.qq.com",
        "graph.qq.com",
        "weixin.qq.com",
        "open.weixin.qq.com",
        "long.open.weixin.qq.com",
        "imgcache.qq.com",
        "wegame.com.cn",
        "m.wegame.com.cn",
        "anysdk.dobest.cn",
        "dobest.cn",
        "biligame.com",
        "bilibili.com",
        "wpg-api.biligame.com",
        "steampowered.com",
        "api.steampowered.com",
        "login.steampowered.com",
        "steamcommunity.com",
        "heytap.com",
        "id.heytap.com",
        "id-cn.heytap.com",
        "heytapmobi.com",
        "client-uc.heytapmobi.com",
        "isdk.heytapmobi.com",
        "xiaomi.com",
        "account.xiaomi.com",
        "sgp.account.xiaomi.com",
        "sgp.lp.account.xiaomi.com",
        "mi.com",
        "account.migc.g.mi.com",
        "vivo.com.cn",
        "passport.vivo.com.cn",
        "joint.vivo.com.cn",
        "dbankcloud.com",
        "oauth-login-drcn.platform.dbankcloud.com",
        "huawei.com",
        "cloud.huawei.com",
        "oauth-login.cloud.huawei.com",
        "oauth-login1.cloud.huawei.com",
        "id1.cloud.huawei.com",
        "hihonor.com",
        "cloud.hihonor.com",
        "hnoauth-login.cloud.hihonor.com",
        "hnid-drcn.cloud.hihonor.com",
        "hnid.cloud.hihonor.com",
        "hihonorcloud.com",
        "hnid-drcn.platform.hihonorcloud.com",
        "gamecenter-api-drcn.hispace.hihonorcloud.com",
        "honor.com",
        "cloud.honor.com",
        "oauth-login.cloud.honor.com"
    };

#if NETFRAMEWORK
    internal GmRequestHost(Action<string> log)
    {
        _log = log;
        _client = new HttpClient(new HttpClientHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false,
            UseProxy = false,
            AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate,
            SslProtocols = System.Security.Authentication.SslProtocols.Tls12
        }) { Timeout = Timeout.InfiniteTimeSpan, MaxResponseContentBufferSize = 24 * 1024 * 1024 };
    }

#else
    public GmRequestHost()
        : this(DirectedTransport.Shared)
    {
    }

    public GmRequestHost(IDirectedTransport transport)
        : this(CreateDefaultClient(transport), transport)
    {
    }

    internal GmRequestHost(HttpClient client)
        : this(client, DirectedTransport.Shared)
    {
    }

    internal GmRequestHost(HttpClient client, IDirectedTransport transport)
    {
        _client = client;
        _transport = transport;
        _client.Timeout = Timeout.InfiniteTimeSpan;
        _client.MaxResponseContentBufferSize = 24 * 1024 * 1024;
    }

    internal GmRequestHost(HttpClient client, IDirectedTransport transport, NetworkResilienceController networkResilience)
        : this(client, transport) => _networkResilience = networkResilience;

    private NetworkResilienceController? NetworkResilience => _networkResilience ?? CoreApp.Current?.NetworkResilience;

    private static HttpClient CreateDefaultClient(IDirectedTransport transport)
    {
        var handler = new SocketsHttpHandler
        {
            UseProxy = false,
            UseCookies = false,
            AllowAutoRedirect = false,
            AutomaticDecompression = DecompressionMethods.All,
            ConnectCallback = async (context, cancellationToken) =>
            {
                string host = context.DnsEndPoint.Host;
                int port = context.DnsEndPoint.Port;
                DirectedTrafficPurpose purpose = IsSteamHost(host)
                    ? DirectedTrafficPurpose.SteamAuthentication
                    : DirectedTrafficPurpose.ChannelAuthentication;
                return await transport.OpenConnectionAsync(host, port, purpose,
                    DirectedRouteMode.PreferApprovedRelay, cancellationToken).ConfigureAwait(false);
            }
        };

        return new HttpClient(handler)
        {
            Timeout = Timeout.InfiniteTimeSpan
        };
    }

    private static bool IsSteamHost(string host) =>
        host.Equals("steamcommunity.com", StringComparison.OrdinalIgnoreCase) ||
        host.EndsWith(".steamcommunity.com", StringComparison.OrdinalIgnoreCase) ||
        host.Equals("steampowered.com", StringComparison.OrdinalIgnoreCase) ||
        host.EndsWith(".steampowered.com", StringComparison.OrdinalIgnoreCase);

#endif
    public static string SanitizeHeaderValue(string? val)
    {
        if (val is null or "") return string.Empty;
        var sb = new StringBuilder(val.Length);
        foreach (char c in val)
        {
            // Clean control chars (e.g. U+0014 in OPPO x-euler-const)
            if (c >= 0x20 || c == '\t')
            {
                sb.Append(c);
            }
        }
        return sb.ToString();
    }

    public static bool HostAllowed(string host, IEnumerable<string>? connectPatterns = null)
    {
        if (string.IsNullOrEmpty(host)) return false;

        foreach (var p in PermanentAllowedHosts)
        {
            if (host.Equals(p, StringComparison.OrdinalIgnoreCase) || host.EndsWith("." + p, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        if (connectPatterns != null)
        {
            foreach (var pattern in connectPatterns)
            {
                string p = pattern.Trim().ToLowerInvariant();
                if (host.Equals(p, StringComparison.OrdinalIgnoreCase) || host.EndsWith("." + p, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
        }

        return false;
    }

    internal static bool DeclaredHostAllowed(string host, IEnumerable<string>? patterns) => patterns?.Any(p => p == "*" || host.Equals(p.TrimStart('*', '.'), StringComparison.OrdinalIgnoreCase) || host.EndsWith("." + p.TrimStart('*', '.'), StringComparison.OrdinalIgnoreCase)) == true;

    public async Task<string> ExecuteRequestAsync(string reqId, string requestJson, List<string>? connects = null, bool declaredOnly = false)
    {
#if !NETFRAMEWORK
        if (Jinnangdai.Common.Runtime.ClientLaunchContext.Current.Diagnostic)
        {
            ChannelRuntimeEvents.RequestCompleted(Guid.NewGuid().ToString("N"), "failure", "diagnostic_blocked");
            return JsonSerializer.Serialize(new { error = "隔离诊断已阻止外部网络请求。", status = 0 });
        }
#endif
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        if (!_pending.TryAdd(reqId, cts))
        {
#if !NETFRAMEWORK
            ChannelRuntimeEvents.RequestCompleted(Guid.NewGuid().ToString("N"), "failure", "duplicate_request");
#endif
            return JsonSerializer.Serialize(new { kind = "error", status = 0, error = "Duplicate request ID" });
        }
        string operationId = Guid.NewGuid().ToString("N");
#if !NETFRAMEWORK
        ChannelRuntimeEvents.RequestStarted(operationId);
#endif
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cts.Token);

        string method = "GET";
        string urlStr = "";
        HttpResponseMessage? response = null;
        string operationResult = "failure";
        string operationError = "request_failed";

        try
        {
            using var doc = JsonDocument.Parse(requestJson);
            var root = doc.RootElement;
            var requestCookies = CookiesFor(root.TryGetProperty("cookieScope", out var scope) ? scope.GetString() : null);

            method = root.TryGetProperty("method", out var mProp) ? mProp.GetString() ?? "GET" : "GET";
            urlStr = root.TryGetProperty("url", out var uProp) ? uProp.GetString() ?? "" : "";
            string redirectMode = root.TryGetProperty("redirect", out var redProp) ? redProp.GetString() ?? "" : "";
            bool isManualRedirect = string.Equals(redirectMode, "manual", StringComparison.OrdinalIgnoreCase);
            bool isAnonymous = root.TryGetProperty("anonymous", out var anonProp) && anonProp.GetBoolean();
            string? explicitCookie = root.TryGetProperty("cookie", out var cProp) ? cProp.GetString() : null;
            string responseType = root.TryGetProperty("responseType", out var rtProp) ? rtProp.GetString() ?? "text" : "text";
            int timeoutMs = root.TryGetProperty("timeout", out var tProp) ? tProp.GetInt32() : 20000;

            // WeChat's long poll explicitly requests 65 seconds. The request deadline
            // owns timeouts; HttpClient must not cancel it first at 60 seconds.
            // Xiaomi's official QR long poll can span five minutes; the script
            // still bounds it by the current attempt's actual deadline.
            int attemptTimeoutMs = Math.Max(1, Math.Min(timeoutMs > 0 ? timeoutMs : 20000, 315000));

            if (!Uri.TryCreate(urlStr, UriKind.Absolute, out var currentUri) ||
                (currentUri.Scheme != Uri.UriSchemeHttp && currentUri.Scheme != Uri.UriSchemeHttps) ||
                !string.IsNullOrEmpty(currentUri.UserInfo))
            {
                operationError = "invalid_url";
                Record(reqId, method, urlStr, 0, error: "invalid_url");
                return JsonSerializer.Serialize(new { kind = "error", error = "Invalid absolute URL", errorCode = "invalid_url" });
            }

            string currentMethod = method.ToUpperInvariant();
#if !NETFRAMEWORK
            var networkResilience = NetworkResilience;
            bool idempotent = currentMethod is "GET" or "HEAD";
            bool automaticRetries = networkResilience?.AutomaticModeEnabled == true && idempotent;
            int totalTimeoutMs = automaticRetries ? (int)Math.Min(315000L, (long)attemptTimeoutMs * 3) : attemptTimeoutMs;
#else
            int totalTimeoutMs = attemptTimeoutMs;
#endif
            deadline.CancelAfter(totalTimeoutMs);
#if NETFRAMEWORK
            _log($"operation={operationId}; host={currentUri.Host}; pending={_pending.Count}");
#else
            DiagnosticLog.Write("login-bridge", $"开始请求 · {currentMethod} · host={currentUri.Host}; pending={_pending.Count}");
#endif
            string? currentData = root.TryGetProperty("data", out var dProp) ? dProp.GetString() : null;
            Uri originUri = currentUri;

            int maxHops = isManualRedirect ? 1 : 6;
            string finalUrl = urlStr;
#if !NETFRAMEWORK
            int networkRetry = 0;
#endif

            var reqHeaderNames = new List<string>();

            for (int hop = 0; hop < maxHops; hop++)
            {
                if (!(declaredOnly ? DeclaredHostAllowed(currentUri.Host, connects) : HostAllowed(currentUri.Host, connects)))
                {
                    operationError = "host_not_allowed";
                    Record(reqId, method, currentUri.ToString(), 0, error: "host_not_allowed");
                    return JsonSerializer.Serialize(new { kind = "error", error = "Request host is not allowed", errorCode = "host_not_allowed" });
                }

                using var request = new HttpRequestMessage(new HttpMethod(currentMethod), currentUri);

                // 复制请求头并清洗非法字符
                if (root.TryGetProperty("headers", out var hProp) && hProp.ValueKind == JsonValueKind.Object)
                {
                    foreach (var prop in hProp.EnumerateObject())
                    {
                        string hName = prop.Name;
                        bool sameOrigin = currentUri.Scheme.Equals(originUri.Scheme, StringComparison.OrdinalIgnoreCase) &&
                            currentUri.Host.Equals(originUri.Host, StringComparison.OrdinalIgnoreCase) && currentUri.Port == originUri.Port;
                        if (!sameOrigin && (hName.Equals("Authorization", StringComparison.OrdinalIgnoreCase) ||
                            hName.Equals("Cookie", StringComparison.OrdinalIgnoreCase) ||
                            hName.Equals("Proxy-Authorization", StringComparison.OrdinalIgnoreCase))) continue;
                        string hVal = SanitizeHeaderValue(prop.Value.GetString() ?? "");
                        reqHeaderNames.Add(hName);
                        if (!request.Headers.TryAddWithoutValidation(hName, hVal) && request.Content != null)
                        {
                            request.Content.Headers.TryAddWithoutValidation(hName, hVal);
                        }
                    }
                }

                // 处理 Cookie (优先支持显式传入的 cookie)
                bool sameCookieOrigin = currentUri.Scheme.Equals(originUri.Scheme, StringComparison.OrdinalIgnoreCase) &&
                    currentUri.Host.Equals(originUri.Host, StringComparison.OrdinalIgnoreCase) && currentUri.Port == originUri.Port;
                if (explicitCookie != null && sameCookieOrigin)
                {
                    if (!string.IsNullOrEmpty(explicitCookie))
                    {
                        request.Headers.TryAddWithoutValidation("Cookie", explicitCookie);
                    }
                }
                else if (!isAnonymous)
                {
                    string cookieHeader = requestCookies.GetCookieHeader(currentUri);
                    if (!string.IsNullOrEmpty(cookieHeader))
                    {
                        request.Headers.TryAddWithoutValidation("Cookie", cookieHeader);
                    }
                }

                // 处理请求体
                if (currentData != null && currentMethod != "GET" && currentMethod != "HEAD")
                {
                    request.Content = new StringContent(currentData, Encoding.UTF8);
                    if (root.TryGetProperty("headers", out var hCheck) && hCheck.ValueKind == JsonValueKind.Object)
                    {
                        foreach (var prop in hCheck.EnumerateObject())
                        {
                            if (prop.Name.StartsWith("Content-", StringComparison.OrdinalIgnoreCase))
                            {
                                string cVal = SanitizeHeaderValue(prop.Value.GetString() ?? "");
                                request.Content.Headers.Remove(prop.Name);
                                request.Content.Headers.TryAddWithoutValidation(prop.Name, cVal);
                            }
                        }
                    }
                }

                using var attemptDeadline = CancellationTokenSource.CreateLinkedTokenSource(deadline.Token);
                attemptDeadline.CancelAfter(attemptTimeoutMs);
                try
                {
                    response = await _client.SendAsync(request, HttpCompletionOption.ResponseContentRead, attemptDeadline.Token).ConfigureAwait(false);
                }
#if NETFRAMEWORK
                catch { throw; }
#else
                catch (Exception error) when (!cts.IsCancellationRequested && !deadline.IsCancellationRequested &&
                    NetworkResilienceController.IsTransient(error))
                {
                    networkResilience?.ObserveFailure(currentUri.Host, error.GetType().Name);
                    if (!automaticRetries || networkResilience?.ShouldRetry(currentMethod) != true || networkRetry >= 2) throw;
                    networkRetry++;
                    await Task.Delay(NetworkResilienceController.RetryDelay(networkRetry), deadline.Token).ConfigureAwait(false);
                    hop--;
                    continue;
                }
#endif
                // Manual redirect callers bind the exact URL, including escaped
                // query bytes. Uri.ToString() unescapes them and breaks that check.
                finalUrl = isManualRedirect ? urlStr : response.RequestMessage?.RequestUri?.AbsoluteUri ?? currentUri.AbsoluteUri;

                int statusCode = (int)response.StatusCode;

#if !NETFRAMEWORK
                bool transientStatus = NetworkResilienceController.IsTransientStatus(response.StatusCode);
                if (transientStatus) networkResilience?.ObserveFailure(currentUri.Host, response.StatusCode.ToString());
                if (automaticRetries && networkResilience?.ShouldRetry(currentMethod) == true && transientStatus && networkRetry < 2)
                {
                    networkRetry++;
                    response.Dispose();
                    response = null;
                    await Task.Delay(NetworkResilienceController.RetryDelay(networkRetry), deadline.Token).ConfigureAwait(false);
                    hop--;
                    continue;
                }
#endif
#if !NETFRAMEWORK
                networkRetry = 0;
#endif
                // 收集 Set-Cookie 存入内部 CookieContainer
                if (response.Headers.TryGetValues("Set-Cookie", out var receivedSetCookies))
                {
                    foreach (var sc in receivedSetCookies)
                    {
                        try { requestCookies.SetCookies(currentUri, sc); } catch { }
                    }
                }

                // 判定是否属于自动重定向
                if (!isManualRedirect && (statusCode is 301 or 302 or 303 or 307 or 308) && response.Headers.Location != null)
                {
                    var nextUri = new Uri(currentUri, response.Headers.Location);
                    bool originChanged = currentUri.Scheme != nextUri.Scheme || currentUri.Host != nextUri.Host || currentUri.Port != nextUri.Port;
                    if (!string.IsNullOrEmpty(nextUri.UserInfo) ||
                        currentUri.Scheme == Uri.UriSchemeHttps && nextUri.Scheme != Uri.UriSchemeHttps ||
                        originChanged && statusCode is 307 or 308 && currentData != null)
                    {
                        operationError = "redirect_credentials_denied";
                        return JsonSerializer.Serialize(new { kind = "error", error = "redirect_credentials_denied", errorCode = "redirect_credentials_denied" });
                    }
                    if (!string.Equals(nextUri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) &&
                        !string.Equals(nextUri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
                    {
                        operationError = "redirect_scheme_denied";
                        return JsonSerializer.Serialize(new { kind = "error", error = "Redirect target scheme is not allowed" });
                    }
                    if (!(declaredOnly ? DeclaredHostAllowed(nextUri.Host, connects) : HostAllowed(nextUri.Host, connects)))
                    {
                        operationError = "redirect_host_denied";
                        return JsonSerializer.Serialize(new { kind = "error", error = "Redirect target host is not allowed", errorCode = "redirect_host_denied" });
                    }
                    if (statusCode is 301 or 302 or 303)
                    {
                        currentMethod = "GET";
                        currentData = null;
                    }
                    response.Dispose();
                    response = null;
                    if (hop == maxHops - 1)
                    {
                        operationError = "redirect_limit";
                        return JsonSerializer.Serialize(new { kind = "error", error = "Redirect limit exceeded" });
                    }
                    currentUri = nextUri;
                    continue;
                }

                break;
            }

            if (response == null)
            {
                operationError = "no_response";
                Record(reqId, method, urlStr, 0, reqHeaders: reqHeaderNames, error: "No response received");
                return JsonSerializer.Serialize(new { kind = "error", error = "No response received" });
            }
#if !NETFRAMEWORK
            if (!NetworkResilienceController.IsTransientStatus(response.StatusCode))
                networkResilience?.ObserveSuccess(currentUri.Host);
#endif

            // 格式化全部响应头（包括完整的 Set-Cookie 行）
            var headersList = new List<string>();
            foreach (var h in response.Headers)
            {
                foreach (var val in h.Value)
                {
                    headersList.Add($"{h.Key}: {val}");
                }
            }
            foreach (var h in response.Content.Headers)
            {
                foreach (var val in h.Value)
                {
                    headersList.Add($"{h.Key}: {val}");
                }
            }
            string rawHeaders = string.Join("\r\n", headersList);

            string? base64 = null;
            string? responseText = null;

            if (string.Equals(responseType, "arraybuffer", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(responseType, "blob", StringComparison.OrdinalIgnoreCase))
            {
#if NETFRAMEWORK
                byte[] raw = await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
#else
                byte[] raw = await response.Content.ReadAsByteArrayAsync(deadline.Token).ConfigureAwait(false);
#endif
                base64 = Convert.ToBase64String(raw);
            }
            else
            {
#if NETFRAMEWORK
                responseText = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
#else
                responseText = await response.Content.ReadAsStringAsync(deadline.Token).ConfigureAwait(false);
#endif
            }

            Record(reqId, method, urlStr, (int)response.StatusCode, reqHeaders: reqHeaderNames, resHeaders: headersList);

            operationResult = response.IsSuccessStatusCode ? "success" : "failure";
            operationError = response.IsSuccessStatusCode ? "" : "http_error";

            return JsonSerializer.Serialize(new
            {
                kind = "load",
                status = (int)response.StatusCode,
                statusText = response.ReasonPhrase ?? "OK",
                finalUrl = finalUrl,
                responseHeaders = rawHeaders,
                responseText = responseText,
                responseBase64 = base64
            });
        }
        catch (OperationCanceledException)
        {
            string kind = cts.IsCancellationRequested ? "abort" : "timeout";
            string errorCode = cts.IsCancellationRequested ? "request_cancelled" : "request_timeout";
            operationResult = cts.IsCancellationRequested ? "cancelled" : "failure";
            operationError = errorCode;
            Record(reqId, method, urlStr, 0, error: errorCode);
            return JsonSerializer.Serialize(new { kind, status = 0, errorCode });
        }
        catch (Exception ex)
        {
            string errorCode = LoginProtocolErrorCode.Classify(ex, cts.IsCancellationRequested);
            operationResult = errorCode == "request_cancelled" ? "cancelled" : "failure";
            operationError = errorCode;
            Record(reqId, method, urlStr, 0, error: errorCode);
            return JsonSerializer.Serialize(new { kind = "error", error = errorCode, errorCode });
        }
        finally
        {
            response?.Dispose();
            ((ICollection<KeyValuePair<string, CancellationTokenSource>>)_pending).Remove(new(reqId, cts));
#if NETFRAMEWORK
            _log($"operation={operationId}; result={operationResult}; error={operationError}");
#else
            ChannelRuntimeEvents.RequestCompleted(operationId, operationResult, operationError);
#endif
        }
    }

    [System.Diagnostics.Conditional("NET8_0_OR_GREATER")]
    private static void Record(string id, string method, string url, int status, IEnumerable<string>? reqHeaders = null,
        IEnumerable<string>? resHeaders = null, string? error = null)
    {
#if !NETFRAMEWORK
        LoginRecorder.Record(id, method, url, status, reqHeaders: reqHeaders, resHeaders: resHeaders, error: error);
#endif
    }

    public void AbortRequest(string reqId)
    {
        if (_pending.TryGetValue(reqId, out var cts))
        {
            try
            {
                cts.Cancel();
            }
            catch { }
        }
    }
}
