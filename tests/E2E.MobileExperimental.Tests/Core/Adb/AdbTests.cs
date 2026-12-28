// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.MobileExperimental.Core.Android;

namespace E2E.MobileExperimental.Tests.Core.Adb;

/// <summary>
/// The tests of upstream's <c>android/adb/tests.rs</c> that read a server's address. The rest of the file talks to a server, and
/// comes with the Android backend (#4647).
/// </summary>
public sealed class AdbTests
{
    [Fact]
    public void Only_an_address_nobody_chose_may_have_a_server_started()
    {
        static (string, bool, bool) Choose(string? host, ushort? port, string? envHost, string? envPort)
        {
            var server = Server.Choose(host, port, null, envHost, envPort);
            return (server.Address(), server.MayStart, server.IsLocal());
        }

        Assert.Equal(("127.0.0.1:5037", true, true), Choose(null, null, null, null));
        Assert.Equal(("10.1.2.3:6000", false, false), Choose("10.1.2.3", 6000, "other", "7000"));
        Assert.Equal(("sandbox.example:7000", false, false), Choose(null, null, "sandbox.example", "7000"));
        Assert.Equal(("127.0.0.1:5037", false, true), Choose("127.0.0.1", null, null, null));
        Assert.Equal(("127.0.0.1:5038", false, true), Choose(null, 5038, null, null));
    }

    [Fact]
    public void The_socket_of_adb_goes_before_its_other_variables_and_after_a_named_server()
    {
        static (string, bool) Choose(string? host, ushort? port, string socket)
        {
            var server = Server.Choose(host, port, socket, "other", "7000");
            return (server.Address(), server.MayStart);
        }

        Assert.Equal(("sandbox.example:6000", false), Choose(null, null, "tcp:sandbox.example:6000"));
        Assert.Equal(("::1:6000", false), Choose(null, null, "tcp:[::1]:6000"));
        Assert.Equal(("127.0.0.1:6000", false), Choose(null, null, "tcp:6000"));
        Assert.Equal(("127.0.0.1:5037", true), Choose(null, null, "tcp:5037"));
        Assert.Equal(("10.1.2.3:7000", false), Choose("10.1.2.3", null, "tcp:6000"));
        Assert.Equal(("other:5038", false), Choose(null, 5038, "tcp:6000"));
        foreach (var spec in new[] { "localfilesystem:/tmp/adb.sock", "tcp:sandbox.example" })
        {
            var (address, mayStart) = Choose(null, null, spec);
            // The usual server is not the one that was asked for.
            Assert.StartsWith(spec, address, StringComparison.Ordinal);
            Assert.False(mayStart, address);
        }
    }

    [Fact]
    public void A_server_is_claimed_by_where_it_is_and_not_by_what_named_it()
    {
        static List<string> Qualifiers(string? host, ushort? port, string? envHost, string? envPort) =>
            Server.Choose(host, port, null, envHost, envPort).Qualifiers();
        (string?, ushort?)[] usual =
        [
            (null, null),
            ("localhost", null),
            ("LOCALHOST", 5037),
            ("127.0.0.1", null),
            ("::1", null),
        ];
        foreach (var (host, port) in usual)
        {
            Assert.Empty(Qualifiers(host, port, null, null));
            Assert.Empty(Qualifiers(null, null, host, port is null ? null : "5037"));
        }

        // The same one, once through the environment and once by its name.
        Assert.Equal(["sandbox.example", "7000"], Qualifiers(null, null, "Sandbox.example", "7000"));
        Assert.Equal(["sandbox.example", "7000"], Qualifiers("sandbox.example", 7000, null, null));
        Assert.Empty(Qualifiers("127.0.0.1", 5037, "sandbox.example", "7000"));
    }
}
