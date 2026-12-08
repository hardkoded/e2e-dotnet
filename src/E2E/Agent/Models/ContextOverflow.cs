// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;

namespace E2E.Internal;

/// <summary>
/// Recognizes a context-window overflow in a provider failure. Providers say it in as many ways as there are
/// providers, and a gateway forwards their words; the patterns below are the ones seen in the wild (upstream
/// ported them from the pi agent harness), plus the HTTP 413 some of them answer with instead of a message. An HTTP 429 is a rate limit whatever the text says.
/// </summary>
internal static class ContextOverflow
{
    /// <summary>Longest cause chain walked; a wrapped error rarely nests deeper.</summary>
    private const int MaxCauseDepth = 8;

    private static readonly Regex[] OverflowPatterns =
    [
        Pattern("prompt is too long"), // Anthropic
        Pattern("request_too_large"), // Anthropic (HTTP 413)
        Pattern("exceed context limit"), // Anthropic: input plus max_tokens over the window, the input alone fits
        Pattern("input is too long for requested model"), // Amazon Bedrock
        Pattern("exceeds the context window"), // OpenAI
        Pattern(@"exceeds (?:the )?(?:model'?s )?maximum context length(?: of [\d,]+ tokens?|\s*\([\d,]+\))"), // OpenAI-compatible proxies
        Pattern("input token count.*exceeds the maximum"), // Google
        Pattern(@"maximum prompt length is \d+"), // xAI
        Pattern("reduce the length of the messages"), // Groq
        Pattern(@"maximum context length is \d+ tokens"), // OpenRouter
        Pattern(@"exceeds (?:the )?maximum allowed input length of [\d,]+ tokens?"), // OpenRouter/Poolside
        Pattern(@"input \(\d+ tokens\) is longer than the model'?s context length \(\d+ tokens\)"), // Together AI
        Pattern(@"exceeds the limit of \d+"), // GitHub Copilot
        Pattern("exceeds the available context size"), // llama.cpp
        Pattern("greater than the context length"), // LM Studio
        Pattern("context window exceeds limit"), // MiniMax
        Pattern("exceeded model token limit"), // Kimi
        Pattern(@"too large for model with \d+ maximum context length"), // Mistral
        Pattern(@"prompt has [\d,]+ tokens?, but the configured context size is [\d,]+ tokens?"), // DS4
        Pattern("model_context_window_exceeded"), // z.ai
        Pattern(@"prompt too long; exceeded (?:max )?context length"), // Ollama
        Pattern("range of input length should be"), // DashScope / Qwen
        Pattern("context[_ ]length[_ ]exceeded"), // generic
        Pattern("too many tokens"), // generic
        Pattern("token limit exceeded"), // generic
    ];

    /// <summary>Failures that mention tokens without being an overflow: throttling and its cousins.</summary>
    private static readonly Regex[] NonOverflowPatterns =
    [
        Pattern("throttl"), // a status-less wrapper or streamed text that names a throttle; a 429 status is vetoed before these run
        Pattern("service unavailable"),
        Pattern("rate limit"),
        Pattern("too many requests"),
    ];

    /// <summary>
    /// Whether a provider failure says the request exceeded the model's context window. Reads the message of
    /// the error and of everything it wraps, so a gateway or retry wrapper does not hide the provider's words.
    /// An HTTP 429 anywhere in that chain rules an overflow out: Bedrock's Converse API answers a throttle with a
    /// 429 whose message is only "Too many tokens, please wait before trying again.", and a retry wrapper
    /// repeats that message in its own.
    /// </summary>
    public static bool IsContextOverflow(Exception? error)
    {
        var chain = CauseChain(error);
        if (chain.Any(link => StatusOf(link) == 429))
        {
            return false;
        }

        return chain.Any(link => DescribesOverflow(StatusOf(link), link.Message, null));
    }

    /// <summary>
    /// One failure, read on its own. HTTP 413 is an overflow whatever the text says, and HTTP 429 never is. A
    /// text counts when it matches an overflow pattern and no throttling pattern; the veto is per text, so a
    /// wrapper's "rate limit" message cannot hide the provider's "prompt is too long" in the body.
    /// </summary>
    public static bool DescribesOverflow(int? status, string? message, string? body)
    {
        if (status == 429)
        {
            return false;
        }

        return status == 413 || Matches(message) || Matches(body);
    }

    /// <summary>The error and what it wraps, outermost first, up to <see cref="MaxCauseDepth"/> exceptions.</summary>
    private static List<Exception> CauseChain(Exception? error)
    {
        var chain = new List<Exception>();
        for (var current = error; chain.Count < MaxCauseDepth && current is not null; current = current.InnerException)
        {
            chain.Add(current);
        }

        return chain;
    }

    /// <summary>The HTTP status an error carries, when it is a provider failure.</summary>
    private static int? StatusOf(Exception error)
    {
        return (error as AgentException)?.ProviderStatus;
    }

    private static bool Matches(string? text)
    {
        return text is not null
            && OverflowPatterns.Any(pattern => pattern.IsMatch(text))
            && !NonOverflowPatterns.Any(pattern => pattern.IsMatch(text));
    }

    private static Regex Pattern(string source)
    {
        return new Regex(source, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
    }
}
