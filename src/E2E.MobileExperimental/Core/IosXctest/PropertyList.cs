// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using E2E.Mobile;

namespace E2E.MobileExperimental.Core.IosXctest;

// .NET-only: what upstream reads with the `plist` crate. XML and binary lists go to `E2E.Mobile`'s reader, which is linked
// here; `simctl listapps` answers in the old ASCII form, which is read here.

/// <summary>A value is a string, a double, a bool, bytes, a date, a list, or a dictionary by key.</summary>
internal static class PropertyList
{
    public static object? Read(byte[] data)
    {
        if (data.AsSpan().StartsWith("bplist00"u8))
        {
            return Plist.ParsePlist(data);
        }

        var text = Encoding.UTF8.GetString(data).TrimStart('\uFEFF').TrimStart();
        if (text.StartsWith('<') && !text.StartsWith("<*", StringComparison.Ordinal))
        {
            return Plist.ParsePlist(data);
        }

        try
        {
            var reader = new AsciiReader(text);
            var value = reader.Value();
            return reader.AtEnd() ? value : null;
        }
        catch (Exception error) when (error is FormatException or InsufficientExecutionStackException)
        {
            return null;
        }
    }

    /// <summary>Null when the file cannot be read, or is no property list.</summary>
    public static object? ReadFile(string path)
    {
        try
        {
            return Read(File.ReadAllBytes(path));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>The old NeXTSTEP form: <c>{ key = value; }</c>, <c>( one, two )</c>, and quoted or bare strings.</summary>
    private sealed class AsciiReader(string text)
    {
        private int _at;

        public bool AtEnd()
        {
            Skip();
            return _at == text.Length;
        }

        public object Value()
        {
            RuntimeHelpers.EnsureSufficientExecutionStack();
            Skip();
            return Peek() switch
            {
                '{' => Dictionary(),
                '(' => List(),
                '<' => Data(),
                _ => Text(),
            };
        }

        private Dictionary<string, object> Dictionary()
        {
            _at++;
            var dictionary = new Dictionary<string, object>(StringComparer.Ordinal);
            while (!Took('}'))
            {
                var key = Text();
                Expect('=');
                dictionary[key] = Value();
                Expect(';');
            }

            return dictionary;
        }

        private List<object> List()
        {
            _at++;
            var list = new List<object>();
            while (!Took(')'))
            {
                list.Add(Value());
                if (!Took(','))
                {
                    Expect(')');
                    break;
                }
            }

            return list;
        }

        private byte[] Data()
        {
            var end = text.IndexOf('>', ++_at);
            if (end < 0)
            {
                throw new FormatException("data with no end");
            }

            var hex = string.Concat(text[_at..end].Where(character => !char.IsWhiteSpace(character)));
            _at = end + 1;
            return Convert.FromHexString(hex);
        }

        private string Text()
        {
            Skip();
            if (Peek() != '"')
            {
                var start = _at;
                while (_at < text.Length && (char.IsAsciiLetterOrDigit(text[_at]) || "_$+/:.-".Contains(text[_at])))
                {
                    _at++;
                }

                return _at > start ? text[start.._at] : throw new FormatException("a string is missing");
            }

            var quoted = new StringBuilder();
            for (_at++; Peek() != '"'; _at++)
            {
                if (Peek() != '\\')
                {
                    quoted.Append(Peek());
                    continue;
                }

                _at++;
                var escaped = Peek();
                if (escaped is 'U' or 'u' && _at + 4 < text.Length)
                {
                    quoted.Append(
                        (char)
                            ushort.Parse(
                                text.AsSpan(_at + 1, 4),
                                NumberStyles.AllowHexSpecifier,
                                CultureInfo.InvariantCulture
                            )
                    );
                    _at += 4;
                    continue;
                }

                quoted.Append(
                    escaped switch
                    {
                        'n' => '\n',
                        't' => '\t',
                        'r' => '\r',
                        _ => escaped,
                    }
                );
            }

            _at++;
            return quoted.ToString();
        }

        private char Peek() => _at < text.Length ? text[_at] : throw new FormatException("the list ends early");

        private bool Took(char wanted)
        {
            Skip();
            if (Peek() != wanted)
            {
                return false;
            }

            _at++;
            return true;
        }

        private void Expect(char wanted)
        {
            if (!Took(wanted))
            {
                throw new FormatException($"'{wanted}' is missing");
            }
        }

        private void Skip()
        {
            while (_at < text.Length)
            {
                if (char.IsWhiteSpace(text[_at]))
                {
                    _at++;
                }
                else if (text.AsSpan(_at).StartsWith("//", StringComparison.Ordinal))
                {
                    var end = text.IndexOf('\n', _at);
                    _at = end < 0 ? text.Length : end + 1;
                }
                else if (text.AsSpan(_at).StartsWith("/*", StringComparison.Ordinal))
                {
                    var end = text.IndexOf("*/", _at + 2, StringComparison.Ordinal);
                    _at = end < 0 ? text.Length : end + 2;
                }
                else
                {
                    return;
                }
            }
        }
    }
}
