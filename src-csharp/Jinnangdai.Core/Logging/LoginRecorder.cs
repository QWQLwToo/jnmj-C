using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Security.Cryptography;
using System.Text;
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
            if (uri.Scheme is not ("https" or "http")) return "<invalid-url>";
            return uri.GetComponents(UriComponents.SchemeAndServer, UriFormat.UriEscaped);
        }
        catch
        {
            return "<invalid-url>";
        }
    }

    public static string[] FilterHeaderNames(IEnumerable<string>? headers)
    {
        if (headers == null) return Array.Empty<string>();
        return headers.Select(h => h.Split(':')[0].Trim().ToLowerInvariant())
                      .Where(h => h is "authorization" or "cookie" or "set-cookie" or "content-type" or "content-length" or "location" or "accept" or "user-agent")
                      .Distinct()
                      .Take(8)
                      .ToArray();
    }

    public static void Record(string reqId, string method, string url, int status, IEnumerable<string>? reqHeaders = null, IEnumerable<string>? resHeaders = null, string? error = null)
    {
        reqId = CorrelationId(reqId);
        method = method.ToUpperInvariant() is "GET" or "POST" or "HEAD" or "PUT" or "DELETE" or "PATCH" or "OPTIONS" ? method.ToUpperInvariant() : "OTHER";
        status = status is >= 100 and <= 599 ? status : 0;
        error = error == null ? null : SafeError(error);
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

    public static string CorrelationId(string value) => "net-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)))[..16];

    private static string SafeError(string error) => error switch
    {
        "invalid_url" or "request_cancelled" or "request_timeout" or "tls_validation_failed" or "connect_failed" or
        "network_failed" or "request_schema_invalid" or "response_invalid" or "response_read_failed" or "request_failed" => error,
        _ => "request_failed"
    };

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
