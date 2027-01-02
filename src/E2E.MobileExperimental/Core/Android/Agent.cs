// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace E2E.MobileExperimental.Core.Android;

// The server on the device: how it is started, and how it is spoken to. Upstream's `android/agent.rs`.

internal enum Hosting
{
    /// <summary>Pushes the DEX and runs it as the shell user, with nothing installed.</summary>
    AppProcess,

    /// <summary>
    /// Installs the APK and runs it as an instrumentation, for a device that refuses the other way. The APK stays installed,
    /// so a slow start or a lost connection is no reason for it.
    /// </summary>
    Instrumentation,
}

/// <summary>Why the server did not start.</summary>
/// <param name="Failure">What happened.</param>
/// <param name="Refused">
/// The device turned down this way to start it, so the other one is worth a try. A lost connection, or a server that came up
/// and then failed, says nothing of the way.
/// </param>
internal sealed record Unstarted(DriverFailure Failure, bool Refused);

/// <summary>Upstream's <c>Operation::changes</c>.</summary>
internal static class OperationMethods
{
    /// <summary>Whether it changes the device or the app, so that it must not be sent twice.</summary>
    public static bool Changes(this Operation operation) =>
        operation
            is Operation.Touch
                or Operation.Drag
                or Operation.Hover
                or Operation.Key
                or Operation.Type
                or Operation.Focus
                or Operation.SetText
                or Operation.Paste
                or Operation.WriteClipboard
                or Operation.WriteLocale;
}

/// <summary>A connection to the server.</summary>
internal sealed class Link(Socket socket, Shell host) : IDisposable
{
    /// <summary>The part of the replies that arrived and was not used.</summary>
    private readonly List<byte> _inbox = [];

    public Socket Socket { get; } = socket;

    /// <summary>The request whose call gave up on its reply. The server is at it still, and takes no other before it is done.</summary>
    public uint? Unanswered { get; set; }

    /// <summary>Waits for the reply to one request.</summary>
    public Reply Receive(uint id, Call call)
    {
        var chunk = new byte[64 * 1024];
        while (true)
        {
            while (Protocol.Reply(CollectionsMarshal.AsSpan(_inbox)) is var (reply, length))
            {
                _inbox.RemoveRange(0, length);
                if (reply.Id == id)
                {
                    return reply;
                }
            }

            var count = Socket.ReadSome(chunk, call);
            if (count == 0)
            {
                throw new DriverFailureException(
                    DriverFailure
                        .Engine($"{call.Label}: the server on the device ended")
                        .WithHint(
                            "the device may have restarted, or another automation tool took its UiAutomation connection"
                        )
                        .AsRetryable()
                );
            }

            _inbox.AddRange(chunk.AsSpan(0, count));
        }
    }

    /// <summary>The command that hosts the server is kept open, since its output is the only place a crash shows.</summary>
    public void Dispose()
    {
        try
        {
            Socket.Dispose();
        }
        finally
        {
            host.Dispose();
        }
    }
}

/// <summary>Speaks to the server, and starts it again when it is gone.</summary>
internal sealed class Agent : IDisposable
{
    /// <summary>
    /// How long the server may take to start. It is up in about a second, but a device that just booted on a busy machine
    /// needs more than ten. It is less than the minute a run gives an engine to start, so that the reason is what the
    /// run shows. Upstream's <c>START</c>.
    /// </summary>
    private static readonly TimeSpan StartLimit = TimeSpan.FromSeconds(45);

    /// <summary>Android has one place for a UiAutomation client, and frees it a moment after the last one is gone.</summary>
    private static readonly TimeSpan PlaceFrees = TimeSpan.FromSeconds(2);

    private static readonly TimeSpan PlaceRetry = TimeSpan.FromMilliseconds(50);

    /// <summary>What Android says when the place is taken.</summary>
    private const string PlaceTaken = "already registered";

    /// <summary>What the server prints once it listens.</summary>
    private const string Ready = "e2e-ready";

    private readonly Device _device;
    private Link? _link;
    private uint _requests;

    private Agent(Device device) => _device = device;

    internal Hosting Hosting { get; private set; } = Hosting.AppProcess;

    public static (Agent Agent, Hello Hello) Start(Device device, Call call)
    {
        var agent = new Agent(device);
        try
        {
            var (hello, unstarted) = agent.Launch(call);
            if (unstarted is { Refused: false })
            {
                throw new DriverFailureException(Taken(unstarted.Failure));
            }

            if (unstarted is { Failure: var refused })
            {
                agent.Hosting = Hosting.Instrumentation;
                (hello, unstarted) = agent.Launch(call);
                if (unstarted is { Failure: var failure })
                {
                    throw new DriverFailureException(
                        failure.Code != DriverErrorCode.EngineFailure
                        || failure.Message.Contains(PlaceTaken, StringComparison.Ordinal)
                            ? Taken(failure)
                            : DriverFailure
                                .Engine(
                                    $"{call.Label}: the automation server did not start on {device.Serial}. Under app_process: {refused.Message}. As an instrumentation: {failure.Message}"
                                )
                                .WithHint(
                                    "some vendors block it until \"USB debugging (Security settings)\" and \"Install via USB\" are on in the developer options"
                                )
                    );
                }
            }

            return (agent, hello!);
        }
        catch
        {
            agent.Dispose();
            throw;
        }
    }

