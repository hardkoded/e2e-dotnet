// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace E2E.Internal;

/// <summary>
/// Replaces secret values with their markers in every spelling the value can
/// take in text: any case, JSON escapes, HTML character references, percent
/// encoding, and collapsed inner whitespace. Occurrences are rewritten
/// leftmost first, and the longer value wins where two start together. A
/// known marker is never rewritten, so redacting twice is redacting once.
/// </summary>
internal sealed class Redactor
{
    /// <summary>The fewest consecutive characters of a value that count as a fragment of it.</summary>
    internal const int FragmentLength = 8;

    private static readonly TimeSpan MatchTimeout = TimeSpan.FromSeconds(2);

    /// <summary>The indentation of a continued string that a stream holds back for; a continued string's line break counts at most this much of it (upstream's <c>INSPECT_INDENT_HELD</c>).</summary>
    private const int InspectIndentHeld = 130;

    /// <summary>The most characters a continued string reads (upstream's <c>CONTINUED_STRING_LENGTH</c>).</summary>
    private const int ContinuedStringLength = 10;

    /// <summary>The most characters <see cref="CharacterPatterns"/> keeps; one past that is built on every use.</summary>
    private const int CharacterCacheLimit = 4096;

    /// <summary>Every marker starts with this, so text without it has no marker to cut out.</summary>
    private const string MarkerOpen = "<secret:";

    /// <summary>
    /// Each character's pattern, kept for the process. A pattern depends on its character alone, never on a ledger, a
    /// name, or a value, so every compile shares them.
    /// </summary>
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<
        (string Character, bool UnicodeEscapes),
        Pattern
    > CharacterPatterns = new();

    private static readonly CultureInfo[] CaseCultures =
    [
        CultureInfo.GetCultureInfo("tr"),
        CultureInfo.GetCultureInfo("az"),
        CultureInfo.GetCultureInfo("lt"),
    ];

    /// <summary>What a secret name spells inside its marker; a <c>&gt;</c> closes it.</summary>
    private static readonly Regex MarkerName = new(@"\A[A-Za-z0-9_.-]*\z", RegexOptions.CultureInvariant, MatchTimeout);

    /// <summary>A base64 or base64url run long enough to encode a fragment, padding included.</summary>
    private static readonly Regex EncodedRun = new(
        @"[A-Za-z0-9+/_-]{8,}={0,2}",
        RegexOptions.CultureInvariant,
        MatchTimeout
    );

    private static readonly Regex AnyWhitespace = new(@"\s", RegexOptions.CultureInvariant, MatchTimeout);

    /// <summary>The end of a string <c>util.inspect</c> continues on the next line, as written or inside a JSON string (upstream's <c>CONTINUED_STRING</c>).</summary>
    private static readonly Regex ContinuedStringPattern = new(
        @"(?:\\n['""`] \+\n|\\\\n(?:'|\\""|`) \+\\n)$",
        RegexOptions.CultureInvariant,
        MatchTimeout
    );

    /// <summary>
    /// A continued-string break (upstream's <c>INSPECT_LINE_BREAK</c>), as written or inside a JSON string, or the start of one a text
    /// stops inside: the escaped line feed, or its backslash alone, and what of the quote, <c> +</c>, the line break, and the indentation
    /// follows (upstream's <c>CONTINUATION</c>).
    /// </summary>
    private static readonly Regex Continuation = new(
        @"\\n['""`] \+\n *['""`]|\\\\n(?:'|\\""|`) \+\\n *(?:'|\\""|`)|\\(?:n(?:['""`](?: \+?(?:\n *)?)?)?)?\z",
        RegexOptions.CultureInvariant,
        MatchTimeout
    );

    private readonly Regex? _pattern;
    private readonly Lazy<Regex>? _fragmentPattern;
    private readonly Regex? _known;
    private readonly string[] _markers = [];
    private readonly Fragments _fragments = new([], _ => false);
    private readonly int _shortest;
    private readonly string[][] _leadingForms = [];
    private readonly int _maxMarkerLength;
    private readonly bool _spansLines;
    private readonly bool _continuesStrings;
    private readonly bool _namesSpanLines;

    private readonly bool[] _wholeOnly = [];

    private Redactor(
        IEnumerable<(string Marker, string Value)> values,
        IReadOnlyCollection<(string Marker, string Value)>? wholeOnly = null
    )
    {
        var entries = values
            .Where(entry => entry.Value.Length > 0)
            .Distinct()
            .OrderByDescending(entry => entry.Value.Length)
            .ToList();
        if (entries.Count == 0)
        {
            return;
        }

        _markers = entries.Select(entry => entry.Marker).ToArray();
        var markerAlternatives = string.Join('|', _markers.Distinct(StringComparer.Ordinal).Select(Regex.Escape));
        _known = new Regex("(" + markerAlternatives + ")", RegexOptions.CultureInvariant, MatchTimeout);
        var patterns = entries.Select(entry => ValuePattern(entry.Value)).ToList();
        var source = string.Join('|', patterns.Select(pattern => "(" + pattern.Source + ")"));
        MaxFormLength = patterns.Max(pattern => pattern.MaxLength);
        _maxMarkerLength = _markers.Max(marker => marker.Length);
        _spansLines = entries.Any(entry =>
            entry.Value.Contains('\n') || Regex.IsMatch(entry.Value.Trim(), @"\s", RegexOptions.None, MatchTimeout)
        );
        _continuesStrings = entries.Any(entry => entry.Value.Contains('\n'));
        _namesSpanLines = _markers.Any(marker => marker.Contains('\n'));
        _pattern = new Regex(source, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, MatchTimeout);
        _fragmentPattern = new(() =>
            new Regex(
                string.Join(
                    '|',
                    entries.Select(entry => "(" + ValuePattern(entry.Value, unicodeEscapes: true).Source + ")")
                ),
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
                MatchTimeout
            )
        );
        _leadingForms = new string[entries.Count][];
        _wholeOnly = [.. entries.Select(entry => wholeOnly?.Contains(entry) == true)];
        var valueKeys = entries.Select(entry => new string(ReadingKey(entry.Value).Span)).ToArray();

        // A provider key shares its prefix with every key of its kind (sk-proj-), so only the whole of one is a match.
        _fragments = new Fragments(valueKeys, index => _wholeOnly[index]);
        for (var index = 0; index < entries.Count; index++)
        {
            var key = valueKeys[index];

            // A reader trims a value's leading whitespace as it trims any text's, so a cut part may begin past it.
            var trimmable = new StringInfo(entries[index].Value.Trim()).LengthInTextElements >= Secret.MinLength;
            _leadingForms[index] = trimmable && key.TrimStart() != key ? [key, key.TrimStart()] : [key];
        }

        // Every character of a value but whitespace matches at least one unit, so text shorter than this holds no occurrence and no fragment.
        _shortest = Math.Min(
            FragmentLength,
            entries.Min(entry => AnyWhitespace.Replace(entry.Value, "").EnumerateRunes().Count())
        );
    }

