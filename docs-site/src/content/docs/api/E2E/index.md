---
title: "E2E"
description: "The core. Agent, Screen, Expect, the engines, model clients, config, and the replay cache."
editUrl: false
sidebar:
  label: "E2E"
---

[API reference](/api/)

The core. Agent, Screen, Expect, the engines, model clients, config, and the replay cache.

## Classes

| Type | Summary |
| --- | --- |
| [ActionEvent](/api/E2E/ActionEvent/) | One completed action of an agent.act step, as OnAction receives it. Upstream types it as a union keyed by action; here the base event is a record and TapAtActionEvent, HoverAtActionEvent, and DragAtActionEvent carry the details of their action. Match on the type, or on ActionName, to read them. |
| [ActionOptions](/api/E2E/ActionOptions/) | Options for one locator action. |
| [ActOptions](/api/E2E/ActOptions/) | Values passed into one ActAsync goal. Put fresh data in Unique(string). |
| [ActResult](/api/E2E/ActResult/) |  |
| [Agent](/api/E2E/Agent/) | One goal (ActAsync) or a check against the current screen. |
| [AgentAttribute](/api/E2E/AgentAttribute/) | Pins the agent that the calls of a test, or of every test in a class, use when they name none. Upstream's agent option of test and describe. The closest pin wins: a call's Agent, then the method, then the class, then an enclosing or base class, then the E2E_AGENT environment variable. Base and enclosing classes count although the attribute is not inherited: TestAgentOptions reads each layer itself. An unknown name fails the test with INVALID_ARGUMENT. |
| [AgentConfig](/api/E2E/AgentConfig/) | One entry of agents. Upstream model and judge are AI SDK instances; here they are model ids for Provider, which share BaseUrl and ApiKeyEnv. Each entry starts from the defaults; none inherits another's values. |
| [AgentContextAttribute](/api/E2E/AgentContextAttribute/) | Appends facts only this test knows to the context of every agent, after the agent's own context. Upstream's agentContext option of test and describe. Layers join outer to inner, one per line. Keep instructions out of it: it reaches the judges too. |
| [AgentException](/api/E2E/AgentException/) | An agent step failed, was blocked, or could not talk to its model. |
| [AgentOptions](/api/E2E/AgentOptions/) | One named agent, as upstream agents.&lt;name&gt;. Each entry starts from the built-in defaults; no agent inherits another's values. A call picks one with its Agent option. |
| [AgentTool](/api/E2E/AgentTool/) | A project tool the agent offers to the model beside its own: upstream's defineTool. It declares whether it changes the application and which platforms it is offered on; the agent owns dispatch and accounting. The tool's name is its key in Tools. |
| [AgentToolContext](/api/E2E/AgentToolContext/) | What a project tool reaches of the step it runs in (upstream's ToolContext): a look at the screen and a screenshot kept as evidence of the step. A tool that changes the app may not look: it observes in a separate call. |
| [AgentToolModelOutput](/api/E2E/AgentToolModelOutput/) | What a project tool's toModelOutput hands the model (upstream's ModelOutput): text, JSON, or a list of text and media parts. Each of text and JSON can be marked an error. The first inline image of a content output goes to the model beside the text; any other media is shown as a placeholder. |
| [AgentToolModelOutput.Content](/api/E2E/AgentToolModelOutput.Content/) | Text and media parts (upstream's content). |
| [AgentToolModelOutput.Json](/api/E2E/AgentToolModelOutput.Json/) | A value the model reads as JSON, or an error's value when IsError is set (upstream's json and error-json). |
| [AgentToolModelOutput.Text](/api/E2E/AgentToolModelOutput.Text/) | Text, or an error's text when IsError is set (upstream's text and error-text). |
| [AgentToolOutputPart](/api/E2E/AgentToolOutputPart/) | One part of an AgentToolModelOutput.Content output. |
| [AgentToolOutputPart.Media](/api/E2E/AgentToolOutputPart.Media/) | Media as base64 data, such as a PNG. |
| [AgentToolOutputPart.Text](/api/E2E/AgentToolOutputPart.Text/) | Text. |
| [AgentTools](/api/E2E/AgentTools/) | The built-in agent's tool vocabulary (upstream's agent/primitives.ts). CreateGrammarTools and CreateVerdictTool are public, for a tool loop or an executor that keeps the built-in actions and verdicts. |
| [AnthropicModel](/api/E2E/AnthropicModel/) | Anthropic Messages API client. The system prompt and the newest message carry cache breakpoints, as upstream marks them, so each turn of a tool loop reads the previous turn's prefix from the cache. |
| [AnthropicModelOptions](/api/E2E/AnthropicModelOptions/) |  |
| [APIRequestError](/api/E2E/APIRequestError/) | A request that failed after validation, including a failed integrity check (upstream's APIRequestError). Its Code is ACTION_FAILED. Invalid options and expired test or hook budgets keep their own error codes. When the caller's signal aborts the call, InnerException holds the reason a CancellationSignal carries, left out of e2e reports and failure messages; logging the exception itself can still show it through its inner exception. |
| [APIRequestFetchOptions](/api/E2E/APIRequestFetchOptions/) | FetchAsync options: the method beside the rest (upstream's APIRequestFetchOptions). |
| [APIRequestOptions](/api/E2E/APIRequestOptions/) | What one APIRequest call sends beside its URL (upstream's APIRequestOptions, core/types.ts). |
| [App](/api/E2E/App/) | Opens and resets the app under test. A relative URL is resolved against BaseUrl; no URL opens the base URL. |
| [AppConfig](/api/E2E/AppConfig/) |  |
| [AppError](/api/E2E/AppError/) | One error nothing in the app caught, secrets redacted (upstream's AppError). |
| [AppOpenOptions](/api/E2E/AppOpenOptions/) | What OpenAsync opens the app with (upstream's AppOpenOptions). |
| [AppScreenshotOptions](/api/E2E/AppScreenshotOptions/) | The part of the screen Screen.ScreenshotAsync takes. Upstream's AppScreenshotOptions. |
| [AssertOptions](/api/E2E/AssertOptions/) | agent.assert: one judgment and one repair round within Timeout, or opt-in bounded viewport exploration (Explore). |
| [AsymmetricMatcher](/api/E2E/AsymmetricMatcher/) | A stand-in for a value inside ToEqual, ToMatchObject, ToContain, and ToHaveProperty: Any(Type) in place of a number, ObjectContaining(object) in place of a record. The structural matchers ask it whether a value matches instead of comparing. |
| [AwsCredentials](/api/E2E/AwsCredentials/) | AWS access key credentials for Signature Version 4. |
| [BedrockModel](/api/E2E/BedrockModel/) | Amazon Bedrock Converse API client. It signs with AWS Signature Version 4 from the standard AWS environment variables or, with none set, from the AWS credential chain (shared profile, SSO, container and instance roles), as the AI SDK's amazon-bedrock provider does, or sends a Bedrock API key (AWS_BEARER_TOKEN_BEDROCK) as a bearer token when one is set. |
| [BedrockModelOptions](/api/E2E/BedrockModelOptions/) |  |
| [BeforeActionEvent](/api/E2E/BeforeActionEvent/) | One action of an agent.act step about to run, as OnBeforeAction receives it. |
| [BrowserClock](/api/E2E/BrowserClock/) | Controls time in the pages of the attempt, as Playwright's page.clock does: Date, performance, timers, requestAnimationFrame, and requestIdleCallback in every tab and frame, the ones the app opens included, from the call on. A navigation keeps the clock; nothing outside the page (the test's own timeouts, the harness's waits) follows it. |
| [BrowserExpect](/api/E2E/BrowserExpect/) | Polling assertions for the Browser: its URL and its title. Like the locator matchers, a passing one verifies the previous agent.act. A read is bounded by the matcher's own deadline, so a page that stops answering ends the assertion at its timeout. |
| [BrowserKeyboard](/api/E2E/BrowserKeyboard/) | Keyboard input for whatever holds focus in the active tab, by Playwright's key names: Enter, Digit5, ControlOrMeta+KeyA. An unknown key or modifier throws INVALID_ARGUMENT, without the key in the message. A call the page does not answer within the action timeout fails with ACTION_MAY_HAVE_COMMITTED: the input may have reached the page. |
| [BrowserLocatorOptions](/api/E2E/BrowserLocatorOptions/) | Options of Locator. Upstream's { within } options of browser.locator. |
| [BrowserMouse](/api/E2E/BrowserMouse/) | Pointer input for the active tab, in CSS pixels. A call the page does not answer within the action timeout fails with ACTION_MAY_HAVE_COMMITTED: the input may have reached the page. |
| [BuiltInAgentOptions](/api/E2E/BuiltInAgentOptions/) | What the built-in agent is built from: an agents entry's system and its tools (upstream's BuiltInAgentOptions). |
| [CacheConfig](/api/E2E/CacheConfig/) |  |
| [CacheEntry](/api/E2E/CacheEntry/) | A recording of one verified act. Its file name is the hash of a trace cache key (TraceCacheKeyHash): the cache schema, the replay policy version, the project, the test, the target, the engine's name and contract version, the app's identity, the instruction's and params' digests, the agent's name, a digest of the agent's redacted context, and which repeat of that same call in the attempt it is. The model id and the engine's package version are not part of the key. |
| [CacheInfo](/api/E2E/CacheInfo/) | How the trace cache participated in one act (upstream's StepCacheInfo). self-finalized: the full trace replayed with zero model calls. agent-concluded: a replayed prefix handed the step to the executor. missed: the executor ran the step from the top, or under cache.strict the step failed without reaching the executor (ReplayedActions says how far a replay got). |
| [CacheLookup](/api/E2E/CacheLookup/) | What one Read(string) found (upstream's CacheReadResult). |
| [CancellationSignal](/api/E2E/CancellationSignal/) | .NET-only: a token source that carries a cancel reason, standing in for upstream's AbortController and AbortSignal.reason. A CancellationToken carries no reason of its own. Cancel through this signal and pass Token to a call: when an e2e request aborts with an APIRequestError, its InnerException holds the reason by identity, and e2e's failure messages and reports leave it out. Keep the signal alive until the calls using it finish: dispose it after they settle, and note that logging the raw exception can still show the reason through InnerException. |
| [ClickOptions](/api/E2E/ClickOptions/) | Options for TapAsync, DoubleTapAsync, and SecondaryTapAsync. Upstream's ClickOptions. |
| [ConfigurationException](/api/E2E/ConfigurationException/) | e2e.config.json is invalid. The code is INVALID_CONFIG. |
| [Context](/api/E2E/Context/) | One isolated client of the app: a browser context, an app process, a device. Its App, Screen, and Agent are the built-in ones, which a test's own App, Screen, and Agent are too. Upstream's Context (types.ts), the context fixture (run/context.ts). |
| [ContextInit](/api/E2E/ContextInit/) | What the harness made for one context, handed to an engine's ContextFactory to build the context a test reads. .NET-only: upstream's engine adds members to the core context with extend. |
| [ContextOptions](/api/E2E/ContextOptions/) | What CreateAsync(ContextOptions) takes. Upstream's ContextOptions (types.ts). |
| [ContextStorage](/api/E2E/ContextStorage/) | A context's persisted storage, as one opaque Blob a context of the same engine and app restores. Upstream's ContextStorage (types/context.ts), carried by every context. |
| [Credentials](/api/E2E/Credentials/) | The accounts of the config's credentials (upstream's credentials, secrets.ts): E2E_USER_{NAME}_USERNAME and E2E_USER_{NAME}_PASSWORD replace the config's values. While a session runs, only a configured name resolves. |
| [CustomLocatorValue](/api/E2E/CustomLocatorValue/) | The payload of a custom locator node (upstream's CustomLocatorExpression.value, a JsonValue): JSON that core never reads. .NET-only wrapper: a JsonNode compares by reference, and a LocatorExpression compares by value, so this compares the JSON it holds. |
| [DefaultAgent](/api/E2E/DefaultAgent/) | Upstream's createBuiltInAgent (agent/default-agent.ts): the tool loop with the built-in rules, tools, and opening prompt. |
| [Define](/api/E2E/Define/) | Config file helpers (upstream's config/define.ts). |
| [DragAtActionEvent](/api/E2E/DragAtActionEvent/) | A dragAt the step dispatched. Mobile engines have no dragAt. |
| [E2EConfig](/api/E2E/E2EConfig/) | The resolved e2e.config.json. The JSON shape follows upstream e2e.config.ts: targets[].app.url, named agents, top-level timeouts in milliseconds, retries, cache, secrets, and reporters (type names, .NET-only). Unknown keys fail with INVALID_CONFIG. E2ETest finds and applies this file; a fixture can still override each value. There is no default model. |
| [E2EDefaults](/api/E2E/E2EDefaults/) | The upstream defaults, in one place. E2EConfig, E2ESessionOptions, and the NUnit fixture all start from these values. |
| [E2EException](/api/E2E/E2EException/) | Base exception for the agent and engines. Code is stable. |
| [E2EFixture](/api/E2E/E2EFixture/) | The part of a test base class that every test framework shares. It holds the settings and starts one E2ESession per test. A framework adapter, such as E2E.NUnit.E2ETest, calls StartSessionAsync before the test body and commits the session from the framework's result after it. &lt;p&gt; Settings come from Config, the nearest e2e.config.json above the test assembly or the working directory. Override a property to change one value for a fixture. &lt;/p&gt; |
| [E2EHost](/api/E2E/E2EHost/) | The worker-scoped owner of preparation, app processes, and engine initialization, that opens one isolated session at a time. Upstream's E2EHost (run/open-session.ts). Open one with OpenAsync. |
| [E2EHost&lt;TFixtures&gt;](/api/E2E/E2EHost-1/) | A host on an engine that contributes fixtures: its sessions are E2ESession&lt;T&gt;. Upstream's E2EHost&lt;Fixtures&gt; (run/open-session.ts), which openHost returns for an engine handle that declares fixtures. |
| [E2ESession](/api/E2E/E2ESession/) | One test attempt: an engine session, the fixtures, and the replay cache. Call Complete after the test body. Disposing without Complete records the attempt as failed. |
| [E2ESession&lt;TFixtures&gt;](/api/E2E/E2ESession-1/) | A hosted session on an engine that contributes fixtures: Fixtures holds them, such as Gadget on a test engine or Device on a mobile one. Upstream's E2ESession&lt;Fixtures&gt; (run/open-session.ts), whose fixtures are the test fixtures intersected with the engine's; C# has no intersection, so the engine's fixtures are one member and Session is the session itself. |
| [E2ESessionAttribute](/api/E2E/E2ESessionAttribute/) | Starts a test, or every test of a class, from a session a setup test saved. Upstream's session option of test and describe. The session restores before the test body runs; a restore leaves no page open, so the test opens one first. The setup test runs before the test: when the session is not saved yet, the test runs the one setup test of its assembly that declares it (SetupDependencies); a session no setup produced fails the test with SESSION_UNAVAILABLE, and an engine that cannot restore state with UNSUPPORTED_CAPABILITY. The closest attribute wins: the method, then the class, then a base class. A setup test takes only its own method's session. .NET-only name, as the port has no test() options object. |
| [E2ESessionOptions](/api/E2E/E2ESessionOptions/) | How to open one E2ESession. Retries set Attempt above 1 so the cache records but does not replay, except under CacheStrict, where every attempt replays. |
| [E2ESessionsAttribute](/api/E2E/E2ESessionsAttribute/) | Lists the saved sessions a test starts more contexts from, with context.create({ session }), beside the one of E2ESessionAttribute. Upstream's sessions option of test and describe. Each name is one a setup test saves; the setup tests run before the test, as they do for E2ESessionAttribute. The closest attribute wins, whole: the method's list replaces the class's, and an empty list on a method names none. A method of a [Serial] class cannot take its own list, which belongs to the group's unit. .NET-only name, as the port has no test() options object. |
| [EngineErrorCodes](/api/E2E/EngineErrorCodes/) | Stable engine error codes, as in the upstream engine contract. |
| [EngineException](/api/E2E/EngineException/) | The engine refused an operation or could not drive the app. |
| [EngineStorageData](/api/E2E/EngineStorageData/) | Persisted storage (upstream's EngineStorageData, engine/index.ts): opaque bytes an engine can save from a session and restore into another. The harness encrypts the bytes at rest; the run's session store binds them to the engine, its version, the platform, and the app. Data is the port's Blob equivalent: a byte array the harness never inspects. ExpiresAt is an ISO-8601 time from which the storage is known to be invalid, when the engine declares one. |
| [ErrorDetails](/api/E2E/ErrorDetails/) | Structured facts of one failure, beside its prose message (upstream's ErrorDetails, internal/errors.ts). An assertion carries what it expected and observed and how many nodes matched. A locator failure carries the locator as written, what it asked for, and how long it waited. A report bounds the text fields. |
| [ExecutorAnswer](/api/E2E/ExecutorAnswer/) | An executor's reply to one ExecutorQuestion, with what its model reported of the call. Upstream's ExecutorAnswer. |
| [ExecutorAttempt](/api/E2E/ExecutorAttempt/) | The attempt a step belongs to: identity and lifecycle. It lets an executor keep state across the ActAsync calls of one test, a running conversation or a plan or notes, without mixing it with the next test's or a retry's. |
| [ExecutorExtension](/api/E2E/ExecutorExtension/) | What Extend(ExecutorExtension) adds to an executor for a run that needs more than the project configured. Upstream's ExecutorExtension. |
| [ExecutorImage](/api/E2E/ExecutorImage/) | One image of an ExecutorQuestion. Upstream's ExecutorImage. |
| [ExecutorModelCall](/api/E2E/ExecutorModelCall/) | Usage detail of one model call an executor made. Every field is optional. |
| [ExecutorNode](/api/E2E/ExecutorNode/) | One node of the redacted semantic tree. Names, text, values, and attribute values are secret-redacted, and a secure node carries no value at all. Id is the node's id in the observation, which an action names it by. |
| [ExecutorObservation](/api/E2E/ExecutorObservation/) | A redacted, size-bounded observation an executor may show its model. |
| [ExecutorObserveOptions](/api/E2E/ExecutorObserveOptions/) | What an executor asks ObserveAsync to include beyond the text. |
| [ExecutorPixels](/api/E2E/ExecutorPixels/) | Masked viewport pixels cleared for model input: the engine's capture, sized for the model, and its proven mask count. |
| [ExecutorQuestion](/api/E2E/ExecutorQuestion/) | One question of the judgment tier (WaitFor, Extract) put to an executor that answers them itself (AnswerAsync). Upstream's ExecutorQuestion. The runner has already captured and redacted the evidence, and it validates the answer and asks again when it is invalid. |
| [ExecutorSecret](/api/E2E/ExecutorSecret/) | A secret declared in a step's params: its stable name and what it is for. Never its value. |
| [ExecutorStep](/api/E2E/ExecutorStep/) | One step handed to an executor. An Act plans and executes a flow. An Assert judges a condition and must not change the app. |
| [ExecutorTabs](/api/E2E/ExecutorTabs/) | The open tabs of a screen (upstream's ExecutorObservation.tabs), numbered from 1 in the order they opened. |
| [ExecutorTarget](/api/E2E/ExecutorTarget/) | A node named by its id from the newest observation (upstream's { id }). The id is the node's id after the # in the text and in Id. An id the screen no longer lists fails the action instead of acting on the wrong node. |
| [ExecutorTargetInfo](/api/E2E/ExecutorTargetInfo/) | The target a step runs on. Tools scope themselves by Platform, and Verbs is the part of the action grammar the engine declared, so an executor offers a model exactly the vocabulary the surface can honor. |
| [Expect](/api/E2E/Expect/) | Polling assertions for a Locator, expect.soft, and expect.poll, and the value matchers of expect(value) (Expect.That(value)). A passing locator assertion verifies the previous agent.act. |
| [Explore](/api/E2E/Explore/) | An exploration: a run whose one test is a goal. The config is loaded as a test run loads it, the exploration body runs as the run's only test, and within that test alone the explorer takes the place of the agent the run uses. The exploration's progress reaches OnProgress, and its record is Explore. |
| [ExploreBounds&lt;T&gt;](/api/E2E/ExploreBounds-1/) | The least, the most, and the default of a bound option. Upstream's inline { min, max, default }. |
| [ExploreBudgets](/api/E2E/ExploreBudgets/) | What an exploration was given to spend: its step cap and its wall clock. |
| [ExploreExecutor](/api/E2E/ExploreExecutor/) | The explorer: the built-in agent with exploration guidance appended to the project's and one tool added to the project's vocabulary, report_finding. Nothing else changes: budgets, loop guards, wind-down, secrets, origin policy, and the transcript are the harness's, and each exploration step runs as one ordinary ActAsync step. |
| [ExploreOptions](/api/E2E/ExploreOptions/) | What ExploreAsync explores, as, and with. |
| [ExploreOutcome](/api/E2E/ExploreOutcome/) | What an exploration ended with. Upstream's ExploreOutcome, which extends the runner's RunOutcome. |
| [ExploreProgress](/api/E2E/ExploreProgress/) | The exploration's progress, one moment at a time: the step in progress, each finding the moment it is reported, and the end. ReportExplore is the record; these are its moments. Upstream carries them as explore run events, which its list reporter renders; the port has no run events, so OnProgress receives them. |
| [ExploreProgress.FindingReported](/api/E2E/ExploreProgress.FindingReported/) | One finding, as recorded; its evidence screenshot, when kept, is the one ArtifactId names. Upstream's finding phase. |
| [ExploreProgress.Finished](/api/E2E/ExploreProgress.Finished/) |  |
| [ExploreProgress.Planning](/api/E2E/ExploreProgress.Planning/) | The planner is deciding the next charter, or (Closing) the assessment that ends the run. |
| [ExploreProgress.Started](/api/E2E/ExploreProgress.Started/) | The exploration begins: its test has started and the app is about to open. |
| [ExploreProgress.StepFinished](/api/E2E/ExploreProgress.StepFinished/) |  |
| [ExploreProgress.StepStarted](/api/E2E/ExploreProgress.StepStarted/) |  |
| [ExtractOptions](/api/E2E/ExtractOptions/) | agent.extract: one extraction and one repair round. The type argument of ExtractAsync&lt;T&gt; is the schema. |
| [FailOnAppErrorAttribute](/api/E2E/FailOnAppErrorAttribute/) | Fails a test when the app threw an error nothing caught while it ran, in place of the config's and target's failOnAppError (upstream's failOnAppError option of test and describe). The innermost one wins, and each member of a [Serial] group keeps its own. With no argument it is on; [FailOnAppError(false)] turns it off for the test or class. |
| [FilePayload](/api/E2E/FilePayload/) | An in-memory file to attach without writing it to disk (upstream's FilePayload). |
| [FileStepCache](/api/E2E/FileStepCache/) | Upstream's FileCacheStore: one editable .replay.yaml file per cache key in a directory, named for its test and the first 16 characters of the key. A recording a person edited is replayed, and never overwritten or evicted. A writer holds a hard-link lock while it replaces a file, so the directory must be on a filesystem that supports hard links. An entry over the byte cap is ignored on read and not written. |
| [FixtureScope](/api/E2E/FixtureScope/) | Upstream's FixtureScope (types/fixtures.ts): how long a fixture lives. |
| [FormDataEntry](/api/E2E/FormDataEntry/) | One entry of the form FormDataAsync(CancellationToken) returns: a text Value, or a File. |
| [FrameScreen](/api/E2E/FrameScreen/) | The screen scope FrameLocator(string) returns. Every Screen query answers from inside the frame, and the web-only escape hatches follow it in: Locator(string) for a CSS or XPath selector on a control with no accessible name, and FrameLocator(string) for a frame nested inside this one. Upstream's FrameScreen. |
| [GoogleModel](/api/E2E/GoogleModel/) | Google Gemini API (Generative Language) client. Tool schemas go as parametersJsonSchema, so the agent's JSON Schemas need no conversion. Thought signatures Gemini attaches to a function call are sent back with it. |
| [GoogleModelOptions](/api/E2E/GoogleModelOptions/) |  |
| [GotoOptions](/api/E2E/GotoOptions/) | Options of GotoAsync. |
| [GrammarToolsOptions](/api/E2E/GrammarToolsOptions/) | What CreateGrammarTools runs a tool body under (upstream's GrammarToolOptions). |
| [Headers](/api/E2E/Headers/) | The response headers of a Response (Fetch's Headers): lower-cased names, several values of one name joined with , , and each set-cookie value kept apart. |
| [HoverAtActionEvent](/api/E2E/HoverAtActionEvent/) | A hoverAt the step dispatched. Mobile engines have no hoverAt. |
| [InfrastructureException](/api/E2E/InfrastructureException/) | A failure of the machine or the environment rather than of the test or the engine's contract: a download that failed, an app nothing answers at. Upstream's InfrastructureError. Reported in the infrastructure category. |
| [Keyboard](/api/E2E/Keyboard/) | Keyboard input to one screen: keys go to whatever holds focus on it, not to a locator's element (a locator has no keyboard; PressAsync and FillAsync send keys to that element). Upstream's Keyboard (screen.keyboard). |
| [Launch](/api/E2E/Launch/) | launch from @e2e-dev/core: drive a browser or a device from plain code, with no test runner, config file, or report. It prepares the engine, starts one worker, and opens the first context on it; CreateAsync(ContextOptions) opens siblings beside it, any number at once, on the same worker. Each context closes alone; the engine ends with the last context to close. Upstream's core/launch.ts. |
| [LaunchApp](/api/E2E/LaunchApp/) | The app a host drives: what app.open() opens on a browser, or launches on a device. Upstream's LaunchApp (core/launch.ts), a pick of the target's app. |
| [LaunchOptions](/api/E2E/LaunchOptions/) | What LaunchAsync is given. Upstream's LaunchOptions (core/launch.ts). |
| [Locator](/api/E2E/Locator/) | A query that resolves against a fresh observation every time it is used. |
| [LocatorExpect](/api/E2E/LocatorExpect/) | Matchers that retry until they pass or the assertion timeout elapses. Each takes an optional timeout that replaces the assertion timeout for that call. |
| [LocatorExpression](/api/E2E/LocatorExpression/) | A locator expression. Query kinds (role, text, label, testid, placeholder, displayValue) search the descendants of Parent when it is set. filter and index narrow Source. union matches either Left or Right, each node once, in document order. custom is the open node an engine defines for what the shared vocabulary has no word for: a platform selector, a query inside a nested document or a WebView. Core passes it to the engine untouched and walks its Source and Parent (upstream's scope) for descriptions and absence checks. |
| [LocatorWaitForOptions](/api/E2E/LocatorWaitForOptions/) | Options for WaitForAsync. |
| [LogEntry](/api/E2E/LogEntry/) | One entry the app wrote to its console, secrets redacted (upstream's LogEntry). |
| [LogLocation](/api/E2E/LogLocation/) | Where in the app's code a console entry came from (upstream's LogLocation, types.ts). |
| [LogStream&lt;T&gt;](/api/E2E/LogStream-1/) | What an attempt kept of the app's console or its errors, oldest first (upstream's LogStream). It keeps 500 errors, 500 console errors and warnings, and 500 other console entries, each dropping its oldest past the cap, so chatter never pushes an error out. Each test, retry, and context starts with none. |
| [LongPressOptions](/api/E2E/LongPressOptions/) | Options for LongPressAsync. |
| [ModelCallUsage](/api/E2E/ModelCallUsage/) |  |
| [ModelImage](/api/E2E/ModelImage/) | An image a model reads: the encoded bytes of a screenshot, already sized for the model. |
| [ModelMessage](/api/E2E/ModelMessage/) |  |
| [ModelProviders](/api/E2E/ModelProviders/) | Ready-made models for the providers upstream's e2e init and docs name, each reading the key from the environment variable the AI SDK reads. Subscription logins are in Subscriptions. |
| [ModelRequest](/api/E2E/ModelRequest/) |  |
| [ModelResponse](/api/E2E/ModelResponse/) |  |
| [ModelResponses](/api/E2E/ModelResponses/) | Builds the tool calls a ScriptedModel (or a test) returns. |
| [ModelTool](/api/E2E/ModelTool/) |  |
| [ModelToolCall](/api/E2E/ModelToolCall/) |  |
| [ModelToolChoice](/api/E2E/ModelToolChoice/) | The AI SDK's ToolChoice: auto lets the model answer in prose or call any offered tool, required makes it call some tool, and a named tool makes it call that one. Each provider sends its own form of it (Anthropic's any, Bedrock's any, OpenAI's required, Gemini's ANY). |
| [ModelWarning](/api/E2E/ModelWarning/) | One of upstream's call warnings (CallWarning): the provider changed the request instead of failing it. A provider that sends auto in place of the forced tool choice it was asked for says so with Type unsupported and Feature toolChoice. |
| [OpenAiCompatibleModel](/api/E2E/OpenAiCompatibleModel/) | Chat-completions client for OpenAI and any server that speaks the same tool-call JSON. Set BaseUrl to a local server such as http://127.0.0.1:11434/v1. The API key is optional for servers that do not check one. ModelProviders has presets for OpenRouter, the Vercel AI Gateway, SpaceXAI, and Ollama. |
| [OpenAiCompatibleModelOptions](/api/E2E/OpenAiCompatibleModelOptions/) |  |
| [OpenAiResponsesModel](/api/E2E/OpenAiResponsesModel/) | OpenAI Responses API client: OpenAI itself, Azure OpenAI (AzureOpenAi), and the subscription backends that only speak Responses. Nothing is stored server side, so each turn carries the whole conversation. A server-sent-event answer is folded back into the completed response. |
| [OpenAiResponsesModelOptions](/api/E2E/OpenAiResponsesModelOptions/) |  |
| [OpenedStep](/api/E2E/OpenedStep/) | A step as opened: title and charter bounded to the report's ceilings, which is what the step runs with. |
| [OpenHostOptions](/api/E2E/OpenHostOptions/) | What OpenAsync is given. Upstream's OpenHostOptions (run/open-session.ts). |
| [OpenSessionOptions](/api/E2E/OpenSessionOptions/) | What OpenSessionAsync is given. Upstream's OpenSessionOptions (run/open-session.ts). |
| [PageResponse](/api/E2E/PageResponse/) | What WaitForResponseAsync returns and its predicate reads: a WebResponse and the request it answers. |
| [PassOptions](/api/E2E/PassOptions/) | How ToPassAsync retries a block. Upstream's PassOptions. |
| [PlatformsAttribute](/api/E2E/PlatformsAttribute/) | Runs a test, or every test in a class, only on targets of these platforms (upstream's platforms option of test and describe). On any other target the test is skipped with the cause platform-unavailable. The closest one wins, and it is refused inside a [Serial] class, as TargetsAttribute is. |
| [PointDragResult](/api/E2E/PointDragResult/) | Upstream's PointDragResult: what one DragAtAsync or SwipeAtAsync did, for the executor to relay to its model. |
| [PointHit](/api/E2E/PointHit/) | Upstream's PointHit: what one HitTestAsync found, for the executor to act on or relay. |
| [PointTapResult](/api/E2E/PointTapResult/) | Upstream's PointTapResult: what one point action (TapAtAsync, HoverAtAsync) did, for the executor to relay to its model. |
| [PollExpectation&lt;T&gt;](/api/E2E/PollExpectation-1/) | Re-reads a value until the chosen matcher holds or the timeout passes. A read that throws is retried, and its error is reported if the poll times out. A matcher that refuses the read value's type counts as not yet. With NUnit, ToMatchAsync from E2E.NUnit takes any NUnit constraint. |
| [PollOptions](/api/E2E/PollOptions/) | How Poll&lt;T&gt; re-reads a value. |
| [PreparedEngine](/api/E2E/PreparedEngine/) | A process-local owner of one engine runtime that independent clients share: LaunchAsync opens each context on it. Nothing starts before the first launch, and the runtime stays open between launches, even after all its contexts close. If it fails to start, dispose of it and prepare another. Upstream's PreparedEngine (core/launch.ts). |
| [PreparedMessages](/api/E2E/PreparedMessages/) | What PrepareMessages hands back: the history for the next turn, and optionally a reason to stop. The executor has evidence the loop guards cannot see that the step is not progressing. A stop leaves the model only complete_step, like a loop guard. |
| [PreparedTurn](/api/E2E/PreparedTurn/) | What PrepareMessages learns about the turn that is about to run. |
| [PrepareOptions](/api/E2E/PrepareOptions/) | Settings shared by every client of a runtime: what Prepare is given once. Upstream's PrepareOptions (core/launch.ts). |
| [PressSequentiallyOptions](/api/E2E/PressSequentiallyOptions/) | Options for PressSequentiallyAsync. |
| [PromisedValueExpectation](/api/E2E/PromisedValueExpectation/) | Every value matcher of ValueExpectation&lt;T&gt;, run on what a Task settles with: Resolves hands the matcher the result, Rejects the exception. Upstream's PromisedValueExpectation, from .resolves and .rejects. Each matcher returns a Task to await. Inside a test the call is tracked like a poll: a phase that returns without awaiting it fails with STEP_NOT_AWAITED, and the matcher is cancelled with the phase. |
| [ProviderKeys](/api/E2E/ProviderKeys/) | What an executor does about the keys its agent signs in with. The run redacts the provider keys it finds in the environment on its own; these are for an executor that knows of others, or that cuts or keeps text before the run sees it. Upstream's agent/provider-keys.ts. |
| [RecordedAction](/api/E2E/RecordedAction/) |  |
| [RecordedPointEnd](/api/E2E/RecordedPointEnd/) | Upstream's TracePointEnd: a recorded point and, when a listed node with a durable descriptor contained it, its place inside that node's box. |
| [RecordedPointPlace](/api/E2E/RecordedPointPlace/) | Upstream's within of a TracePointEnd: the node a bare point sat in, and the point's place inside its box. Upstream types it inline ({ target, fx, fy }); C# has no inline object type, so it is a class (.NET-only name). The property that holds it is Under, because Within already names a container key here. |
| [RecordedTarget](/api/E2E/RecordedTarget/) |  |
| [RecordedVideo](/api/E2E/RecordedVideo/) | One video StopRecordingAsync(CancellationToken) returns: a file, or a link to a recording a hosted service keeps (upstream's RecordedVideo). |
| [RecordedVideoFile](/api/E2E/RecordedVideoFile/) | A video file under the attempt's recordings/ directory (upstream's RecordedVideoFile). |
| [RecordedVideoLink](/api/E2E/RecordedVideoLink/) | A recording a hosted browser or device service keeps, by URL (upstream's RecordedVideoLink). |
| [RecordingOptions](/api/E2E/RecordingOptions/) | How StartRecordingAsync names its file (upstream's RecordingOptions). |
| [ReplayCheck](/api/E2E/ReplayCheck/) | One condition a cached step must meet on the final screen before its replay passes. It finds its element by exactly one of TestId, Role or Text. Upstream's ReplayCheck (cache/checks.ts). |
| [ReplayedPrefix](/api/E2E/ReplayedPrefix/) | Upstream's ReplayedPrefix: the mid-step hand-off from a diverged cache replay. The replayed actions already ran against the live app under the same budgets and recording as the executor's own. The executor continues the step from the current state and does not redo them. |
| [ReportExplore](/api/E2E/ReportExplore/) | What an exploration was asked, did, and found: upstream's run.explore block of the report. |
| [ReportExploreChange](/api/E2E/ReportExploreChange/) | The change since --changed-since an exploration planned from, by counts. |
| [ReportExploreFinding](/api/E2E/ReportExploreFinding/) | One finding Explore recorded through its report_finding tool. |
| [ReportExploreStep](/api/E2E/ReportExploreStep/) | One exploration step: a charter the agent planned and then executed as an ActAsync step. |
| [RequestTracker](/api/E2E/RequestTracker/) | A live request log returned by context.TrackRequestsAsync. Disposing it (await using) stops tracking. Upstream's RequestTracker and createRequestTracker (web/src/request-tracker.ts). |
| [ResolvedCredential](/api/E2E/ResolvedCredential/) | One config.credentials entry, resolved (upstream's ResolvedCredential, config/resolve.ts): an account whose password is the secret {name}.password. |
| [ResolvedRecording](/api/E2E/ResolvedRecording/) | One effective mode and where it came from. Upstream ResolvedRecording. |
| [Response](/api/E2E/Response/) | What a request call returns once the response headers arrive (the Fetch Response upstream returns); with Integrity set, the whole body is read from a clone and checked before the call returns. The returned response's body is not read yet: read it once, with TextAsync(CancellationToken), JsonAsync&lt;T&gt;, BytesAsync(CancellationToken), FormDataAsync(CancellationToken), BlobAsync(CancellationToken), or in chunks from Body, or Clone() the response first. Reads fail with OperationCanceledException when the call's signal aborts or the attempt ends while the body is still unfinished; a body that finished is not failed by a later abort, and another branch can still read its buffered bytes. When the signal is a CancellationSignal with a reason, that reason is the exception's InnerException (upstream's AbortError cause). |
| [RoleOptions](/api/E2E/RoleOptions/) | Role query options. A null state is not checked. |
| [RouteMatcher](/api/E2E/RouteMatcher/) | A URL pattern narrowed to one HTTP method, for RouteAsync, UnrouteAsync and WaitForResponseAsync and WaitForRequestAsync. Set Method and exactly one of Url and UrlRegex; a missing or invalid part fails with INVALID_ARGUMENT. |
| [RouteOptions](/api/E2E/RouteOptions/) | Options for RouteAsync. |
| [Screen](/api/E2E/Screen/) | Semantic queries against the current screen. An action or a single-node assertion fails when the query matches more than one node. Narrow it with Filter(TextMatch), First(), Last(), or Nth(int). |
| [ScreenExpect](/api/E2E/ScreenExpect/) | Matchers on the whole screen: ToHaveScreenshotAsync. |
| [ScreenMatcher](/api/E2E/ScreenMatcher/) | Picks screens by what a user sees of them. Upstream's ScreenMatcher. |
| [ScreenPoint](/api/E2E/ScreenPoint/) | Upstream's ScreenPoint: a viewport point in pixels, percentages, or both, new ScreenPoint("50%", 120). A Point converts to one. |
| [ScreenScreenshotOptions](/api/E2E/ScreenScreenshotOptions/) | Options of Expect.That(screen).ToHaveScreenshotAsync: those of a locator's (ScreenshotOptions, which converts to this type), and the part of the screen Screen.ScreenshotAsync takes. Upstream's ScreenScreenshotOptions. |
| [ScreenshotClip](/api/E2E/ScreenshotClip/) | A rectangle of a screenshot, in CSS pixels from its top-left corner: the part Clip keeps, or one of MaskRegions. Upstream's ScreenshotClip. |
| [ScreenshotOptions](/api/E2E/ScreenshotOptions/) | Options of ToHaveScreenshotAsync. |
| [ScriptedModel](/api/E2E/ScriptedModel/) | Returns whatever the callback decides for each request. Records every request. A callback that serves both the act loop and the judge may answer a judgment (a request with a Schema) with Done: passed reads as holds, a failed without the code ASSERTION_INCONCLUSIVE as fails, and a blocked or inconclusive one as inconclusive. Judgment answers it directly. A tool call that names its node by role and name (or testId) reaches the agent as a target id, the one the screens in the request list for it. |
| [ScrollUntilVisibleOptions](/api/E2E/ScrollUntilVisibleOptions/) | Options for Screen.ScrollUntilVisibleAsync and Locator.ScrollUntilVisibleAsync. Upstream's ScrollUntilVisibleOptions. |
| [Secret](/api/E2E/Secret/) | A value the model must not see. Prompts, transcripts, reports, and the names and test ids an act records in its replay cache entry receive &lt;secret:name&gt;. The agent fills the real value itself. |
| [Secrets](/api/E2E/Secrets/) | The secrets declared in e2e.config.json. Each value comes from E2E_SECRET_{NAME} when it is set, else from the config. The name is uppercased and every character other than A-Z and 0-9 becomes an underscore. |
| [SelectOption](/api/E2E/SelectOption/) | One option of a select-like control, named by exactly one of its Label, its Value, or its Index. Upstream's SelectOption object forms { label }, { value }, and { index }; the plain string form is SelectOptionAsync. A select takes one option per call. |
| [ServerContext](/api/E2E/ServerContext/) | What a server's args or env function receives (upstream's ServerContext, types/services.ts). |
| [ServerOptions](/api/E2E/ServerOptions/) | Options of Server(ServerOptions) (upstream's ServerOptions, types/services.ts): a process the runner spawns, never through a shell, and the URL it polls until the process is ready. Without Port, ArgsFunction or EnvFunction has to pass the picked port to the process. |
| [ServerValue](/api/E2E/ServerValue/) | The value a Server(ServerOptions) service yields (upstream's ServerValue, types/services.ts). |
| [Service](/api/E2E/Service/) | A dependency of the app under test (like an email API, an OAuth provider, or a database) started before the tests and stopped at the end of the run (upstream's Service, types/services.ts). One instance is shared across the run. Build one with DefineService&lt;T&gt;. |
| [ServiceStartContext](/api/E2E/ServiceStartContext/) | Context passed to a service's Start function (upstream's ServiceStartContext, types/services.ts). |
| [ServiceValues](/api/E2E/ServiceValues/) | The values the configured services yielded, keyed by name (upstream's ServiceValues, types/services.ts): what the services fixture holds and what a server() function receives. A service the config sets to nothing has no entry. |
| [SessionEvent](/api/E2E/SessionEvent/) | What happened outside operations, on a host or any session of it, as OnEvent hears it. Upstream's SessionEvent (engine/session.ts), the engine events other than a download or a snapshot: SessionEvent.Notice, SessionEvent.Console, SessionEvent.PageError, SessionEvent.Network, SessionEvent.System, SessionEvent.Navigation, and SessionEvent.Failure. |
| [SessionEvent.Console](/api/E2E/SessionEvent.Console/) | A line of the app's console. Upstream's { type: 'console', level, text, location?, screenId?, firstScreen?, traceOnly? }. |
| [SessionEvent.Failure](/api/E2E/SessionEvent.Failure/) | A failure on a path no call awaited, such as a throwing route handler. The error can fail a call already in progress. Otherwise, the next call into that context fails before it reaches the engine. If the error is still pending at CloseAsync(), closing fails. Upstream's { type: 'error', error }. |
| [SessionEvent.Navigation](/api/E2E/SessionEvent.Navigation/) | Where the app went on its own, as one line: navigated to /login. Upstream's { type: 'navigation', line }. |
| [SessionEvent.Network](/api/E2E/SessionEvent.Network/) | A request that failed, or was answered with an error status. Upstream's { type: 'network', method, url, status?, error? }. |
| [SessionEvent.Notice](/api/E2E/SessionEvent.Notice/) | Progress such as provisioning, downloads, and device leases. Upstream's { type: 'notice', message }. |
| [SessionEvent.PageError](/api/E2E/SessionEvent.PageError/) | An error nothing in the app caught. Upstream's { type: 'pageError', text, error?, screenId?, firstScreen?, traceOnly? }. |
| [SessionEvent.System](/api/E2E/SessionEvent.System/) | The system the app runs on: a crash, an OS log. Upstream's { type: 'system', level, text }. |
| [SkipException](/api/E2E/SkipException/) | Thrown by Skip when a test stops early and is reported skipped. |
| [SoftBrowserExpect](/api/E2E/SoftBrowserExpect/) | The browser matchers of BrowserExpect, but an ASSERTION_FAILED or LOCATOR_AMBIGUOUS is kept on the session instead of thrown, as SoftLocatorExpect does. |
| [SoftLocatorExpect](/api/E2E/SoftLocatorExpect/) | The locator matchers of LocatorExpect, but an ASSERTION_FAILED or LOCATOR_AMBIGUOUS is kept on the session instead of thrown, and the test body runs on. Any other error, such as INVALID_ARGUMENT, still throws. |
| [SoftScreenExpect](/api/E2E/SoftScreenExpect/) | The screen matchers of ScreenExpect, but an ASSERTION_FAILED or LOCATOR_AMBIGUOUS is kept on the session instead of thrown, as SoftLocatorExpect does. |
| [SoftValueExpectation&lt;T&gt;](/api/E2E/SoftValueExpectation-1/) | The value matchers of ValueExpectation&lt;T&gt;, but an ASSERTION_FAILED is kept on the session instead of thrown, and the test body runs on. Any other error, such as INVALID_ARGUMENT, still throws. |
| [StandardSchemaV1Issue](/api/E2E/StandardSchemaV1Issue/) | Upstream's StandardSchemaV1.Issue: one problem with a value, and the path to it. .NET has no Standard Schema, so a schema is any StandardSchemaV1&lt;T&gt;. |
| [StandardSchemaV1Result&lt;TOutput&gt;](/api/E2E/StandardSchemaV1Result-1/) | Upstream's StandardSchemaV1.Result: the output when the value matches, or the issues when it does not. Issues is null on a match. |
| [StepExecutorContext](/api/E2E/StepExecutorContext/) | What an executor receives for one step (upstream's StepExecutorContext). The runtime builds it. A test of an executor can build its own and override the members it reads: each one that does work throws until it is overridden. |
| [StepExecutors](/api/E2E/StepExecutors/) | Upstream's RUNTIME_CODES, BLOCKABLE_CODES and isRuntimeHardStop (agent/executor.ts). |
| [StepTurn](/api/E2E/StepTurn/) | One model turn of an agent step: the tool calls the model made and what came back, each bounded (upstream's StepTurn). |
| [StoredArtifact](/api/E2E/StoredArtifact/) | One artifact handed to PutAsync (upstream's StoredArtifact): the file, its digest, and the identity the report files it under. Path is the report-relative path the record carries, stable across runs of the same test, so a host may use it as its own key. |
| [StoredArtifactLink](/api/E2E/StoredArtifactLink/) | One provider-hosted recording, handed to PutLinkAsync once the attempt stopped it (upstream's StoredArtifactLink). |
| [SwipeAtActionEvent](/api/E2E/SwipeAtActionEvent/) | A swipeAt the step dispatched. Only engines with the swipeTo pointer kind have swipeAt. |
| [SwipeOptions](/api/E2E/SwipeOptions/) | Options for SwipeAsync and SwipeAsync. Upstream's SwipeOptions. |
| [SwipePathOptions](/api/E2E/SwipePathOptions/) | Options for SwipeAsync: a swipe along a path between two viewport points. Upstream's SwipePathOptions. |
| [TapAtActionEvent](/api/E2E/TapAtActionEvent/) | A tapAt the step dispatched. Upstream's ActionEvent narrowed to tapAt. |
| [TapOptions](/api/E2E/TapOptions/) | Options for TapAsync and ClickAsync. Upstream's TapOptions. |
| [TargetConfig](/api/E2E/TargetConfig/) | One entry of targets. The port drives the web, ios, and android platforms. |
| [TargetsAttribute](/api/E2E/TargetsAttribute/) | Runs a test, or every test in a class, only on the config's targets of these names (upstream's targets option of test and describe). On any other target the test is skipped with the cause target-unavailable. The closest one wins: the method, then the class, then an enclosing or base class. An empty or repeated list, or a name the config does not declare, is a COLLECTION_ERROR, and so is one on a test, or on a class, inside a [Serial] class: set it on the serial class or a class around it. |
| [TestContext](/api/E2E/TestContext/) | The fixtures for one test. Call Skip before the first step when a precondition is missing. |
| [TestException](/api/E2E/TestException/) | A locator, expectation, or test failed. |
| [TestFilterCandidate](/api/E2E/TestFilterCandidate/) | One test a filter may leave out: what names it, never its body (upstream's TestFilterCandidate). |
| [TestFilterChanges](/api/E2E/TestFilterChanges/) | What a run's test filters judge: every file that differs from the base commit (upstream's TestFilterChanges). |
| [TestFilterContext](/api/E2E/TestFilterContext/) | What the host hands a filter besides its tests (upstream's TestFilterContext). |
| [TestFilterException](/api/E2E/TestFilterException/) | What a filter throws when it cannot finish but still knows how likely some tests are to fail, such as the ones the change touches. .NET-only: upstream reads a relevance property off whatever the filter throws, which C# has no way to name without a type. |
| [TestFilterResult](/api/E2E/TestFilterResult/) | A filter's answer: every test it does not name runs (upstream's TestFilterResult). |
| [TextMatch](/api/E2E/TextMatch/) | A string or a regular expression, the upstream TextMatch, used by both screen queries and expectations. In a query, a string matches exactly by default, and exact: false makes it a case-insensitive substring; a Regex is tested against the whitespace-normalized text and ignores exact. On the web a Regex runs in the page as the JavaScript regular expression of the same pattern, over the raw text. Converts implicitly from both. |
| [TextMatchOptions](/api/E2E/TextMatchOptions/) | Options shared by the text-matching queries. |
| [ToolLoop](/api/E2E/ToolLoop/) | Upstream's createToolLoopExecutor (agent/tool-loop.ts): the chassis of an executor that thinks in a loop of model turns and tool calls. It owns everything but the tool vocabulary: the complete_step verdict tool and its closed code policy, the hard stops (a spent budget, a timeout, or a cancel ends the loop, never the model), the loop guards, the shrink of a history that overflowed the model, and the count of model calls. The built-in agent is this chassis plus the grammar tools (CreateBuiltInAgent(BuiltInAgentOptions)). An executor for a device or an API brings other tools and inherits the same discipline. |
| [ToolLoopExecutorOptions](/api/E2E/ToolLoopExecutorOptions/) | Upstream's ToolLoopExecutorOptions. |
| [ToolLoopHelpers](/api/E2E/ToolLoopHelpers/) | Loop services for the tool bodies that run work of their own (upstream's ToolLoopHelpers). |
| [ToolLoopTool](/api/E2E/ToolLoopTool/) | One tool of a loop's vocabulary: what the model is told, and what runs when it calls it. Upstream's tools are AI SDK tools, which the port has no counterpart of, so this is the .NET shape of one entry of its ToolSet. A tool that throws is read by the model as a failed call, except a hard stop of the step, which ends the loop. |
| [TraceKeyContext](/api/E2E/TraceKeyContext/) | Upstream's TraceKeyContext (cache/trace.ts): every part of a cache key outside the step's own identity, as it was when a step was recorded. An entry stores it as keyedBy: provenance, never read by a replay. When a step's key no longer finds the entry, comparing it with the run's says what changed. |
| [TracePosition](/api/E2E/TracePosition/) | Upstream's TracePosition: the place of a target among the Of controls its description matched, counted from zero in document order. Strict number handling: a count stored as text is not a count. |
| [TrackedRequest](/api/E2E/TrackedRequest/) | One page request recorded by context.TrackRequestsAsync, together with its outcome. It is a WebRequest, so Url, Method, Headers, and PostData sit directly on the entry. |
| [TrackedRequestWaitOptions](/api/E2E/TrackedRequestWaitOptions/) | Options for WaitForAsync. |
| [TrackRequestsOptions](/api/E2E/TrackRequestsOptions/) | Options for context.TrackRequestsAsync. |
| [TypeTextOptions](/api/E2E/TypeTextOptions/) | What TypeTextAsync is asked beside the value: upstream's typing argument of typeText, an inline object type there (.NET-only name). |
| [UniqueValue](/api/E2E/UniqueValue/) | A value that changes every run, such as a timestamp or a fresh email. The replay cache treats every UniqueValue as the same param and substitutes the current value when it types. |
| [UserCredential](/api/E2E/UserCredential/) | Username plus a Secret password loaded from the environment. |
| [ValueExpectation&lt;T&gt;](/api/E2E/ValueExpectation-1/) | Synchronous matchers over a plain value, from That&lt;T&gt;. A failure is an ASSERTION_FAILED TestException. The optional message of the call opens every failure, and survives Not. |
| [Values](/api/E2E/Values/) | Marks a fresh string for a field. Use a plain param for a choice or a target, so changing it changes the cache key. |
| [VerdictTool](/api/E2E/VerdictTool/) | Upstream's VerdictTool: the conclusion tool, the policy that accepts or refuses the verdict a call carries, and the verdict it collected. Made by CreateVerdictTool; the tool loop adds one to every vocabulary, so an executor of its own that drives a model outside the loop is the only caller of Execute(ModelToolCall). |
| [VerdictToolOptions](/api/E2E/VerdictToolOptions/) | Upstream's VerdictToolOptions: whether the conclusion tool offers verify beside the verdict. |
| [WaitForOptions](/api/E2E/WaitForOptions/) | agent.waitFor: a judgment on each screen change, at most once per Interval while it keeps changing, until Timeout. |
| [WebContext](/api/E2E/WebContext/) | The context of a web target: one browser context, its tabs as screens, and what the browser does, flat on it: GotoAsync, CookiesAsync(CancellationToken), Expect.That(context).ToHaveURLAsync(...). Metadata names the browser and its version. Upstream's WebContext (web/fixtures.ts). |
| [WebMetadata](/api/E2E/WebMetadata/) | What Metadata names about the browser a web context runs on. Upstream's WebMetadata (web/browser.ts). |
| [WebResponse](/api/E2E/WebResponse/) | A response from WaitForResponseAsync or a route's FetchAsync. Its body readers are repeatable and may wait for the body to finish. A body reader fails with ACTION_FAILED if the body cannot be read. |
| [WebRoute](/api/E2E/WebRoute/) | One request a RouteAsync handler intercepted. Take exactly one decision. Each validates its options before it decides, so a rejected option leaves the request undecided, and the request is aborted. |
| [WindowContext](/api/E2E/WindowContext/) | The context of an engine with more than one screen: the web, Electron, and the desktop. Upstream's WindowContext. |
| [WindowScreen](/api/E2E/WindowScreen/) | A screen of an engine that has more than one: a tab on the web, a window on Electron and the desktop. Every call goes to this screen, whichever one is active. Upstream's WindowScreen (types.ts), the asWindowScreen of run/context.ts. |

## Structs

| Type | Summary |
| --- | --- |
| [LaunchArgumentValue](/api/E2E/LaunchArgumentValue/) | One value in the object form of app.launchArguments (upstream's LaunchArgumentValue, string \| number \| boolean \| string[]). On iOS a value is spelled as NSUserDefaults reads it: YES or NO for a boolean, a plist array for a list. On Android each value is the am start extra of its type (--ez boolean, --ei or --el integer, --ef float, --es string, --esa list). .NET-only holder: C# has no union type, so the four forms are one struct with an implicit conversion from each. |
| [ReplayCheckDecision](/api/E2E/ReplayCheckDecision/) | What a RecordChecks proposal answers: the checks it accepted, or why the proposal was rejected (upstream's ReplayCheck[] \| string). |
| [RequestHeaderValue](/api/E2E/RequestHeaderValue/) | One request header value (upstream's RequestHeaderValue, core/types.ts). Values become strings at runtime, as Fetch converts them, including null and the default value (default(RequestHeaderValue)), which send null and undefined. A header value is not nullable: null does not compile. |
| [RequestParamValue](/api/E2E/RequestParamValue/) | One query parameter value of Params: a string, a finite number, or a boolean (upstream's param value of params, core/types.ts). |
| [ScreenCoordinate](/api/E2E/ScreenCoordinate/) | Upstream's ScreenCoordinate: CSS pixels, or a percentage of the viewport's width (x) or height (y), '0%' through '100%'. A double converts to pixels and a string such as "50%" to a percentage, which is checked when the call runs, as upstream does. |
| [StepVerdict](/api/E2E/StepVerdict/) | Upstream's StepVerdict: how an executor ended the step. Failed means the app did not behave as the step required. Blocked means the environment, the credentials, or the executor's own budget prevented a verdict about the app, and it always carries a blockable code. |
| [ToolLoopResult](/api/E2E/ToolLoopResult/) | What a tool call answered: the text the model reads, whether the call failed, which the loop counts toward its failure streak, and the screenshot that goes with the text, when there is one (upstream's tool result with a file part). The loop hands the image to the model in a user turn right after the turn's tool results, since a tool message carries text only on every provider the port sends to. |

## Interfaces

| Type | Summary |
| --- | --- |
| [APIRequest](/api/E2E/APIRequest/) | The request fixture: HTTP calls from a test, each one a step in the report bounded by the test's budget (upstream's APIRequest, core/types.ts). A path resolves against the target's app URL; an absolute http or https URL goes where it names. Each call returns a Response once the response headers arrive, and the body is read later; with Integrity, it returns once the whole body matched. |
| [IAgentModel](/api/E2E/IAgentModel/) | One turn of the agent model. Tool calls are executed by the agent, never by the model itself. |
| [IArtifactStore](/api/E2E/IArtifactStore/) | Where artifacts go (upstream's ArtifactStore, artifacts.store). The default keeps them under the artifacts directory, and the report records their paths. A host-supplied store (object storage, an API) receives each artifact an attempt registers (a download, a video, an attached screenshot or log) as it is produced, not after the run, and returns its own reference, which the report records as the artifact's ref beside the local path. The cloud seam for evidence, the way IStepCache is for the replay cache. A failed PutAsync never fails the run: the record simply carries no ref. Like every live value, a store never crosses a process boundary. Set it with ArtifactStore, or override E2EFixture.ArtifactStore. |
| [IExecutorActions](/api/E2E/IExecutorActions/) | Upstream's ExecutorActions, with the verbs the port's engines support. Every verb bottoms out in the runtime, which enforces the deadline and the action budget and records the action for the step's cache entry. A ref is only valid against the newest observation: a stale one fails the action rather than acting on the wrong node. Actions and observations run in call order. An engine failure is thrown as an E2EException, and a hard stop of the step as an AgentException with a runtime code. ClearAsync is a verb the port's grammar has and upstream's does not (upstream clears with type). |
| [IExecutorBudgets](/api/E2E/IExecutorBudgets/) | Step budgets, read and reported by the executor and enforced by the runtime. |
| [ISessionSetup](/api/E2E/ISessionSetup/) | What a framework adapter's setup attribute says about a test: it is a setup test, and it saves these sessions (upstream's test.setup(title, { sessions }, fn)). .NET-only: the adapter declares the attribute, because the test framework owns what a test is; E2E.NUnit.E2ESetupAttribute is the NUnit one and E2E.XUnit.V3.E2ESetupAttribute the xUnit v3 one. |
| [IStepCache](/api/E2E/IStepCache/) | Where the replay cache keeps its entries: the file store by default, or a host's own through cache.store (upstream's CacheStore, cache/store.ts). |
| [IStepExecutor](/api/E2E/IStepExecutor/) | Upstream's StepExecutor (agent/executor.ts): the part of an act step that thinks. The runtime owns the step's cache, budget, deadline, and verdict; an executor reads the screen, acts through the context, and returns a verdict. Swapping executors changes the thinking, never the safety, the budgets, or the verdict grammar. &lt;p&gt; An executor is trusted project code, in the same trust domain as the test project that builds it: it may hold its own model and credentials. What the runtime enforces against it is accounting, not secrecy: the budgets, the deadline, the recording, and the verdict grammar hold whoever thinks. &lt;/p&gt; |
| [ITestFilter](/api/E2E/ITestFilter/) | Leaves collected tests out of a run before anything starts (upstream's TestFilter, types.ts). A host that selects tests calls it through TestFilters.ApplyTestFilters, at most once. A call that throws, returns an invalid result, or runs past 5 minutes leaves nothing out. A failed call scores nothing either, unless the exception it throws is a TestFilterException with a Relevance: the run checks it as it checks a result's, keeps the scores, and still warns of the failure. A call past 5 minutes is abandoned, and nothing it throws after that is read. .NET-only: the interface prefix and the Async suffix. |

## Enums

| Type | Summary |
| --- | --- |
| [ActionName](/api/E2E/ActionName/) | The name ActionEvent reports a committed action under (upstream's ActionName). A clear reads Type. |
| [ActionSource](/api/E2E/ActionSource/) | Who chose an action an ActionEvent reports. |
| [APIRequestErrorKind](/api/E2E/APIRequestErrorKind/) | Why a request call failed (upstream's APIRequestError.kind). |
| [AppLogLevel](/api/E2E/AppLogLevel/) | How bad a line the app logged was (upstream's LogLevel). |
| [AppLogSource](/api/E2E/AppLogSource/) | Where a line the app logged came from (upstream's AppLogSource). |
| [AppPermissionState](/api/E2E/AppPermissionState/) | What a permission is set to before a launch (upstream's AppPermissionState): held, refused, or not asked for yet, so the OS asks again. |
| [CacheMode](/api/E2E/CacheMode/) | How the replay cache is used. |
| [DerivedReason](/api/E2E/DerivedReason/) | Upstream's DerivedReason (cache/trace.ts): why a typed value was this run's data rather than the flow's, by the rule that flagged it (agent/derived.ts): read off a screenshot, the whole name or text of a node, a token with a digit shown as a word of its own, or a date or time reckoned from today. An entry stores it as pixels, whole-node, minted-token, or date on a tool action. |
| [Disposition](/api/E2E/Disposition/) | What a pair does (upstream's disposition): run it, report it skipped, or report it as unselected. |
| [ExecutorCache](/api/E2E/ExecutorCache/) | Trace-cache participation for an executor's steps. Upstream's cache: 'inherit' \| 'off'. |
| [ExecutorStepKind](/api/E2E/ExecutorStepKind/) | Upstream's ExecutorStep.kind. |
| [ExecutorVerb](/api/E2E/ExecutorVerb/) | One verb of IExecutorActions. The port has the verbs its engines can perform. |
| [GotoWaitUntil](/api/E2E/GotoWaitUntil/) | When GotoAsync counts a navigation as done. |
| [LaunchArgumentValueKind](/api/E2E/LaunchArgumentValueKind/) | What a LaunchArgumentValue holds. |
| [RecordingMode](/api/E2E/RecordingMode/) | Which attempts of a test record a trace or a video. Upstream RecordingMode. In e2e.config.json and in E2E_TRACE and E2E_VIDEO a mode is written off, on, retain-on-failure, on-first-retry, or on-all-retries. |
| [RecordingSource](/api/E2E/RecordingSource/) | Where an effective RecordingMode was set. Upstream RecordingSource. A Run mode (the config root or the environment variable) applies to every engine that can record. A Target or Test mode was asked for by name, so the engine must be able to record it. |
| [ReplayHandOffReason](/api/E2E/ReplayHandOffReason/) | Upstream's ReplayHandOffReason, why a cached replay stopped before it finished its trace. ActionBudget and InvalidEntry are the port's: its replay draws on the step's action budget, and reads a recording back from a store that can hold any shape. |
| [ReportExploreEnded](/api/E2E/ReportExploreEnded/) | Why an exploration stopped. |
| [ReportExploreFindingKind](/api/E2E/ReportExploreFindingKind/) | Whether a finding fails the exploration. |
| [ReportExploreStepStatus](/api/E2E/ReportExploreStepStatus/) | How an exploration step ended. |
| [ReportRunStatus](/api/E2E/ReportRunStatus/) | How a run ended (upstream's BuildReportOptions['status'] \| 'blocked'). |
| [RequestCache](/api/E2E/RequestCache/) | Fetch cache behavior for a APIRequest call (upstream's cache option). |
| [RequestPriority](/api/E2E/RequestPriority/) | Fetch's request priority hint (upstream's priority option). .NET's HTTP client has no wire setting for it, so the value is checked and kept without effect. |
| [RequestRedirect](/api/E2E/RequestRedirect/) | How a APIRequest call handles a redirect (upstream's redirect option). |
| [RequestReferrerPolicy](/api/E2E/RequestReferrerPolicy/) | How much of Referrer goes into the Referer header (upstream's referrerPolicy option). |
| [RunStatus](/api/E2E/RunStatus/) | How a run ended. Upstream's RunStatus, with the values a single run in the port can have. |
| [ScreenshotScale](/api/E2E/ScreenshotScale/) | Pixel density of a ToHaveScreenshotAsync capture: Css for one image pixel per CSS pixel or coordinate unit, Device for native device pixels. |
| [StepVerdictStatus](/api/E2E/StepVerdictStatus/) | Upstream's StepVerdict.status. |
| [TestKind](/api/E2E/TestKind/) | Whether a collected test is an ordinary test or a setup test that saves a session (upstream's kind: 'test' \| 'setup', collect/collect.ts). |
| [TrackedRequestStage](/api/E2E/TrackedRequestStage/) | When WaitForAsync resolves. |
| [TrackedRequestState](/api/E2E/TrackedRequestState/) | Lifecycle state of a TrackedRequest at the moment the snapshot was read. |
| [TypeParamResult](/api/E2E/TypeParamResult/) | How TypeParamAsync entered the value. Upstream's 'filled' \| 'keyboard'. |
| [VisionDegradation](/api/E2E/VisionDegradation/) | Why a vision call fell back to tree-only input. Pixel evidence degrades rather than fails, except under Only, which fails with POLICY_DENIED naming the reason. |
| [VisionMode](/api/E2E/VisionMode/) | What evidence a judgment (AssertAsync, WaitForAsync, ExtractAsync&lt;T&gt;) is given: the semantic tree, a masked screenshot of the current screen, or both. &lt;p&gt; Only exists because a tree sent beside pixels is a cheaper path to an answer, and a model takes it: asked whether a form is covered by an overlay, it can read from the tree that the form is present and named and answer yes, while the pixels show the overlay. For a judgment about what the screen presents, the tree is a distractor, so the mode that means it removes it. It also costs fewer input tokens than On. &lt;/p&gt; &lt;p&gt; In every mode that sends pixels and the tree, pixel evidence degrades away rather than failing the call when it cannot be proven redacted. Only has nothing to degrade to, so it fails with POLICY_DENIED instead of answering the wrong question from the tree. &lt;/p&gt; &lt;p&gt; ActAsync takes no vision mode: the act model works from the tree. &lt;/p&gt; |
| [WaitForState](/api/E2E/WaitForState/) | The state WaitForAsync waits for. |

## Delegates

| Type | Summary |
| --- | --- |
| [ActionHook](/api/E2E/ActionHook/) | The onAction hook of an agent.act call. |
| [AgentToolFactory](/api/E2E/AgentToolFactory/) | Builds a project tool from the ServiceValues tests get, so the tool can call the config's services: upstream's ({ services }) =&gt; defineTool(...) entry of an agent's tools (AgentToolFactory). It runs synchronously, possibly more than once, and returns the tool; the tool's own execute function awaits the service. A throw, or a null return, is INVALID_CONFIG. |
| [BeforeActionHook](/api/E2E/BeforeActionHook/) | The onBeforeAction hook of an agent.act call. |
| [ExploreListener](/api/E2E/ExploreListener/) | Receives every change of the exploration, in order. |
| [RecordChecksDelegate](/api/E2E/RecordChecksDelegate/) | Upstream's StepExecutorContext['recordChecks']: turns a proposed verify list into durable checks, or a rejection. |
| [SecretProvider](/api/E2E/SecretProvider/) | Resolves a secret's plaintext at fill time (a vault lookup, a freshly computed TOTP) instead of a value baked at config load (upstream's SecretProvider, config/secrets.ts: () =&gt; string \| Promise&lt;string&gt;). Called on every fill after the full authorization policy passes; the resolved value goes straight to the trusted driver, joins redaction, and is never logged, cached, or sent to a model. The token is .NET's cancellation: upstream's provider takes none. |
| [ServerArgsFunction](/api/E2E/ServerArgsFunction/) | Builds a server's arguments, called once each time the server starts (the function form of upstream's args). |
| [ServerEnvFunction](/api/E2E/ServerEnvFunction/) | Builds a server's variables, called once each time the server starts (the function form of upstream's env). A null value is dropped. |
| [StandardSchemaV1&lt;TOutput&gt;](/api/E2E/StandardSchemaV1-1/) | .NET-only stand-in for a Standard Schema v1 (Zod, Valibot, ArkType, ...): validates a value synchronously and returns the output or the issues. Adapt a schema library with a lambda. A schema that validates asynchronously cannot be passed, because the return type is synchronous. |
