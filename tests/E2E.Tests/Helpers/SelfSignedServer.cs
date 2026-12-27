// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace E2E.Tests.Helpers;

/// <summary>Upstream's <c>createSecureServer(SELF_SIGNED)</c>: a TLS server whose certificate nothing trusts.</summary>
internal sealed class SelfSignedServer : IDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly X509Certificate2 _certificate = CreateCertificate();

    public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

    public static SelfSignedServer Start()
    {
        var server = new SelfSignedServer();
        server._listener.Start();
        _ = server.AcceptAsync();
        return server;
    }

    public void Dispose()
    {
        _listener.Stop();
        _certificate.Dispose();
    }

    private static X509Certificate2 CreateCertificate()
    {
        using var key = RSA.Create(2048);
        var request = new CertificateRequest("CN=127.0.0.1", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        var names = new SubjectAlternativeNameBuilder();
        names.AddIpAddress(IPAddress.Loopback);
        request.CertificateExtensions.Add(names.Build());
        using var certificate = request.CreateSelfSigned(
            DateTimeOffset.UtcNow.AddDays(-1),
            DateTimeOffset.UtcNow.AddDays(1)
        );
        // Windows' TLS refuses a certificate with an ephemeral key.
        return X509CertificateLoader.LoadPkcs12(certificate.Export(X509ContentType.Pkcs12), password: null);
    }

    private async Task AcceptAsync()
    {
        while (true)
        {
            TcpClient client;
            try
            {
                client = await _listener.AcceptTcpClientAsync();
            }
            catch (Exception ex) when (ex is SocketException or ObjectDisposedException)
            {
                return;
            }

            _ = HandshakeAsync(client);
        }
    }

    [SlopwatchSuppress("SW003", "A client that does not trust the certificate ends the handshake, which is the point")]
    private async Task HandshakeAsync(TcpClient client)
    {
        using (client)
        {
            try
            {
                await using var stream = new SslStream(client.GetStream());
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                await stream.AuthenticateAsServerAsync(
                    new SslServerAuthenticationOptions { ServerCertificate = _certificate },
                    timeout.Token
                );
                _ = await stream.ReadAsync(new byte[1], timeout.Token);
            }
            catch (Exception ex)
                when (ex
                        is IOException
                            or System.Security.Authentication.AuthenticationException
                            or OperationCanceledException
                            or ObjectDisposedException
                )
            {
                // The browser ends the handshake it does not trust.
            }
        }
    }
}