    /// <summary>Whether no value is registered (upstream's <c>SecretLedger.isEmpty</c>): every text passes through as it is.</summary>
    public bool IsEmpty => _pattern is null;

    /// <summary>Whether the redactor redacts anything at all: a value of its own, one from beside it, or a provider key. Upstream's <c>SecretLedger.redactsAnything</c>.</summary>
    public bool RedactsAnything => _pattern is not null;

    /// <summary>
    /// Whether a value that is not a provider key is registered: an app secret, its own or one from a session beside it, which can reach
    /// a download in any part. Upstream's <c>SecretLedger.hasAppSecrets</c>.
    /// </summary>
    public bool HasAppSecrets => _wholeOnly.Any(whole => !whole);

    /// <summary>A redactor with no values, which leaves every text as it is.</summary>
    public static Redactor None { get; } = new([]);

    public static Redactor For(IEnumerable<Secret> secrets)
    {
        return new Redactor(secrets.Select(secret => (Marker(secret.Name), secret.Value)));
    }

    /// <summary>A redactor over named values of any length, as upstream's <c>SecretLedger</c> takes them.</summary>
    internal static Redactor For(IEnumerable<(string Name, string Value)> values)
    {
        return new Redactor(values.Select(value => (Marker(value.Name), value.Value)));
    }

    /// <summary>
    /// A redactor over <paramref name="values"/> and, beside them, <paramref name="providerKeys"/>, which match whole only: no fragment of
    /// one is a match, and a cut one needs half of it and at least twice <see cref="FragmentLength"/> characters. Upstream's
    /// <c>compile(values, wholeOnly)</c>. A key is listed after the values, so where it is also one of them, that one's name wins.
    /// </summary>
    internal static Redactor For(
        IEnumerable<(string Name, string Value)> values,
        IReadOnlyCollection<(string Name, string Value)> providerKeys
    )
    {
        var own = values.Select(value => (Marker(value.Name), value.Value)).Distinct().ToList();

        // A key that is also a value of the run stays that value: named by the run, and matched in part.
        var keys = providerKeys.Select(entry => (Marker(entry.Name), entry.Value)).Except(own).ToList();
        return new Redactor(own.Concat(keys), keys);
    }

    /// <summary>A redactor for one value whose name is not known, as an engine sees a sensitive fill.</summary>
    public static Redactor ForValue(string value)
    {
        return new Redactor([("[redacted]", value)]);
    }

    public static string Marker(string name) => "<secret:" + name + ">";

    /// <summary>Checks the literal text, including text inside known markers, which <see cref="Redact"/> deliberately skips (upstream's <c>SecretLedger.containsSecret</c>).</summary>
    public bool ContainsSecret(string text) => _pattern?.IsMatch(text) == true;

    /// <summary>Rewrites every whole occurrence of a value, in any spelling, with its marker.</summary>
    public string Redact(string text)
    {
        if (_pattern is null || _known is null || text.Length == 0)
        {
            return text;
        }

        return MapPieces(text, Rewrite);
    }

    /// <summary>
    /// <see cref="Redact"/> for text cut short at a length limit, as an engine cuts an observed name or text: a value
    /// the cut stopped partway through leaves its leading part at the end, which no whole-value match sees, so the
    /// longest such part becomes that value's marker too, down to <see cref="FragmentLength"/> characters, or half of
    /// a value shorter than twice that. The part is matched in any case and with every whitespace run on both sides
    /// read as one space, and a value's leading whitespace is dropped where whole-value matching trims it. A case
    /// mapping that changes length (<c>ß</c> to <c>SS</c>) is not followed. The part is found before whole values are
    /// rewritten, so a value that starts with another value is not half rewritten as the shorter one, and an
    /// occurrence running into the part joins its marker.
    /// </summary>
    public string RedactCut(string text)
    {
        if (_pattern is null || _known is null || text.Length == 0)
        {
            return text;
        }

        // Only what follows the last marker can end in a value cut short.
        var tail = text.Contains(MarkerOpen, StringComparison.Ordinal) ? _known.Split(text)[^1] : text;

        // A value util.inspect continued across lines reads as the line feeds the breaks stand for, a break the text stops inside too.
        var read = _continuesStrings ? ContinuationsJoined(tail) : (Text: tail, At: (Func<int, int>)(index => index));
        var reading = ReadingKey(read.Text);
        var cut = 0;
        var marker = "";
        for (var index = 0; index < _leadingForms.Length; index++)
        {
            foreach (var form in _leadingForms[index])
            {
                var length = LeadingPartAtEnd(reading.Span, form, CutMinimum(form, _wholeOnly[index]));
                if (length > cut)
                {
                    cut = length;
                    marker = _markers[index];
                }
            }
        }

        if (cut == 0)
        {
            return Redact(text);
        }

        // An occurrence the whole-value pass would rewrite across the fragment's start joins the fragment.
        var start = read.At(reading.At(reading.Length - cut));
        foreach (Match match in _pattern.Matches(tail))
        {
            if (match.Index >= start)
            {
                break;
            }

            if (match.Index + match.Length > start)
            {
                start = match.Index;
                break;
            }
        }

        return Redact(text[..(text.Length - tail.Length + start)]) + marker;
    }

