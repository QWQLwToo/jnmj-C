using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using Jinnangdai.Common.Diagnostics;

namespace Jinnangdai.Core.Logging;

public record LoginEvidenceItem(
    long Timestamp,
    string ReqId,
    string Method,
    string RedactedUrl,
    int Status,
    string[] RequestHeaders,
    string[] ResponseHeaders,
    string? Error
);

public static class LoginRecorder
{
    private const int MaxEvidenceCount = 40;
    private static readonly ConcurrentQueue<LoginEvidenceItem> EvidenceQueue = new();

    public static string RedactUrl(string rawUrl)
    {
        if (string.IsNullOrWhiteSpace(rawUrl)) return string.Empty;
        try
        {
            var uri = new Uri(rawUrl);
            var queryKeys = new List<string>();
            if (!string.IsNullOrEmpty(uri.Query))
            {
                var q = uri.Query.TrimStart('?');
                foreach (var pair in q.Split('&', StringSplitOptions.RemoveEmptyEntries))
                {
                    int eq = pair.IndexOf('=');
                    string key = eq >= 0 ? pair.Substring(0, eq) : pair;
                    if (!string.IsNullOrEmpty(key) && !queryKeys.Contains(key))
                    {
                        queryKeys.Add(key);
                    }
                }
            }

            string qs = queryKeys.Count > 0 ? "?" + string.Join("&", queryKeys) : "";
            return $"{uri.Scheme}://{uri.Authority}{uri.AbsolutePath}{qs}";
        }
        catch
        {
            return $"<url:{rawUrl.Length}>";
        }
    }

    public static string[] FilterHeaderNames(IEnumerable<string>? headers)
    {
        if (headers == null) return Array.Empty<string>();
        return headers.Select(h => h.Split(':')[0].Trim().ToLowerInvariant())
                      .Where(h => !string.IsNullOrEmpty(h))
                      .Distinct()
                      .ToArray();
    }

    public static void Record(string reqId, string method, string url, int status, IEnumerable<string>? reqHeaders = null, IEnumerable<string>? resHeaders = null, string? error = null)
    {
        // Host and outcome only: request/response bodies, credentials and URL paths never enter the runtime terminal.
        string host = Uri.TryCreate(url, UriKind.Absolute, out var target) ? target.Host : "invalid-host";
        DiagnosticLog.Write("login-bridge", $"请求结束 · {method} · host={host}; status={status}" + (error == null ? "" : "; result=" + error),
            level: error != null || status == 0 || status >= 400 ? DiagnosticLevel.Warning : DiagnosticLevel.Success);
        var item = new LoginEvidenceItem(
            DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            reqId,
            method,
            RedactUrl(url),
            status,
            FilterHeaderNames(reqHeaders),
            FilterHeaderNames(resHeaders),
            error
        );

        EvidenceQueue.Enqueue(item);
        while (EvidenceQueue.Count > MaxEvidenceCount)
        {
            EvidenceQueue.TryDequeue(out _);
        }
    }

    public static List<LoginEvidenceItem> TakeEvidence()
    {
        var list = new List<LoginEvidenceItem>();
        while (EvidenceQueue.TryDequeue(out var item))
        {
            list.Add(item);
        }
        return list;
    }

    public static string DumpEvidenceJson()
    {
        var evidence = EvidenceQueue.ToArray();
        return JsonSerializer.Serialize(new
        {
            format = "jnd-login-evidence/1",
            recordedAt = DateTimeOffset.UtcNow,
            count = evidence.Length,
            items = evidence
        }, new JsonSerializerOptions { WriteIndented = true });
    }
}
