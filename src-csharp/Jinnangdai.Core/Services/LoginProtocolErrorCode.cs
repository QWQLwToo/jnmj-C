using System.IO;
using System.Net.Http;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Text.Json;

namespace Jinnangdai.Core.Services;

internal static class LoginProtocolErrorCode
{
    public static string Classify(Exception exception, bool cancelled) =>
        cancelled ? "request_cancelled" : exception switch
        {
            OperationCanceledException => "request_timeout",
            AuthenticationException => "tls_validation_failed",
            SocketException => "connect_failed",
            HttpRequestException { InnerException: AuthenticationException } => "tls_validation_failed",
            HttpRequestException { InnerException: SocketException } => "connect_failed",
            HttpRequestException => "network_failed",
            JsonException => "request_schema_invalid",
            InvalidDataException => "response_invalid",
            IOException => "response_read_failed",
            _ => "request_failed"
        };
}