    /// <summary>
    /// <paramref name="text"/> with each continued-string break util.inspect writes, or the start of one it ends inside, read as the line
    /// feed it stands for, and where an index of that text falls in <paramref name="text"/> (upstream's <c>continuationsJoined</c>).
    /// </summary>
    private static (string Text, Func<int, int> At) ContinuationsJoined(string text)
    {
        var builder = new StringBuilder();

        // Pairs of where a stretch after a break starts, in the joined text and in the text.
        var breaks = new List<int>();
        var from = 0;
        foreach (Match match in Continuation.Matches(text))
        {
            builder.Append(text, from, match.Index - from).Append('\n');
            from = match.Index + match.Length;
            breaks.Add(builder.Length);
            breaks.Add(from);
        }

        if (breaks.Count == 0)
        {
            return (text, index => index);
        }

        builder.Append(text, from, text.Length - from);
        return (builder.ToString(), index =>
        {
            for (var pair = breaks.Count - 2; pair >= 0; pair -= 2)
            {
                if (breaks[pair] <= index)
                {
                    return breaks[pair + 1] + index - breaks[pair];
                }
            }

            return index;
        });
    }

    /// <summary>
    /// The fewest leading characters of <paramref name="value"/> that count as it cut short. A secret of the run: <see cref="FragmentLength"/>,
    /// or half of a shorter one. A provider key: half of it, and at least twice <see cref="FragmentLength"/>, since every key of a provider
    /// starts alike and text that merely ends with that start is no key. Upstream's <c>cutMinimum</c>.
    /// </summary>
    private static int CutMinimum(string value, bool wholeOnly)
    {
        var half = (value.Length + 1) / 2;
        return wholeOnly ? Math.Max(FragmentLength * 2, half) : Math.Min(FragmentLength, half);
    }

    /// <summary>The length of the longest leading part of <paramref name="value"/>, short of the whole and at least <paramref name="minimum"/> long, that <paramref name="text"/> ends with; 0 when it ends with none.</summary>
    private static int LeadingPartAtEnd(ReadOnlySpan<char> text, string value, int minimum)
    {
        for (var length = Math.Min(text.Length, value.Length - 1); length >= minimum; length--)
        {
            if (text.EndsWith(value.AsSpan(0, length), StringComparison.Ordinal))
            {
                return length;
            }
        }

        return 0;
    }

    /// <summary>Whether the text just before a run of spaces continues a string <c>util.inspect</c> continued on the next line: it ends with a line feed, a quote, <c> +</c>, and a line feed, as written or inside a JSON string (upstream's <c>CONTINUED_STRING</c>).</summary>
    private static bool ContinuesStringTail(string text, int from, int to)
    {
        return ContinuedStringPattern.IsMatch(text.Substring(from, to - from));
    }

    /// <summary>The most text one registered value can match in any spelling; a piece shorter than this holds at most part of one occurrence.</summary>
    public int MaxFormLength { get; }

    /// <summary>Whether an occurrence of a value can run across a line break; when none can, no value is split by cutting text at one (upstream's <c>SecretLedger.spansLines</c>).</summary>
    public bool SpanLines => _spansLines;

    /// <summary>
    /// Where <paramref name="text"/> stops being in reach of an occurrence that began before it: <paramref name="budget"/>
    /// characters in, read forward the way <see cref="HoldFrom"/> reads back. With a value that holds a line feed, the
    /// indentation of a string <c>util.inspect</c> continued costs at most <see cref="InspectIndentHeld"/> as
    /// <see cref="MaxFormLength"/> counts it, so a deeper run moves the point on, and spaces the text opens with cost
    /// nothing, since how deep their run began is unseen. Past the end of <paramref name="text"/>, what
    /// <paramref name="budget"/> is left still counts (upstream's <c>SecretLedger.reachFrom</c>).
    /// </summary>
    public int ReachFrom(string text, int budget)
    {
        if (!_continuesStrings)
        {
            return budget;
        }

        var index = 0;
        var left = budget;
        while (index < text.Length && left > 0)
        {
            if (text[index] != ' ')
            {
                index++;
                left--;
                continue;
            }

            var end = index + 1;
            while (end < text.Length && text[end] == ' ')
            {
                end++;
            }

            var continues =
                index < ContinuedStringLength
                || ContinuesStringTail(text, Math.Max(0, index - ContinuedStringLength), index);
            var cost =
                index == 0 ? 0
                : continues ? Math.Min(end - index, InspectIndentHeld)
                : end - index;
            if (cost > left)
            {
                return index + left;
            }

            index = end;
            left -= cost;
        }

        return index + left;
    }