    /// <summary>Starts the server in the current way, waiting for the UiAutomation place if another client just left it.</summary>
    private (Hello? Hello, Unstarted? Unstarted) Launch(Call call)
    {
        var deadline = Call.Now + PlaceFrees;
        while (true)
        {
            var limited = call.Capped(StartLimit);
            Unstarted? unstarted;
            try
            {
                unstarted = LaunchOnce(limited);
                if (unstarted is null)
                {
                    var (answer, refusal) = Send(Operation.Hello, new Arguments(), limited);
                    return refusal is { Failure: var failed }
                        ? throw new DriverFailureException(failed)
                        : (new Reader(answer!).Hello(), null);
                }
            }
            catch (DriverFailureException failure)
            {
                unstarted = new Unstarted(failure.Failure, Refused: false);
            }

            var isTaken = unstarted.Failure.Message.Contains(PlaceTaken, StringComparison.Ordinal);
            if (isTaken && Call.Now < deadline)
            {
                call.Wait(PlaceRetry);
                continue;
            }

            Unlink();
            call.Check();
            return (null, new Unstarted(DidNotStart(unstarted.Failure), unstarted.Refused && !isTaken));
        }
    }

    // Null once the server is up and connected to.
    private Unstarted? LaunchOnce(Call call)
    {
        Unlink();
        var socket = SocketName();
        string command;
        if (Hosting == Hosting.AppProcess)
        {
            var dex = Artifacts.DexPath();
            using (var files = _device.Sync(call))
            {
                if (files.Push(Artifacts.Dex.Span, dex, Convert.ToUInt32("644", 8), call) is { } refused)
                {
                    return new Unstarted(refused, Refused: true);
                }
            }

            // Servers of other versions stay behind when the driver is updated.
            command =
                $"for old in /data/local/tmp/e2e-android-*.dex; do [ \"$old\" = {dex} ] || rm -f \"$old\"; done; CLASSPATH={dex} exec app_process / {Artifacts.MainClass} {socket} 2>&1";
        }
        else
        {
            Install(call);
            command = $"am instrument -w -r --no-hidden-api-checks -e socket {socket} {Artifacts.Instrumentation} 2>&1";
        }

        var host = _device.Start(command, call);
        var linked = false;
        try
        {
            try
            {
                host.LineAfter(Ready, call);
            }
            catch (DriverFailureException failure)
            {
                return new Unstarted(failure.Failure, host.HasExited());
            }

            _link = new Link(_device.Open($"localabstract:{socket}", call), host);
            linked = true;
            return null;
        }
        finally
        {
            if (!linked)
            {
                host.Dispose();
            }
        }
    }

    private void Install(Call call)
    {
        var listed = _device.Ask(["package", "list", "packages", "--show-versioncode", Artifacts.Package], call);
        var version = AndroidBackend
            .Lines(listed)
            .Select(line => Stripped(Stripped(Stripped(line.Trim(), "package:"), Artifacts.Package), " versionCode:"))
            .FirstOrDefault(found => found is not null);
        if (version is not null)
        {
            if (version.Trim() == Artifacts.VersionCode().ToString(CultureInfo.InvariantCulture))
            {
                return;
            }

            // Another version may be newer or signed with another key, and neither can be replaced in place.
            _device.Cmd(["package", "uninstall", Artifacts.Package], call);
        }

        var size = Artifacts.Apk.Length.ToString(CultureInfo.InvariantCulture);
        using var apk = new MemoryStream(Artifacts.Apk.ToArray(), writable: false);
        var answer = _device.CmdWithFile(
            ["package", "install", "-r", "-t", "-S", size],
            apk,
            Artifacts.Apk.Length,
            call
        );
        if (!answer.Contains("Success", StringComparison.Ordinal))
        {
            throw new DriverFailureException(Adb.Said(call, "the server's APK was not installed", answer));
        }

        static string? Stripped(string? text, string prefix) =>
            text is not null && text.StartsWith(prefix, StringComparison.Ordinal) ? text[prefix.Length..] : null;
    }

    /// <summary>Runs one operation, and answers with its bytes.</summary>
    public byte[] Request(Operation operation, Arguments arguments, Call call)
    {
        var (answer, refused) = Attempt(operation, arguments, call);
        return refused is { Failure: var failure } ? throw new DriverFailureException(failure) : answer!;
    }

