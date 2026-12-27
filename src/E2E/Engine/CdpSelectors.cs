// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Reflection;
using System.Runtime.ExceptionServices;
using Microsoft.Playwright;

namespace E2E.Engine;

/// <summary>Registers the engine's selector engines in a CDP default context (upstream's <c>web/src/cdp-selectors.ts</c>); every locator and secure-field mask needs them.</summary>
internal static class CdpSelectors
{
    /// <summary>
    /// Playwright seeds custom selectors only in newly created contexts, not the persistent context
    /// <c>ConnectOverCDPAsync</c> returns, and its public register API rejects an already registered name before reaching that
    /// context. This sends the same <c>registerSelectorEngine</c> message <c>Selectors.RegisterAsync</c> sends to a context
    /// (upstream <c>registerCdpSelectors</c>). A Playwright that cannot take the message fails the connection: every locator and secure-field mask
    /// resolves through these engines.
    /// </summary>
    public static Task RegisterCdpSelectorsAsync(
        IBrowserContext context,
        TimeSpan timeout,
        CancellationToken cancellationToken
    ) => RegisterCdpSelectorsAsync(context, FindChannel(context), timeout, cancellationToken);

    /// <summary>
    /// Registers through <paramref name="channel"/>, the context's message channel (upstream reads <c>context._channel</c>); null
    /// is a context with none. .NET-only overload, so tests can stand in for the channel as upstream's test stubs <c>_channel</c>.
    /// </summary>
    internal static async Task RegisterCdpSelectorsAsync(
        IBrowserContext context,
        ISelectorChannel? channel,
        TimeSpan timeout,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (timeout <= TimeSpan.Zero)
        {
            throw new EngineException(
                EngineErrorCodes.OperationTimeout,
                "CDP selector registration timed out",
                retryable: false
            );
        }

        if (channel is null)
        {
            throw new EngineException(
                EngineErrorCodes.UnsupportedCapability,
                "this Playwright version cannot register selector engines in the CDP context; locators and secure-field masks need them",
                retryable: false
            );
        }

        // A CDP context is Chromium: every engine runs in Playwright's utility world (a content script), as upstream runs its engine
        // scripts in an isolated world there (e2e-inc/e2e#3954).
        foreach (
            var (name, source, contentScript) in SelectorEngines
                .All.Select(engine => (engine.Name, engine.Source, ContentScript: true))
                .Concat(
                    SelectorEngines.ContentScripts.Select(engine => (engine.Name, engine.Source, ContentScript: true))
                )
        )
        {
            try
            {
                await channel
                    .RegisterSelectorEngineAsync(
                        name,
                        "(" + source + ")(undefined)",
                        contentScript,
                        timeout,
                        cancellationToken
                    )
                    .WaitAsync(timeout, cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (TimeoutException ex)
            {
                throw new EngineException(
                    EngineErrorCodes.OperationTimeout,
                    "CDP selector registration timed out",
                    retryable: false,
                    ex
                );
            }
            catch (PlaywrightException ex)
                when (ex.Message.EndsWith(
                        $"\"{name}\" selector engine has been already registered",
                        StringComparison.Ordinal
                    )
                )
            {
                // A version that seeds CDP contexts already has our process-wide registration.
            }
        }
    }

    /// <summary>The context's <c>registerSelectorEngine</c> message channel (upstream's <c>SelectorChannel</c>); .NET-only seam over Playwright's internal send.</summary>
    internal interface ISelectorChannel
    {
        /// <summary>Sends <c>registerSelectorEngine</c> for one engine.</summary>
        Task RegisterSelectorEngineAsync(
            string name,
            string source,
            bool contentScript,
            TimeSpan timeout,
            CancellationToken cancellationToken
        );
    }

    // The message channel is internal to Playwright's ChannelOwner, so it is reached by reflection, as upstream reaches _channel.
    // Playwright 1.66 moves the send onto a generated Protocol.BrowserContextChannel with a typed registerSelectorEngine call.
    private static ReflectedChannel? FindChannel(IBrowserContext context)
    {
        for (var type = context.GetType(); type is not null; type = type.BaseType)
        {
            var channel = type.GetField(
                "_channel",
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly
            );
            if (channel is null)
            {
                continue;
            }

            var register = channel
                .FieldType.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                .FirstOrDefault(method =>
                    method.Name == "RegisterSelectorEngineAsync"
                    && method.GetParameters().Length == 2
                    && method
                        .GetParameters()[0]
                        .ParameterType.Name.Contains("RegisterSelectorEngineParams", StringComparison.Ordinal)
                );
            if (register is not null)
            {
                return new ReflectedChannel(context, channel, register);
            }
        }

        return null;
    }

    private sealed class ReflectedChannel(IBrowserContext context, FieldInfo channelField, MethodInfo register)
        : ISelectorChannel
    {
        public Task RegisterSelectorEngineAsync(
            string name,
            string source,
            bool contentScript,
            TimeSpan timeout,
            CancellationToken cancellationToken
        )
        {
            var channel = channelField.GetValue(context)
                ?? throw new EngineException(
                    EngineErrorCodes.UnsupportedCapability,
                    "this Playwright version cannot register selector engines in the CDP context; locators and secure-field masks need them",
                    retryable: false
                );
            var parameters = register.GetParameters();
            var settings = Activator.CreateInstance(parameters[0].ParameterType)!;
            var selectorEngineProperty = settings.GetType().GetProperty("SelectorEngine")!;
            var engine = Activator.CreateInstance(selectorEngineProperty.PropertyType)!;
            engine.GetType().GetProperty("Name")!.SetValue(engine, name);
            engine.GetType().GetProperty("Source")!.SetValue(engine, source);
            engine.GetType().GetProperty("ContentScript")!.SetValue(engine, contentScript);
            selectorEngineProperty.SetValue(settings, engine);

            var options = Activator.CreateInstance(parameters[1].ParameterType)!;
            options.GetType().GetProperty("Timeout")!.SetValue(options, timeout.TotalMilliseconds);
            options
                .GetType()
                .GetProperty("Signal")
                ?.SetValue(options, cancellationToken.CanBeCanceled ? cancellationToken : null);

            try
            {
                return register.Invoke(channel, [settings, options]) as Task
                    ?? throw new EngineException(
                        EngineErrorCodes.UnsupportedCapability,
                        "this Playwright version cannot register selector engines in the CDP context; locators and secure-field masks need them",
                        retryable: false
                    );
            }
            catch (TargetInvocationException ex) when (ex.InnerException is not null)
            {
                ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
                throw;
            }
        }
    }
}
