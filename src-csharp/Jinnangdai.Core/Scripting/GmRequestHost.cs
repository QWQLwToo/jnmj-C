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
using Jinnangdai.Core.Logging;

namespace Jinnangdai.Core.Scripting;

public class GmRequestHost
{
    private readonly HttpClient _client;
    private readonly CookieContainer _cookies = new();
    private readonly ConcurrentDictionary<string, CancellationTokenSource> _pending = new();

    private static readonly string[] SteamBootstrapIps =
    [
        "23.202.152.218",
        "23.222.49.49",
        "23.62.176.223",
        "23.34.124.241",
        "23.197.161.19"
    ];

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

    public GmRequestHost()
        : this(CreateDefaultClient())
    {
    }

    internal GmRequestHost(HttpClient client)
    {
        _client = client;
        _client.MaxResponseContentBufferSize = 24 * 1024 * 1024;
    }

    private static HttpClient CreateDefaultClient()
    {
        var handler = new SocketsHttpHandler
        {
            UseCookies = false,
            AllowAutoRedirect = false,
            AutomaticDecompression = DecompressionMethods.All,
            ConnectCallback = async (context, cancellationToken) =>
            {
                string host = context.DnsEndPoint.Host;
                int port = context.DnsEndPoint.Port;

                if (host.Equals("steamcommunity.com", StringComparison.OrdinalIgnoreCase) ||
                    host.Equals("api.steampowered.com", StringComparison.OrdinalIgnoreCase))
                {
                    try
                    {
                        var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
                        using var quickCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                        quickCts.CancelAfter(2000);
                        await socket.ConnectAsync(host, port, quickCts.Token);
                        return new NetworkStream(socket, ownsSocket: true);
                    }
                    catch
                    {
                        foreach (var ip in SteamBootstrapIps)
                        {
                            try
                            {
                                var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
                                using var ipCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                                ipCts.CancelAfter(2500);
                                await socket.ConnectAsync(IPAddress.Parse(ip), port, ipCts.Token);
                                return new NetworkStream(socket, ownsSocket: true);
                            }
                            catch { }
                        }
                    }
                }

                var defaultSocket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
                await defaultSocket.ConnectAsync(context.DnsEndPoint, cancellationToken);
                return new NetworkStream(defaultSocket, ownsSocket: true);
            }
        };

        return new HttpClient(handler)
        {
            Timeout = TimeSpan.FromSeconds(60)
        };
    }

