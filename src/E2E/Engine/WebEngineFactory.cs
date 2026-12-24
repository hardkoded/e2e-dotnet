// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Internal;

namespace E2E.Engine;

/// <summary>
/// The web engine for e2e: a handle factory built by <see cref="EngineManifest.DefineEngine"/>, its hooks
/// delegating to the attempt's session of a <see cref="WebEngineAdapter"/>. Each attempt's start boots the
/// adapter's browser, and its hooks answer from that session until the attempt's end. The adapter stays
/// the engine for the IEngine-typed harness paths (Launch, session-level contract fakes).
/// </summary>
public static class WebEngine
{
    /// <summary>The engine's name and platform label. Upstream's <c>name</c> and <c>platform</c>.</summary>
    public const string Name = "web";

    /// <summary>The version of the engine, as the adapter records it.</summary>
    public const string EngineVersion = WebEngineAdapter.EngineVersion;

    /// <summary>
    /// Creates one web engine. The handle serves one attempt at a time: <c>StartAttempt</c> opens the
    /// attempt's session over a <see cref="WebEngineAdapter"/>, and its hooks answer from that session until
    /// <c>EndAttempt</c> ends it.
    /// </summary>
    /// <param name="options">The engine's options.</param>
    public static EngineHandle Create(WebEngineOptions? options = null)
    {
        var adapter = options is null ? new WebEngineAdapter() : new WebEngineAdapter(options);
        var gate = new object();
        IEngineSession? session = null;
        var busy = false;
        var refused = 0;

        IEngineSession Require()
        {
            lock (gate)
            {
                return session ?? throw new EngineException("ENGINE_FAILURE", "the engine has no attempt started.");
            }
        }

        return EngineManifest.DefineEngine(
            new EngineSpec
            {
                Name = Name,
                Version = EngineVersion,
                Platform = Name,
                AppIdentity = (app, projectRoot) =>
                    WebEngineAdapter.AppIdentityOf(app.Url, app.Service, projectRoot) ?? Name,
                Validate = (app, options) => ((IEngine)adapter).Validate(app, options),
                StartAttempt = async context =>
                {
                    ArgumentNullException.ThrowIfNull(context);
                    context.Signal.ThrowIfCancellationRequested();
                    lock (gate)
                    {
                        if (busy)
                        {
                            refused++;
                            throw new EngineException(
                                "ENGINE_FAILURE",
                                "the previous attempt of this engine has not ended; it cannot start another."
                            );
                        }

                        busy = true;
                    }

                    var started = await adapter
                        .StartAsync(WebEngineStartOptions(context), context.Signal)
                        .ConfigureAwait(false);
                    lock (gate)
                    {
                        session = started;
                    }
                },
                EndAttempt = async context =>
                {
                    ArgumentNullException.ThrowIfNull(context);
                    lock (gate)
                    {
                        // The end of a start this handle refused: the attempt that holds the handle is not this one's to close.
                        if (refused > 0)
                        {
                            refused--;
                            return;
                        }
                    }

                    IEngineSession? ending;
                    lock (gate)
                    {
                        ending = session;
                        session = null;
                    }

                    try
                    {
                        if (ending is not null)
                        {
                            await ending.DisposeAsync().ConfigureAwait(false);
                        }
                    }
                    finally
                    {
                        lock (gate)
                        {
                            busy = false;
                        }
                    }
                },
                Observe = async (context, _) =>
                    EngineHandleAdapter.ToSnapshot(
                        await Require().ObserveAsync(context.Signal).ConfigureAwait(false),
                        node => node.Ref.Id
                    ),
                Locate = (expression, context) =>
                    Require().LocateAsync(expression, context.Timeout ?? Time.Unbounded, context.Signal),
                Perform = (nodeRef, action, context) =>
                {
                    // The screen root is no node of the observation: a swipe of the viewport reaches the session as it is.
                    if (nodeRef.Id == EngineHandleAdapter.RootId)
                    {
                        return action switch
                        {
                            LocatorAction.Swipe swipe => Require().SwipeAsync(swipe, context.Signal),
                            LocatorAction.ScrollTo => Task.FromException(
                                new EngineException(
                                    "UNSUPPORTED_CAPABILITY",
                                    "scrollTo is not supported by this engine."
                                )
                            ),
                            _ => throw new EngineException(
                                "NODE_STALE",
                                "the screen root takes only a swipe or a scrollTo."
                            ),
                        };
                    }

                    return Require().PerformAsync(new SemanticNode(nodeRef), action, context, context.Signal);
                },
                Actions = WebEngineAdapter.WebActionKinds.ToArray(),
                TapModifiers = true,
                PerformAt = (point, action, context) =>
                    Require().PerformAtAsync(point, action, context, context.Signal),
                PointerActions = EngineActionKinds.Pointer,
                ViewportIntersection = (nodeRef, context) =>
                    Require().ViewportIntersectionAsync(new SemanticNode(nodeRef), context, context.Signal),
                Keyboard = new EngineKeyboardSpec
                {
                    Type = (text, replace, context) => Require().TypeTextAsync(text, replace, context, context.Signal),
                    Press = (key, context) => Require().PressAsync(key, context, context.Signal),
                },
                Session = new EngineSessionSpec
                {
                    Open = (url, context) => Require().OpenAsync(url, context, context.Signal),
                    Back = context => Require().BackAsync(context, context.Signal),
                    Resize = (size, context) =>
                        Require()
                            .ResizeAsync(new TraceViewport((int)size.Width, (int)size.Height), context, context.Signal),
                    SwitchTab = (index, context) => Require().SwitchTabAsync(index, context, context.Signal),
                    CloseTab = (index, context) => Require().CloseTabAsync(index, context, context.Signal),
                    Restart = context => Require().RestartAsync(context, context.Signal),
                    Reset = context => Require().ClearStateAsync(context, context.Signal),
                    Close = context => Require().CloseAppAsync(context, context.Signal),
                },
                Artifacts = new EngineArtifactsSpec
                {
                    Screenshot = async (options, context) =>
                    {
                        var blob = await Require()
                            .ScreenshotBlobAsync(options, context, context.Signal)
                            .ConfigureAwait(false);
                        return blob
                            ?? throw new EngineException(
                                EngineErrorCodes.EngineFailure,
                                "the web engine returned no screenshot"
                            );
                    },
                    StartVideo = context => Require().StartVideoAsync(context.Signal),
                    StopVideo = context => Require().StopVideoAsync(context.Signal),
                },
                State = new EngineStateSpec
                {
                    Capture = async context => await Require().CaptureStateAsync(context.Signal).ConfigureAwait(false),
                    Restore = async (state, context) =>
                        await Require().RestoreStateAsync(state, context, context.Signal).ConfigureAwait(false),
                },
            }
        );
    }

    /// <summary>Builds the start options of an attempt from its context.</summary>
    private static EngineStartOptions WebEngineStartOptions(EngineAttemptContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return new EngineStartOptions
        {
            AttemptId = context.AttemptId,
            ArtifactsDir = context.ArtifactsDir,
            ResolveSecret = context.ResolveSecret,
            AppLog = context.AppLog,
            Navigation = context.Navigation,
            Environment = context.Environment,
            Download = context.Download,
            OnEvent = context.OnEvent,
            Screen = context.Screen is { } screen
                ? observation => screen(EngineHandleAdapter.ToSnapshot(observation, node => node.Ref.Id))
                : null,
        };
    }
}