    /// <summary>
    /// Where <paramref name="text"/> must be held back while more may follow: the index from which a later piece
    /// could complete an occurrence or a marker, chosen so that each side redacts on its own to what the whole text
    /// does.
    /// <list type="number">
    /// <item>The last <c>MaxFormLength - 1</c> characters, or only the unfinished last line when no value spans
    /// lines. A known name holding a line break keeps the line only while no <c>&lt;</c> close enough before it
    /// could open a marker that runs across it.</item>
    /// <item>The complete known markers from there on, as <c>Redact</c> picks them: one the cut falls inside moves
    /// the cut to its start.</item>
    /// <item>A marker the text ends partway through moves the cut to its <c>&lt;</c>, so a marker split across
    /// pieces is never rewritten inside (see <see cref="UnfinishedMarkerBefore"/>).</item>
    /// <item>The one occurrence of a value <c>Redact</c> would rewrite across the cut moves it to the occurrence's
    /// start. Like <c>Redact</c>, the search reads only the piece between the markers around the cut, so a match
    /// that runs out of a marker (a value starting with <c>&gt;</c>) is never one.</item>
    /// </list>
    /// The marker moves come first: the other way round the cut could land inside an occurrence holding a
    /// <c>&lt;</c>. Occurrences never overlap, so each move is one, and what is held stays under twice
    /// <c>MaxFormLength</c> plus a marker. No occurrence holds a line break unless a value spans lines, so none
    /// runs across a cut that follows one: a stream of finished lines is searched once, by <c>Redact</c>.
    /// </summary>
    public int HoldFrom(string text)
    {
        if (_pattern is null || _known is null)
        {
            return text.Length;
        }

        var lineStart = _spansLines ? 0 : text.LastIndexOf('\n') + 1;
        var openBeforeLine = _namesSpanLines && lineStart > 0 ? text.LastIndexOf('<', lineStart - 1) : -1;
        if (openBeforeLine != -1 && lineStart - openBeforeLine < _maxMarkerLength)
        {
            lineStart = 0;
        }

        var cut = Math.Max(lineStart, text.Length - (MaxFormLength - 1));

        // No known marker runs across lineStart, so scanning from it picks the ones Redact picks. Start and end pairs, flat.
        List<int> spans = [];
        if (text.IndexOf(MarkerOpen, lineStart, StringComparison.Ordinal) != -1)
        {
            for (var marker = _known.Match(text, lineStart); marker.Success; marker = marker.NextMatch())
            {
                var end = marker.Index + marker.Length;
                if (marker.Index < cut && cut < end)
                {
                    cut = marker.Index;
                }

                spans.Add(marker.Index);
                spans.Add(end);
            }
        }

        cut = UnfinishedMarkerBefore(text, cut, lineStart, spans, _markers, _maxMarkerLength);
        if (cut == 0 || cut == text.Length || cut == lineStart)
        {
            return cut;
        }

        // The piece around the cut: from the end of the last marker by it to the start of the next one.
        var from = lineStart;
        var to = text.Length;
        for (var index = 0; index < spans.Count; index += 2)
        {
            if (spans[index + 1] <= cut)
            {
                from = spans[index + 1];
            }
            else if (spans[index] >= cut)
            {
                to = spans[index];
                break;
            }
        }

        // The pattern has no lookbehind or anchor, so starting at from on the text up to to reads the piece as Redact does.
        var piece = to == text.Length ? text : text.Substring(0, to);
        for (var match = _pattern.Match(piece, from); match.Success && match.Index < cut; match = match.NextMatch())
        {
            if (match.Index + match.Length > cut)
            {
                return match.Index;
            }
        }

        return cut;
    }

    /// <summary>
    /// <paramref name="cut"/>, moved back to the <c>&lt;</c> of a marker the text ends partway through: the start of
    /// a known marker, whatever characters its name holds (<c>&lt;secret:api key</c>), or <c>&lt;</c>,
    /// <c>&lt;s</c>, ... <c>&lt;secret:</c> and name characters with no <c>&gt;</c> yet, for a name not known yet.
    /// A <c>&lt;</c> strictly inside a complete marker in <paramref name="spans"/> is part of that marker and never
    /// counts; one that starts a complete marker still does, since a longer known marker can start there too
    /// (<c>&lt;secret:a&gt;</c> and <c>&lt;secret:a&gt;QQ&gt;</c>). The leftmost known start wins. A stretch as long
    /// as the longest known marker or longer cannot complete into one and is left where it is, so the move stays
    /// under <paramref name="maxMarkerLength"/> and never crosses <paramref name="lineStart"/>.
    /// </summary>
    private static int UnfinishedMarkerBefore(
        string text,
        int cut,
        int lineStart,
        List<int> spans,
        string[] markers,
        int maxMarkerLength
    )
    {
        if (cut == 0)
        {
            return cut;
        }

        const string markerOpen = MarkerOpen;
        var first = Math.Max(lineStart, text.Length - maxMarkerLength + 1);
        for (var open = text.IndexOf('<', first); open != -1 && open < cut; open = text.IndexOf('<', open + 1))
        {
            if (!InsideSpan(spans, open) && StartsKnownMarker(text.AsSpan(open), markers))
            {
                return open;
            }
        }

        var last = text.LastIndexOf('<', cut - 1);
        if (last < lineStart || cut - last >= maxMarkerLength || InsideSpan(spans, last))
        {
            return cut;
        }

        var head = text.Substring(last + 1, Math.Min(cut, last + markerOpen.Length) - (last + 1));
        if (!markerOpen.StartsWith("<" + head, StringComparison.Ordinal))
        {
            return cut;
        }

        var name =
            cut > last + markerOpen.Length
                ? text.Substring(last + markerOpen.Length, cut - (last + markerOpen.Length))
                : "";
        return MarkerName.IsMatch(name) ? last : cut;
    }