    public static string SanitizeHeaderValue(string? val)
    {
        if (string.IsNullOrEmpty(val)) return string.Empty;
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

    public async Task<string> ExecuteRequestAsync(string reqId, string requestJson, List<string>? connects = null)
    {
        using var cts = new CancellationTokenSource();
        _pending[reqId] = cts;

        string method = "GET";
        string urlStr = "";
        HttpResponseMessage? response = null;

        try
        {
            using var doc = JsonDocument.Parse(requestJson);
            var root = doc.RootElement;

            method = root.TryGetProperty("method", out var mProp) ? mProp.GetString() ?? "GET" : "GET";
            urlStr = root.TryGetProperty("url", out var uProp) ? uProp.GetString() ?? "" : "";
            string redirectMode = root.TryGetProperty("redirect", out var redProp) ? redProp.GetString() ?? "" : "";
            bool isManualRedirect = string.Equals(redirectMode, "manual", StringComparison.OrdinalIgnoreCase);
            bool isAnonymous = root.TryGetProperty("anonymous", out var anonProp) && anonProp.GetBoolean();
            string? explicitCookie = root.TryGetProperty("cookie", out var cProp) ? cProp.GetString() : null;
            string responseType = root.TryGetProperty("responseType", out var rtProp) ? rtProp.GetString() ?? "text" : "text";
            int timeoutMs = root.TryGetProperty("timeout", out var tProp) ? tProp.GetInt32() : 20000;

            cts.CancelAfter(Math.Clamp(timeoutMs > 0 ? timeoutMs : 20000, 1, 60000));

            if (!Uri.TryCreate(urlStr, UriKind.Absolute, out var currentUri) ||
                (currentUri.Scheme != Uri.UriSchemeHttp && currentUri.Scheme != Uri.UriSchemeHttps))
            {
                LoginRecorder.Record(reqId, method, urlStr, 0, error: "Invalid absolute URL");
                return JsonSerializer.Serialize(new { kind = "error", error = "Invalid absolute URL: " + urlStr });
            }

            string currentMethod = method.ToUpperInvariant();
            string? currentData = root.TryGetProperty("data", out var dProp) ? dProp.GetString() : null;
            Uri originUri = currentUri;

            int maxHops = isManualRedirect ? 1 : 6;
            string finalUrl = urlStr;

            var reqHeaderNames = new List<string>();

            for (int hop = 0; hop < maxHops; hop++)
            {
                if (!HostAllowed(currentUri.Host, connects))
                {
                    LoginRecorder.Record(reqId, method, currentUri.ToString(), 0, error: $"Host {currentUri.Host} not in whitelist");
                    return JsonSerializer.Serialize(new { kind = "error", error = $"Host {currentUri.Host} not in @connect whitelist" });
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
                    string cookieHeader = _cookies.GetCookieHeader(currentUri);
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

                response = await _client.SendAsync(request, HttpCompletionOption.ResponseContentRead, cts.Token);
                // Manual redirect callers bind the exact URL, including escaped
                // query bytes. Uri.ToString() unescapes them and breaks that check.
                finalUrl = isManualRedirect ? urlStr : response.RequestMessage?.RequestUri?.AbsoluteUri ?? currentUri.AbsoluteUri;

                int statusCode = (int)response.StatusCode;

                // 收集 Set-Cookie 存入内部 CookieContainer
                if (response.Headers.TryGetValues("Set-Cookie", out var receivedSetCookies))
                {
                    foreach (var sc in receivedSetCookies)
                    {
                        try { _cookies.SetCookies(currentUri, sc); } catch { }
                    }
                }

                // 判定是否属于自动重定向
                if (!isManualRedirect && (statusCode is 301 or 302 or 303 or 307 or 308) && response.Headers.Location != null)
                {
                    var nextUri = new Uri(currentUri, response.Headers.Location);
                    if (!string.Equals(nextUri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) &&
                        !string.Equals(nextUri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
                    {
                        return JsonSerializer.Serialize(new { kind = "error", error = "Redirect target scheme is not allowed" });
                    }
                    if (!HostAllowed(nextUri.Host, connects))
                    {
                        return JsonSerializer.Serialize(new { kind = "error", error = $"Redirect target host {nextUri.Host} not in @connect whitelist" });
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
                        return JsonSerializer.Serialize(new { kind = "error", error = "Redirect limit exceeded" });
                    }
                    currentUri = nextUri;
                    continue;
                }

                break;
            }

            if (response == null)
            {
                LoginRecorder.Record(reqId, method, urlStr, 0, reqHeaders: reqHeaderNames, error: "No response received");
                return JsonSerializer.Serialize(new { kind = "error", error = "No response received" });
            }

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
                byte[] raw = await response.Content.ReadAsByteArrayAsync(cts.Token);
                base64 = Convert.ToBase64String(raw);
            }
            else
            {
                responseText = await response.Content.ReadAsStringAsync(cts.Token);
            }

            LoginRecorder.Record(reqId, method, urlStr, (int)response.StatusCode, reqHeaders: reqHeaderNames, resHeaders: headersList);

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
            LoginRecorder.Record(reqId, method, urlStr, 0, error: "Timeout / OperationCanceled");
            return JsonSerializer.Serialize(new { kind = "abort", status = 0 });
        }
        catch (Exception ex)
        {
            LoginRecorder.Record(reqId, method, urlStr, 0, error: ex.Message);
            return JsonSerializer.Serialize(new { kind = "error", error = ex.Message });
        }
        finally
        {
            response?.Dispose();
            _pending.TryRemove(reqId, out _);
        }
    }

    public void AbortRequest(string reqId)
    {
        if (_pending.TryRemove(reqId, out var cts))
        {
            try
            {
                cts.Cancel();
            }
            catch { }
        }
    }
}