    /// <summary>Runs one operation, and keeps a refusal of the device apart from a failure to reach it.</summary>
    public (byte[]? Answer, (Refusal Refusal, DriverFailure Failure)? Refused) Attempt(
        Operation operation,
        Arguments arguments,
        Call call
    )
    {
        CatchUp(call);
        if (_link?.Socket.IsOpen() != true)
        {
            Relaunch(call);
        }

        try
        {
            return Send(operation, arguments, call);
        }
        // The end of the server shows only now. What changes nothing can be asked again.
        catch (DriverFailureException)
            when (_link is null && !operation.Changes() && !call.Token.IsCancelled && call.Remaining > TimeSpan.Zero)
        {
            Relaunch(call);
            return Send(operation, arguments, call);
        }
    }

    private void Relaunch(Call call)
    {
        if (Launch(call).Unstarted is { } unstarted)
        {
            throw new DriverFailureException(Taken(unstarted.Failure));
        }
    }

    /// <summary>
    /// Waits until the server is done with what an earlier call left it with. A request sent before that would be carried out
    /// whenever the server gets to it, which can be after its own call ended.
    /// </summary>
    private void CatchUp(Call call)
    {
        if (_link is not { Unanswered: { } id } link)
        {
            return;
        }

        try
        {
            link.Receive(id, call);
            link.Unanswered = null;
        }
        // It ended with that request, and is started again for this one.
        catch (DriverFailureException failure) when (failure.Failure.Code == DriverErrorCode.EngineFailure)
        {
            Unlink();
        }
        catch (DriverFailureException failure) when (failure.Failure.Code == DriverErrorCode.Timeout)
        {
            throw new DriverFailureException(
                new DriverFailure(
                    failure.Failure.Code,
                    $"{call.Label} ran out of time waiting for the device to finish an earlier call"
                )
            );
        }
    }

    private (byte[]? Answer, (Refusal Refusal, DriverFailure Failure)? Refused) Send(
        Operation operation,
        Arguments arguments,
        Call call
    )
    {
        call.Check();
        var id = unchecked(++_requests);
        var link = _link
            ?? throw new DriverFailureException(
                DriverFailure.Engine($"{call.Label}: the server on the device is gone")
            );
        try
        {
            link.Socket.WriteAll(Protocol.Request(id, operation, arguments), call);
        }
        catch (DriverFailureException)
        {
            // Part of a request may be on its way, and nothing can follow it.
            Unlink();
            throw;
        }

        Reply reply;
        try
        {
            reply = link.Receive(id, call);
        }
        catch (DriverFailureException failure)
        {
            if (failure.Failure.Code == DriverErrorCode.EngineFailure)
            {
                Unlink();
            }
            else
            {
                link.Unanswered = id;
            }

            if (operation.Changes())
            {
                throw new DriverFailureException(failure.Failure.AsDelivered());
            }

            throw;
        }

        if (reply.Refused is not var (refusal, message))
        {
            return (reply.Answer, null);
        }

        var refused = new DriverFailure(refusal.Code(), $"{call.Label}: {message}");
        return (null, (refusal, reply.Delivered ? refused.AsDelivered() : refused));
    }

    /// <summary><paramref name="forSnapshot"/> asks as well whether a window forbids captures, which takes a capture to tell.</summary>
    public Tree Tree(uint? maxDepth, uint? maxChildren, bool forSnapshot, Call call)
    {
        static int Limit(uint? limit) => limit is { } value ? (int)Math.Min(value, int.MaxValue) : -1;
        var arguments = new Arguments().Int(Limit(maxDepth)).Int(Limit(maxChildren)).Flag(forSnapshot);
        var answer = Request(Operation.Tree, arguments, call);
        return Android.Tree.DisableContents(Android.Tree.FoldRoles(new Reader(answer).Tree()));
    }

    public void Key(int code, int meta, Call call) => Request(Operation.Key, new Arguments().Int(code).Int(meta), call);

    public void Dispose() => Unlink();

    private void Unlink()
    {
        var link = _link;
        _link = null;
        link?.Dispose();
    }

    /// <summary>Of a start whose call still has time. One that was slow may work the next time, and nothing of the request went out.</summary>
    internal static DriverFailure DidNotStart(DriverFailure failure)
    {
        var started = DriverFailure.Engine(failure.Message);
        started = failure.Hint is { } hint ? started.WithHint(hint) : started;
        return failure.Retryable || failure.Code == DriverErrorCode.Timeout ? started.AsRetryable() : started;
    }

    private static DriverFailure Taken(DriverFailure failure) =>
        !failure.Message.Contains(PlaceTaken, StringComparison.Ordinal)
            ? failure
            : DriverFailure
                .Engine("another automation tool is connected to the device, and Android allows one at a time")
                .WithHint("stop the other tool: uiautomator, Appium, Espresso, or another e2e run on this device")
                .AsRetryable();

    /// <summary>A name no other session has. It cannot be guessed either, though the server turns away everyone but adbd anyway.</summary>
    private static string SocketName() => $"e2e-android-{Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(8))}";
}