    /// <summary>Whether <paramref name="at"/> falls strictly inside one of <paramref name="spans"/> (start and end pairs, flat): after its start, before its end.</summary>
    private static bool InsideSpan(List<int> spans, int at)
    {
        for (var index = 0; index < spans.Count; index += 2)
        {
            if (spans[index] < at && at < spans[index + 1])
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Whether <paramref name="head"/> is a known marker cut short: the start of one, without its end.</summary>
    private static bool StartsKnownMarker(ReadOnlySpan<char> head, string[] markers)
    {
        foreach (var marker in markers)
        {
            if (marker.Length > head.Length && marker.AsSpan().StartsWith(head, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// <see cref="Redact"/> that also rewrites every run of at least
    /// <see cref="FragmentLength"/> consecutive characters of a value, in any
    /// case and with its whitespace runs collapsed, and every base64 run that
    /// decodes to text holding a value or a fragment. Whole values also match
    /// JSON Unicode escapes of ASCII letters and digits. For raw engine text, such
    /// as an error that quotes a value cut short.
    /// </summary>
    public string RedactFragments(string text)
    {
        return _pattern is null ? text : MapPieces(RedactPlainFragments(text), RewriteEncoded);
    }

    private string RedactPlainFragments(string text)
    {
        // Fragment scans also cover ASCII letters and digits explicitly escaped by a JSON producer.
        // Keep the stream redactor's ordinary pattern and buffering contract unchanged.
        var redacted = text.Contains("\\u", StringComparison.OrdinalIgnoreCase)
            ? MapPieces(text, piece => Rewrite(piece, _fragmentPattern!.Value))
            : Redact(text);
        return _fragments.Empty ? redacted : MapPieces(redacted, RewriteFragments);
    }

    private static Pattern ValuePattern(string value, bool unicodeEscapes = false)
    {
        var trimmable = new StringInfo(value.Trim()).LengthInTextElements >= Secret.MinLength;
        var pieces = Regex.Split(value, @"(\s+)", RegexOptions.None, MatchTimeout);
        return Concat(
            pieces.Select(
                (piece, index) =>
                {
                    var run = index % 2 == 1;
                    if (run && pieces[index - 1].Length > 0 && pieces[index + 1].Length > 0)
                    {
                        return WhitespaceRun(piece);
                    }

                    var written = Concat(
                        piece.EnumerateRunes().Select(rune => Character(rune.ToString(), unicodeEscapes))
                    );
                    return run && trimmable ? new Pattern("(?:" + written.Source + ")?", written.MaxLength) : written;
                }
            )
        );
    }

    private static Pattern WhitespaceRun(string run)
    {
        var spelled = new[] { " " }
            .Concat(run.Select(ch => ch.ToString()))
            .Distinct(StringComparer.Ordinal)
            .SelectMany(Spellings)
            .Where(spelling => !(spelling.Length == 1 && char.IsWhiteSpace(spelling[0])));
        var one = Alternation(new[] { new Pattern(@"\s", 1) }.Concat(Distinct(spelled).Select(Exact)));
        return new Pattern(
            one.Source + "{1," + run.Length.ToString(CultureInfo.InvariantCulture) + "}",
            one.MaxLength * run.Length
        );
    }

    private static Pattern Character(string ch, bool unicodeEscapes)
    {
        if (CharacterPatterns.TryGetValue((ch, unicodeEscapes), out var kept))
        {
            return kept;
        }

        var forms = CaseForms(ch);
        var single = forms
            .Where(form => form.EnumerateRunes().Count() == 1)
            .SelectMany(form => Spellings(form, unicodeEscapes));
        var expanded = forms
            .Where(form => form.EnumerateRunes().Count() > 1)
            .Select(form =>
                Concat(
                    form.EnumerateRunes()
                        .Select(part => Alternation(Distinct(Spellings(part.ToString(), unicodeEscapes)).Select(Exact)))
                )
            );
        var pattern = Alternation(Distinct(single).Select(Exact).Concat(expanded));
        if (CharacterPatterns.Count < CharacterCacheLimit)
        {
            CharacterPatterns.TryAdd((ch, unicodeEscapes), pattern);
        }

        return pattern;
    }

    /// <summary>The source matching a value, and the most text one match of it can span.</summary>
    private readonly record struct Pattern(string Source, int MaxLength);

    /// <summary>The text matched literally.</summary>
    private static Pattern Exact(string text) => new(Regex.Escape(text), text.Length);

    /// <summary>The parts one after another.</summary>
    private static Pattern Concat(IEnumerable<Pattern> parts)
    {
        var all = parts.ToList();
        return new Pattern(string.Concat(all.Select(part => part.Source)), all.Sum(part => part.MaxLength));
    }

    private static List<string> CaseForms(string ch)
    {
        var forms = new List<string> { ch, ch.ToUpperInvariant(), ch.ToLowerInvariant() };
        if (ch is "ß" or "ẞ")
        {
            forms.Add("SS");
        }

        if (ch is "Σ" or "σ" or "ς")
        {
            forms.AddRange(["Σ", "σ", "ς"]);
        }

        foreach (var culture in CaseCultures)
        {
            forms.Add(ch.ToUpper(culture));
            forms.Add(ch.ToLower(culture));
        }

        return forms.Distinct(StringComparer.Ordinal).ToList();
    }

    /// <summary>The options as one alternation, longest first, so a spelling is never cut short by one it starts with.</summary>
    private static Pattern Alternation(IEnumerable<Pattern> options)
    {
        var sorted = options.OrderByDescending(option => option.MaxLength).ToList();
        return sorted.Count == 1
            ? sorted[0]
            : new Pattern("(?:" + string.Join('|', sorted.Select(option => option.Source)) + ")", sorted[0].MaxLength);
    }

    private static IEnumerable<string> Distinct(IEnumerable<string> spellings)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var spelling in spellings)
        {
            // The IgnoreCase flag does not match a final sigma through its capital, so the two stay apart.
            if (seen.Add(string.Concat(spelling.Select(unit => unit == 'ς' ? unit : char.ToUpperInvariant(unit)))))
            {
                yield return spelling;
            }
        }
    }

    /// <summary>
    /// The spellings one character has in captured text: as is, as JSON
    /// escapes it (once and inside another JSON string), as an HTML character
    /// reference, and percent-encoded. ASCII letters and digits have one.
    /// </summary>
    private static List<string> Spellings(string ch) => Spellings(ch, unicodeEscapes: false);

    private static List<string> Spellings(string ch, bool unicodeEscapes)
    {
        if (ch.Length == 1 && char.IsAsciiLetterOrDigit(ch[0]))
        {
            return unicodeEscapes ? [ch, UnicodeEscape(ch), JsonEscape(UnicodeEscape(ch))] : [ch];
        }

        var inJson = new List<string> { JsonEscape(ch), UnicodeEscape(ch) };
        if (ch == "/")
        {
            inJson.Add("\\/");
        }

        var codePoint = char.ConvertToUtf32(ch, 0);
        var decimalText = codePoint.ToString(CultureInfo.InvariantCulture);
        var spellings = new List<string> { ch };
        spellings.AddRange(inJson);
        spellings.AddRange(inJson.Select(JsonEscape));
        switch (ch)
        {
            case "&":
                spellings.Add("&amp;");
                break;
            case "<":
                spellings.Add("&lt;");
                break;
            case ">":
                spellings.Add("&gt;");
                break;
            case "\"":
                spellings.Add("&quot;");
                spellings.Add("\"\"");
                break;
            case "'":
                spellings.Add("&apos;");
                break;
            case " ":
                spellings.Add("+");
                break;
        }

        spellings.Add("&#" + decimalText + ";");
        spellings.Add("&#" + decimalText.PadLeft(3, '0') + ";");
        spellings.Add("&#x" + codePoint.ToString("x", CultureInfo.InvariantCulture) + ";");
        spellings.Add(
            string.Concat(Encoding.UTF8.GetBytes(ch).Select(b => "%" + b.ToString("x2", CultureInfo.InvariantCulture)))
        );
        return spellings.Distinct(StringComparer.Ordinal).ToList();
    }

    private static string JsonEscape(string text)
    {
        var builder = new StringBuilder();
        foreach (var ch in text)
        {
            builder.Append(
                ch switch
                {
                    '"' => "\\\"",
                    '\\' => "\\\\",
                    '\n' => "\\n",
                    '\r' => "\\r",
                    '\t' => "\\t",
                    '\b' => "\\b",
                    '\f' => "\\f",
                    < ' ' => "\\u" + ((int)ch).ToString("x4", CultureInfo.InvariantCulture),
                    _ => ch.ToString(),
                }
            );
        }

        return builder.ToString();
    }

    private static string UnicodeEscape(string ch)
    {
        return string.Concat(ch.Select(unit => "\\u" + ((int)unit).ToString("x4", CultureInfo.InvariantCulture)));
    }

    /// <summary>
    /// A text as a cut or a fragment of a value is compared: each UTF-16 unit
    /// in one case (<c>ſ</c>, <c>S</c>, and <c>s</c> agree, and so do <c>İ</c>
    /// and <c>i</c>), and each whitespace run read as one space, as an engine
    /// that collapses whitespace shows it. A stretch of the key maps back to
    /// the text through <see cref="Reading.At"/>.
    /// </summary>
    private static Reading ReadingKey(string text)
    {
        var units = new char[text.Length];
        List<int>? breaks = null;
        var length = 0;
        for (var index = 0; index < text.Length; index++)
        {
            var unit = text[index];
            if (!IsWhitespace(unit))
            {
                units[length++] = FoldCase(unit);
                continue;
            }

            var end = index + 1;
            while (end < text.Length && IsWhitespace(text[end]))
            {
                end++;
            }

            units[length++] = ' ';
            if (end - index > 1 || unit != ' ')
            {
                // Where the stretch after a collapsed run starts, in the key and in the text.
                (breaks ??= []).Add(length);
                breaks.Add(end);
            }

            index = end - 1;
        }

        return new Reading(units, length, breaks?.ToArray() ?? []);
    }

    private static char FoldCase(char unit)
    {
        var upper = char.ToUpperInvariant(unit);
        return upper == '\u0130' ? 'i' : char.ToLowerInvariant(upper);
    }

    /// <summary>Whether a UTF-16 unit is whitespace a reader collapses.</summary>
    private static bool IsWhitespace(char unit)
    {
        return unit
            is ' '
                or (>= '\t' and <= '\r')
                or '\u00a0'
                or '\u1680'
                or (>= '\u2000' and <= '\u200a')
                or '\u2028'
                or '\u2029'
                or '\u202f'
                or '\u205f'
                or '\u3000'
                or '\ufeff';
    }

    private string MapPieces(string text, Func<string, string> rewrite)
    {
        if (!text.Contains(MarkerOpen, StringComparison.Ordinal))
        {
            return rewrite(text);
        }

        var pieces = _known!.Split(text);
        if (pieces.Length == 1)
        {
            return rewrite(text);
        }

        var builder = new StringBuilder(text.Length);
        for (var index = 0; index < pieces.Length; index++)
        {
            builder.Append(index % 2 == 1 ? pieces[index] : rewrite(pieces[index]));
        }

        return builder.ToString();
    }

    private string Rewrite(string text)
    {
        return Rewrite(text, _pattern!);
    }

    private string Rewrite(string text, Regex pattern)
    {
        return pattern.Replace(text, match =>
        {
            for (var group = 1; group < match.Groups.Count && group <= _markers.Length; group++)
            {
                if (match.Groups[group].Success)
                {
                    return _markers[group - 1];
                }
            }

            return "";
        });
    }

    private string RewriteFragments(string text)
    {
        // The key is never longer than the text, so a text shorter than a window holds none.
        if (_fragments.Empty || text.Length < FragmentLength)
        {
            return text;
        }

        var reading = ReadingKey(text);
        var key = reading.Span;
        StringBuilder? builder = null;
        var kept = 0;
        for (var start = _fragments.Next(key, 0); start != -1; )
        {
            var owner = _fragments.OwnerAt(key, start);
            var end = start + FragmentLength;
            while (end < key.Length && _fragments.OwnerAt(key, end + 1 - FragmentLength) >= 0)
            {
                end++;
            }

            // A whitespace run at either end stays outside the marker, and the scan resumes on it.
            var from = key[start] == ' ' ? start + 1 : start;
            var to = key[end - 1] == ' ' ? end - 1 : end;
            builder ??= new StringBuilder(text.Length);
            builder.Append(text, kept, reading.At(from) - kept).Append(_markers[owner]);
            kept = reading.At(to);
            start = _fragments.Next(key, to);
        }

        return builder?.Append(text, kept, text.Length - kept).ToString() ?? text;
    }

    /// <summary>
    /// Rewrites every base64 run whose decoded text holds a value, whole or a
    /// fragment, as that value's marker. An encoder spreads a value's bytes over
    /// the characters around it, so no plain-text spelling matches the run.
    /// </summary>
    private string RewriteEncoded(string text)
    {
        // Words and ids repeat across a text, and a run's marker depends on the run alone, so each distinct run is decoded once.
        var decoded = new Dictionary<string, string>(StringComparer.Ordinal);
        return EncodedRun.Replace(text, match =>
        {
            if (!decoded.TryGetValue(match.Value, out var rewritten))
            {
                rewritten = EncodedMarker(match.Value) ?? match.Value;
                decoded[match.Value] = rewritten;
            }

            return rewritten;
        });
    }

    /// <summary>
    /// The marker of the first value a run decodes to text holding. The run can
    /// start with text the encoding does not (a URL path, a cookie prefix), so
    /// it is decoded from each of the four offsets a base64 group can start at.
    /// A marker the decoded text already holds is page text, not a value, so
    /// only the text between such markers is read. An offset that leaves too
    /// little of the run to decode to <c>_shortest</c> units, the fewest any
    /// occurrence or fragment spans, is not decoded.
    /// </summary>
    private string? EncodedMarker(string run)
    {
        var base64 = run.Replace('-', '+').Replace('_', '/').TrimEnd('=');
        for (var offset = 0; offset < 4 && offset < base64.Length; offset++)
        {
            // Four base64 characters decode to at most three bytes, and UTF-8 decodes a byte to at most one UTF-16 unit.
            if ((base64.Length - offset) * 3 / 4.0 < _shortest)
            {
                break;
            }

            var pieces = _known!.Split(DecodeBase64(base64[offset..]));
            for (var index = 0; index < pieces.Length; index += 2)
            {
                var marker = _known.Match(RedactPlainFragments(pieces[index]));
                if (marker.Success)
                {
                    return marker.Value;
                }
            }
        }

        return null;
    }

    /// <summary>Decodes unpadded base64 as UTF-8, dropping a trailing character that cannot complete a byte.</summary>
    private static string DecodeBase64(string base64)
    {
        var usable = base64.Length - (base64.Length % 4 == 1 ? 1 : 0);
        var padded = base64[..usable].PadRight((usable + 3) / 4 * 4, '=');
        var bytes = new byte[padded.Length / 4 * 3];
        return Convert.TryFromBase64String(padded, bytes, out var written)
            ? Encoding.UTF8.GetString(bytes, 0, written)
            : "";
    }

    /// <summary>The multiplier of the polynomial hash <see cref="Fragments"/> keeps of each window.</summary>
    private const int WindowHashBase = 31;

    /// <summary>Bits of a window hash the filter keeps: 2^16 bits, 8 KB per ledger.</summary>
    private const int WindowFilterBits = 16;

    /// <summary><see cref="WindowHashBase"/> to the power <c>FragmentLength - 1</c>, mod 2^32: what the unit leaving a rolled window weighs.</summary>
    private static readonly int WindowHashLead = Enumerable
        .Range(0, FragmentLength - 1)
        .Aggregate(1, (power, _) => unchecked(power * WindowHashBase));

    /// <summary>The hash of the window of <paramref name="key"/> at <paramref name="start"/>, as <see cref="Fragments"/> rolls it.</summary>
    private static int WindowHash(ReadOnlySpan<char> key, int start)
    {
        var hash = 0;
        for (var index = start; index < start + FragmentLength; index++)
        {
            hash = unchecked(hash * WindowHashBase + key[index]);
        }

        return hash;
    }

    /// <summary>A window hash's bit in the <see cref="Fragments"/> filter. Mixed first: the last units of a window move only the low bits of its hash, and the slot takes the high ones.</summary>
    private static int FilterSlot(int hash)
    {
        return (int)(unchecked((uint)hash * 0x9e3779b1u) >> (32 - WindowFilterBits));
    }

    /// <summary>
    /// Every run of <see cref="FragmentLength"/> characters of every value, mapped to the index of the first value
    /// holding it; values come longest first, so a run shared by two belongs to the longer. A value
    /// <c>wholeOnly</c> names owns no run. Each owned run also sets a bit in a filter keyed by its rolling hash, so
    /// only a window whose bit is set is sliced and looked up. A hash collision costs one lookup and never decides a match.
    /// </summary>
    private sealed class Fragments
    {
        private readonly Dictionary<string, int> _owners = new(StringComparer.Ordinal);
        private readonly uint[] _filter = new uint[1 << (WindowFilterBits - 5)];

        public Fragments(IReadOnlyList<string> values, Func<int, bool> wholeOnly)
        {
            for (var index = 0; index < values.Count; index++)
            {
                if (wholeOnly(index))
                {
                    continue;
                }

                var value = values[index];
                for (var start = 0; start + FragmentLength <= value.Length; start++)
                {
                    if (_owners.TryAdd(value.Substring(start, FragmentLength), index))
                    {
                        var slot = FilterSlot(WindowHash(value, start));
                        _filter[slot >> 5] |= 1u << (slot & 31);
                    }
                }
            }
        }

        /// <summary>Whether no value owns a run.</summary>
        public bool Empty => _owners.Count == 0;

        /// <summary>The index of the value owning the window of <paramref name="key"/> at <paramref name="start"/>, or -1.</summary>
        public int OwnerAt(ReadOnlySpan<char> key, int start)
        {
            return
                Passes(WindowHash(key, start))
                && _owners
                    .GetAlternateLookup<ReadOnlySpan<char>>()
                    .TryGetValue(key.Slice(start, FragmentLength), out var owner)
                ? owner
                : -1;
        }

        /// <summary>The first index from <paramref name="from"/> on whose window of <paramref name="key"/> a value owns, or -1 when none does.</summary>
        public int Next(ReadOnlySpan<char> key, int from)
        {
            var last = key.Length - FragmentLength;
            if (from > last)
            {
                return -1;
            }

            var owners = _owners.GetAlternateLookup<ReadOnlySpan<char>>();
            var hash = WindowHash(key, from);
            for (var start = from; ; start++)
            {
                if (Passes(hash) && owners.ContainsKey(key.Slice(start, FragmentLength)))
                {
                    return start;
                }

                if (start == last)
                {
                    return -1;
                }

                hash = unchecked((hash - (key[start] * WindowHashLead)) * WindowHashBase + key[start + FragmentLength]);
            }
        }

        /// <summary>Whether a window of this hash may be owned.</summary>
        private bool Passes(int hash)
        {
            var slot = FilterSlot(hash);
            return (_filter[slot >> 5] & (1u << (slot & 31))) != 0;
        }
    }

    /// <summary>A text as <see cref="ReadingKey"/> reads it, and where each of its units starts in the text.</summary>
    private readonly record struct Reading(char[] Key, int Length, int[] Breaks)
    {
        public ReadOnlySpan<char> Span => Key.AsSpan(0, Length);

        /// <summary>The index in the text of the unit of the key at <paramref name="index"/>; the key's length maps to the text's.</summary>
        public int At(int index)
        {
            // The last stretch starting at or before the index; before the first run the key and the text agree.
            int low = -1,
                high = Breaks.Length / 2 - 1;
            while (low < high)
            {
                var middle = (low + high + 1) >> 1;
                if (Breaks[2 * middle] <= index)
                {
                    low = middle;
                }
                else
                {
                    high = middle - 1;
                }
            }

            return low == -1 ? index : Breaks[2 * low + 1] + index - Breaks[2 * low];
        }
    }
}

/// <summary>
/// Redaction for text that arrives in pieces, as a stream writes it, so a value split across two writes is still
/// caught. Each <c>Push</c> returns what is safe to pass on and holds back the rest: the tail a later piece could
/// complete into a value or a <c>&lt;secret:name&gt;</c> marker, as <see cref="Redactor.HoldFrom"/> measures it.
/// Bytes are decoded as UTF-8 with a character split across pieces kept whole. <c>Flush</c> releases what is held,
/// redacted, when the stream ends. The pieces together redact to exactly what the whole text would.
/// </summary>
internal sealed class StreamRedactor(Func<Redactor> current)
{
    /// <summary>A redactor over one fixed ledger.</summary>
    public StreamRedactor(Redactor ledger)
        : this(() => ledger) { }

    /// <summary>A redactor over a ledger that learns values while the stream is open (upstream passes its <c>SecretLedger</c>).</summary>
    public StreamRedactor(SecretLedger ledger)
        : this(() => ledger.Current) { }

    private readonly Decoder _decoder = Encoding.UTF8.GetDecoder();
    private string _held = "";

    /// <summary>Redacts and returns what <paramref name="chunk"/> completes; the rest waits for the next piece or <see cref="Flush"/>.</summary>
    public string Push(string chunk)
    {
        ArgumentNullException.ThrowIfNull(chunk);
        if (chunk.Length == 0)
        {
            return "";
        }

        // A character left unfinished by an earlier piece is released before the string passes it.
        return PushText(DecoderEnd() + chunk);
    }

    /// <summary>Redacts and returns what the bytes complete, decoded as UTF-8; the rest waits for the next piece or <see cref="Flush"/>.</summary>
    public string Push(ReadOnlySpan<byte> chunk)
    {
        if (chunk.Length == 0)
        {
            return "";
        }

        var chars = new char[Encoding.UTF8.GetMaxCharCount(chunk.Length)];
        var count = _decoder.GetChars(chunk, chars, flush: false);
        return PushText(new string(chars, 0, count));
    }

    /// <summary>Redacts and returns whatever is held, an unfinished character included; nothing more will follow.</summary>
    public string Flush()
    {
        var text = _held + DecoderEnd();
        _held = "";
        return current().Redact(text);
    }

    /// <summary>
    /// <see cref="Flush"/> for a stream cut short where it stops, when what would have followed is never read: what is
    /// held passes through <see cref="Redactor.RedactCut"/>, so a value the stop fell inside is masked by the part of
    /// it the text shows (upstream's <c>flushCut</c>).
    /// </summary>
    public string FlushCut()
    {
        var text = _held + DecoderEnd();
        _held = "";
        return current().RedactCut(text);
    }

    /// <summary>What the decoder holds of an unfinished character, as the replacement character (upstream's <c>decoder.end()</c>).</summary>
    private string DecoderEnd()
    {
        var chars = new char[Encoding.UTF8.GetMaxCharCount(4)];
        var count = _decoder.GetChars([], chars, flush: true);
        return new string(chars, 0, count);
    }

    private string PushText(string chunk)
    {
        var text = _held + chunk;
        var redactor = current();
        var cut = redactor.HoldFrom(text);
        _held = text[cut..];
        return redactor.Redact(text[..cut]);
    }
}

/// <summary>
/// Every secret value this process knows: the secrets of each config a session loaded. What the server returns
/// or logs passes through <see cref="Redact"/> before it leaves, so a value in an error message or a log line
/// reaches the client and the operator by its name.
/// </summary>
internal sealed class SecretLedger
{
    private readonly object _gate = new();
    private readonly List<Secret> _secrets = [];
    private Redactor _redactor = Redactor.None;

    /// <summary>Registers secrets; one registered already is kept once.</summary>
    public void Add(IEnumerable<Secret> secrets)
    {
        ArgumentNullException.ThrowIfNull(secrets);
        lock (_gate)
        {
            var before = _secrets.Count;
            foreach (var secret in secrets)
            {
                if (!_secrets.Any(known => known.Name == secret.Name && known.Value == secret.Value))
                {
                    _secrets.Add(secret);
                }
            }

            if (_secrets.Count != before)
            {
                _redactor = Redactor.For(_secrets);
            }
        }
    }

    /// <summary>The redactor over every secret registered so far.</summary>
    internal Redactor Current
    {
        get
        {
            lock (_gate)
            {
                return _redactor;
            }
        }
    }

    /// <summary>The text with every known secret value replaced by its marker.</summary>
    public string Redact(string text)
    {
        Redactor redactor;
        lock (_gate)
        {
            redactor = _redactor;
        }

        return redactor.Redact(text);
    }
}
