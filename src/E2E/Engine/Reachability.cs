// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;

namespace E2E.Engine;

/// <summary>What a connection to a URL ran into, by Node's code for it (upstream's <c>ConnectionProblem</c>).</summary>
internal sealed record ConnectionProblem(string Code, bool Unreachable);

/// <summary>
/// Asks the address of a URL itself what went wrong, for a navigation failure the browser names no network code for, as Firefox and WebKit
/// do (upstream's <c>reachability.ts</c>). The codes are Node's, which upstream reports.
/// </summary>
internal static class Reachability
{
    /// <summary>Upstream's <c>UNREACHABLE_CODES</c>.</summary>
    private static readonly HashSet<string> UnreachableCodes =
    [
        "ECONNREFUSED",
        "ENOTFOUND",
        "EHOSTUNREACH",
        "ENETUNREACH",
        "EAI_AGAIN",
        "ECONNRESET",
        "ETIMEDOUT",
    ];

    /// <summary>
    /// Upstream's <c>connectionProblem</c>: opens a connection to the host and port of an <c>http</c> or <c>https</c> URL, with a TLS
    /// handshake for <c>https</c>, and sends nothing. Null when it opens, the URL is of another scheme, or <paramref name="cancellationToken"/>
    /// is canceled.
    /// </summary>
    public static async Task<ConnectionProblem?> ConnectionProblemAsync(string url, CancellationToken cancellationToken)
    {
        if (
            !Uri.TryCreate(url, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
            || cancellationToken.IsCancellationRequested
        )
        {
            return null;
        }

        var secure = uri.Scheme == Uri.UriSchemeHttps;
        var host = uri.IdnHost.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase) ? "localhost" : uri.IdnHost;
        string? certificate = null;
        try
        {
            using var client = new TcpClient();
            await client.ConnectAsync(host, uri.Port, cancellationToken).ConfigureAwait(false);
            if (secure)
            {
                await using var stream = new SslStream(client.GetStream());
                await stream
                    .AuthenticateAsClientAsync(
                        new SslClientAuthenticationOptions
                        {
                            TargetHost = uri.IdnHost,
                            RemoteCertificateValidationCallback = (_, _, chain, errors) =>
                            {
                                certificate = CertificateCode(chain, errors);
                                return errors == SslPolicyErrors.None;
                            },
                        },
                        cancellationToken
                    )
                    .ConfigureAwait(false);
            }

            return null;
        }
        catch (Exception cause)
            when (cause is SocketException or IOException or AuthenticationException or OperationCanceledException)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return null;
            }

            var code = certificate ?? Code(cause);
            return new ConnectionProblem(code, UnreachableCodes.Contains(code));
        }
    }

    private static string Code(Exception cause) =>
        cause switch
        {
            SocketException socket => socket.SocketErrorCode switch
            {
                SocketError.ConnectionRefused => "ECONNREFUSED",
                SocketError.HostNotFound or SocketError.NoData => "ENOTFOUND",
                SocketError.TryAgain => "EAI_AGAIN",
                SocketError.HostUnreachable => "EHOSTUNREACH",
                SocketError.NetworkUnreachable => "ENETUNREACH",
                SocketError.TimedOut => "ETIMEDOUT",
                SocketError.ConnectionReset or SocketError.ConnectionAborted => "ECONNRESET",
                var other => other.ToString(),
            },
            // A server that drops the connection during the handshake ends the stream, which Node reports as a reset.
            IOException { InnerException: SocketException inner } => Code(inner),
            IOException => "ECONNRESET",
            _ => "EPROTO",
        };

    /// <summary>Node's code for a certificate it does not trust, which the chain's trust decides before the name does; null for a trusted one.</summary>
    private static string? CertificateCode(X509Chain? chain, SslPolicyErrors errors)
    {
        if (errors == SslPolicyErrors.None)
        {
            return null;
        }

        var status = chain?.ChainStatus.Aggregate(X509ChainStatusFlags.NoError, (all, one) => all | one.Status)
            ?? default;
        if (status.HasFlag(X509ChainStatusFlags.UntrustedRoot))
        {
            return chain!.ChainElements.Count == 1 ? "DEPTH_ZERO_SELF_SIGNED_CERT" : "SELF_SIGNED_CERT_IN_CHAIN";
        }

        if (status.HasFlag(X509ChainStatusFlags.PartialChain))
        {
            return "UNABLE_TO_VERIFY_LEAF_SIGNATURE";
        }

        // One flag for both ends of the validity period; Node names them apart.
        if (status.HasFlag(X509ChainStatusFlags.NotTimeValid))
        {
            return chain!.ChainElements.Any(element => element.Certificate.NotBefore > DateTime.Now)
                ? "CERT_NOT_YET_VALID"
                : "CERT_HAS_EXPIRED";
        }

        return errors.HasFlag(SslPolicyErrors.RemoteCertificateNameMismatch)
            ? "ERR_TLS_CERT_ALTNAME_INVALID"
            : "CERT_UNTRUSTED";
    }
}
