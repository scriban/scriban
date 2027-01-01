// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

#nullable enable

using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using Scriban.Parsing;
using Scriban.Runtime;
using Scriban.Syntax;

namespace Scriban.Functions
{
    /// <summary>
    /// String functions available through the builtin object 'string`.
    /// </summary>
#if SCRIBAN_PUBLIC
    public
#else
    internal
#endif
    class StringFunctions : ScriptObject
    {
        [ThreadStatic] private static StringBuilder? _tlsBuilder;

        private static StringBuilder GetTempStringBuilder()
        {
            var builder = _tlsBuilder;
            if (builder is null) builder = _tlsBuilder = new StringBuilder(1024);
            return builder;
        }

        private static void ReleaseBuilder(StringBuilder builder) => builder.Length = 0;

        /// <summary>
        /// Initializes a new instance of the <see cref="StringFunctions"/> class.
        /// </summary>
        public StringFunctions()
        {
            // Override the imported `escape` function to verify LimitToString with the TemplateContext
            SetValue("escape", DynamicCustomFunction.Create(new Func<TemplateContext, string?, string?>(EscapeWithLimit)), true);
        }

        private static string? EscapeWithLimit(TemplateContext context, string? text)
        {
            if (text is not null && context.LimitToString > 0 && (long)text.Length * 4 > context.LimitToString)
            {
                VerifyResultStringLength(context, GetEscapedLength(text));
            }
            return Escape(text);
        }

        private static long GetEscapedLength(string text)
        {
            long length = text.Length;
            foreach (var c in text)
            {
                if (c < 32 || c == '"' || c == '\\')
                {
                    // See Escape: `\x` + 2 hex digits for control characters without a short escape, otherwise 2 characters
                    length += c switch
                    {
                        '"' or '\\' or '\a' or '\b' or '\t' or '\r' or '\v' or '\f' or '\n' => 1,
                        _ => 3
                    };
                }
            }
            return length;
        }

        /// <summary>
        /// Escapes a string with escape characters.
        /// </summary>
        /// <param name="text">The input string</param>
        /// <returns>The two strings concatenated</returns>
        /// <remarks>
        /// ```scriban-html
        /// {{ "Hel\tlo\n\"W\\orld" | string.escape }}
        /// ```
        /// ```html
        /// Hel\tlo\n\"W\\orld
        /// ```
        /// </remarks>
        public static string? Escape(string? text)
        {
            if (text is null) return text;
            StringBuilder? builder = null;
            for (int i = 0; i < text.Length; i++)
            {
                var c = text[i];
                if (c < 32 || c == '"' || c == '\\')
                {
                    string appendText;
                    switch (c)
                    {
                        case '"':
                            appendText = @"\""";
                            break;
                        case '\\':
                            appendText = @"\\";
                            break;
                        /*case '{':
                            appendText = @"\{";
                            break;*/
                        case '\a':
                            appendText = @"\a";
                            break;
                        case '\b':
                            appendText = @"\b";
                            break;
                        case '\t':
                            appendText = @"\t";
                            break;
                        case '\r':
                            appendText = @"\r";
                            break;
                        case '\v':
                            appendText = @"\v";
                            break;
                        case '\f':
                            appendText = @"\f";
                            break;
                        case '\n':
                            appendText = @"\n";
                            break;
                        default:
                            appendText = @$"\x{(int)c:x2}";
                            break;
                    }

                    if (builder is null)
                    {
                        builder = new StringBuilder(text.Length + 10);
                        if (i > 0) builder.Append(text, 0, i);
                    }

                    builder.Append(appendText);
                }
                else if (builder is not null)
                {
                    // TODO: could be more optimized by adding range
                    builder.Append(c);
                }
            }

            return builder is not null ? builder.ToString() : text;
        }

        [ScriptMemberIgnore]
        public static string Append(string? text, string? with)
        {
            return (text ?? string.Empty) + (with ?? string.Empty);
        }

        /// <summary>
        /// Concatenates two strings
        /// </summary>
        /// <param name="context">The template context</param>
        /// <param name="text">The input string</param>
        /// <param name="with">The text to append</param>
        /// <returns>The two strings concatenated</returns>
        /// <remarks>
        /// ```scriban-html
        /// {{ "Hello" | string.append " World" }}
        /// ```
        /// ```html
        /// Hello World
        /// ```
        /// </remarks>
        public static string Append(TemplateContext context, string? text, string? with)
        {
            var t = text ?? string.Empty;
            var w = with ?? string.Empty;
            VerifyResultStringLength(context, (long)t.Length + w.Length);
            return t + w;
        }

        /// <summary>
        /// Converts the first character of the passed string to an upper case character.
        /// The conversion does not depend on the current culture: `i` becomes `I` also in the Turkish and Azerbaijani cultures, and the dotless i (U+0131) becomes `I`.
        /// </summary>
        /// <param name="text">The input string</param>
        /// <returns>The capitalized input string</returns>
        /// <remarks>
        /// ```scriban-html
        /// {{ "test" | string.capitalize }}
        /// ```
        /// ```html
        /// Test
        /// ```
        /// </remarks>
        public static string Capitalize(string? text)
        {
            if (text is null || string.IsNullOrEmpty(text) || char.IsUpper(text[0]))
            {
                return text ?? string.Empty;
            }

            var builder = GetTempStringBuilder();
            try
            {
                builder.Append(ToUpperCultureIndependent(text[0]));
                if (text.Length > 1)
                {
                    builder.Append(text, 1, text.Length - 1);
                }
                return builder.ToString();
            }
            finally
            {
                ReleaseBuilder(builder);
            }
        }

        /// <summary>
        /// Converts the first character of each word in the passed string to an upper case character.
        /// The conversion does not depend on the current culture: `i` becomes `I` also in the Turkish and Azerbaijani cultures, and the dotless i (U+0131) becomes `I`.
        /// </summary>
        /// <param name="text">The input string</param>
        /// <returns>The capitalized input string</returns>
        /// <remarks>
        /// ```scriban-html
        /// {{ "This is easy" | string.capitalizewords }}
        /// ```
        /// ```html
        /// This Is Easy
        /// ```
        /// </remarks>
        public static string Capitalizewords(string? text)
        {
            if (text is null || text.Length == 0)
            {
                return string.Empty;
            }

            var builder = GetTempStringBuilder();
            try
            {
                var previousSpace = true;
                for (int i = 0; i < text.Length; i++)
                {
                    var c = text[i];
                    if (char.IsWhiteSpace(c))
                    {
                        previousSpace = true;
                    }
                    else if (previousSpace && char.IsLetter(c))
                    {
                        c = ToUpperCultureIndependent(c);
                        previousSpace = false;
                    }
                    builder.Append(c);
                }
                return builder.ToString();
            }
            finally
            {
                ReleaseBuilder(builder);
            }
        }

        /// <summary>
        /// The casing of a culture without the Turkic i rules, used to upper-case independently of the current culture.
        /// <see cref="char.ToUpperInvariant(char)"/> is not enough: it leaves the dotless i (U+0131) unchanged, and with NLS
        /// also characters such as the final sigma or the long s, which every named culture converts.
        /// It is <c>null</c> when named cultures are not available (invariant globalization mode).
        /// </summary>
        private static readonly TextInfo? _nonTurkicTextInfo = GetNonTurkicTextInfo();

        private static TextInfo? GetNonTurkicTextInfo()
        {
            try
            {
                return CultureInfo.GetCultureInfo("en-US").TextInfo;
            }
            catch (CultureNotFoundException)
            {
                return null;
            }
        }

        /// <summary>
        /// Converts a character to upper case independently of the current culture, as every culture
        /// except the Turkish and Azerbaijani ones does: the dotless i (U+0131) also becomes `I`.
        /// </summary>
        private static char ToUpperCultureIndependent(char c) => c == '\u0131' ? 'I' : _nonTurkicTextInfo?.ToUpper(c) ?? char.ToUpperInvariant(c);

        /// <summary>
        /// Returns a boolean indicating whether the input string contains the specified string `value`.
        /// </summary>
        /// <param name="text">The input string</param>
        /// <param name="value">The string to look for</param>
        /// <returns><c>true</c> if `text` contains the string `value`</returns>
        /// <remarks>
        /// ```scriban-html
        /// {{ "This is easy" | string.contains "easy" }}
        /// ```
        /// ```html
        /// true
        /// ```
        /// </remarks>
        public static bool Contains(string? text, string? value)
        {
            if (text is null || text.Length == 0 || value is null || value.Length == 0)
            {
                return false;
            }
            return text.Contains(value);
        }

        /// <summary>
        /// Returns a boolean indicating whether the input string is an empty string.
        /// </summary>
        /// <param name="text">The input string</param>
        /// <returns><c>true</c> if `text` is an empty string</returns>
        /// <remarks>
        /// ```scriban-html
        /// {{ "" | string.empty }}
        /// ```
        /// ```html
        /// true
        /// ```
        /// </remarks>
        public static bool Empty(string? text)
        {
            return string.IsNullOrEmpty(text);
        }

        /// <summary>
        /// Returns a boolean indicating whether the input string is empty or contains only whitespace characters.
        /// </summary>
        /// <param name="text">The input string</param>
        /// <returns><c>true</c> if `text` is empty string or contains only whitespace characters</returns>
        /// <remarks>
        /// ```scriban-html
        /// {{ "" | string.whitespace }}
        /// ```
        /// ```html
        /// true
        /// ```
        /// </remarks>
        public static bool Whitespace(string? text)
        {
            return string.IsNullOrWhiteSpace(text);
        }

        /// <summary>
        /// Converts the string to lower case.
        /// </summary>
        /// <param name="text">The input string</param>
        /// <returns>The input string lower case</returns>
        /// <remarks>
        /// ```scriban-html
        /// {{ "TeSt" | string.downcase }}
        /// ```
        /// ```html
        /// test
        /// ```
        /// </remarks>
        public static string? Downcase(string? text)
        {
            return text?.ToLowerInvariant();
        }

        /// <summary>
        /// Returns a boolean indicating whether the input string ends with the specified string `value`.
        /// The comparison is ordinal: case-sensitive and independent of the current culture.
        /// </summary>
        /// <param name="text">The input string</param>
        /// <param name="value">The string to look for</param>
        /// <returns><c>true</c> if `text` ends with the specified string `value`</returns>
        /// <remarks>
        /// ```scriban-html
        /// {{ "This is easy" | string.ends_with "easy" }}
        /// ```
        /// ```html
        /// true
        /// ```
        /// </remarks>
        public static bool EndsWith(string? text, string? value)
        {
            if (value is null || value.Length == 0 || text is null || text.Length == 0)
            {
                return false;
            }

            return text.EndsWith(value, StringComparison.Ordinal);
        }

        /// <summary>
        /// Returns a boolean indicating whether the input string is equal to specified string 'value'. Comparison is case insensitive.
        /// </summary>
        /// <param name="text">The input string</param>
        /// <param name="value">The string to compare</param>
        /// <returns><c>true</c> if `text` is equal to string `value`, ignoring case</returns>
        /// <remarks>
        /// ```scriban-html
        /// {{ "Scriban" | string.equals_ignore_case "SCRIBAN" }}
        /// ```
        /// ```html
        /// true
        /// ```
        /// </remarks>
        public static bool EqualsIgnoreCase(string? text, string? value)
        {
            return text?.Equals(value, StringComparison.InvariantCultureIgnoreCase) ?? false;
        }

        /// <summary>
        /// Returns a url handle from the input string.
        /// </summary>
        /// <param name="text">The input string</param>
        /// <returns>A url handle</returns>
        /// <remarks>
        /// ```scriban-html
        /// {{ '100% M &amp; Ms!!!' | string.handleize  }}
        /// ```
        /// ```html
        /// 100-m-ms
        /// ```
        /// </remarks>
        public static string Handleize(string text)
        {
            var builder = GetTempStringBuilder();
            try
            {
                char lastChar = (char) 0;
                for (int i = 0; i < text.Length; i++)
                {
                    var c = text[i];
                    if (char.IsLetterOrDigit(c))
                    {
                        lastChar = c;
                        builder.Append(char.ToLowerInvariant(c));
                    }
                    else if (lastChar != '-')
                    {
                        builder.Append('-');
                        lastChar = '-';
                    }
                }
                if (builder.Length > 0 && builder[builder.Length - 1] == '-')
                {
                    builder.Length--;
                }
                return builder.ToString();
            }
            finally
            {
                ReleaseBuilder(builder);
            }
        }

        /// <summary>
        /// Return a string literal enclosed with double quotes of the input string.
        /// </summary>
        /// <param name="text">The string to return a literal from.</param>
        /// <returns>The literal of a string.</returns>
        /// <remarks>
        /// If the input string has non printable characters or they need contain a double quote, they will be escaped.
        /// ```scriban-html
        /// {{ 'Hello\n"World"' | string.literal }}
        /// ```
        /// ```html
        /// "Hello\n\"World\""
        /// ```
        /// </remarks>
        [ScriptMemberIgnore]
        public static string? Literal(string? text)
        {
            return text is null ? null : $"\"{Escape(text)}\"";
        }

        /// <summary>
        /// Converts a string to a quoted literal, enforcing the context's string allocation limit.
        /// </summary>
        /// <param name="context">The template context.</param>
        /// <param name="text">The input string.</param>
        /// <returns>The quoted and escaped string, or null.</returns>
        /// <exception cref="InvalidOperationException">The result exceeds LimitToString.</exception>
        /// <remarks>
        /// If the input string has non printable characters or they need contain a double quote, they will be escaped.
        /// ```scriban-html
        /// {{ 'Hello\n"World"' | string.literal }}
        /// ```
        /// ```html
        /// "Hello\n\"World\""
        /// ```
        /// </remarks>
        public static string? Literal(TemplateContext context, string? text)
        {
            if (text is not null)
            {
                VerifyResultStringLength(context, GetEscapedLength(text) + 2);
            }
            return Literal(text);
        }

        /// <summary>
        /// Removes any whitespace characters on the **left** side of the input string.
        /// </summary>
        /// <param name="text">The input string</param>
        /// <returns>The input string without any left whitespace characters</returns>
        /// <remarks>
        /// ```scriban-html
        /// {{ '   too many spaces' | string.lstrip  }}
        /// ```
        /// > Highlight to see the empty spaces to the right of the string
        /// ```html
        /// too many spaces
        /// ```
        /// </remarks>
        public static string? LStrip(string? text)
        {
            return text?.TrimStart();
        }

        /// <summary>
        /// Outputs the singular or plural version of a string based on the value of a number.
        /// </summary>
        /// <param name="number">The number to check</param>
        /// <param name="singular">The singular string to return if number is == 1</param>
        /// <param name="plural">The plural string to return if number is != 1</param>
        /// <returns>The singular or plural string based on number</returns>
        /// <remarks>
        /// ```scriban-html
        /// {{ products.size }} {{products.size | string.pluralize 'product' 'products' }}
        /// ```
        /// ```html
        /// 7 products
        /// ```
        /// </remarks>
        public static string Pluralize(int number, string singular, string plural)
        {
            return number == 1 ? singular : plural;
        }

        [ScriptMemberIgnore]
        public static string Prepend(string? text, string? by)
        {
            return (by ?? string.Empty) + (text ?? string.Empty);
        }

        /// <summary>
        /// Concatenates two strings by placing the `by` string in from of the `text` string
        /// </summary>
        /// <param name="context">The template context</param>
        /// <param name="text">The input string</param>
        /// <param name="by">The string to prepend to `text`</param>
        /// <returns>The two strings concatenated</returns>
        /// <remarks>
        /// ```scriban-html
        /// {{ "World" | string.prepend "Hello " }}
        /// ```
        /// ```html
        /// Hello World
        /// ```
        /// </remarks>
        public static string Prepend(TemplateContext context, string? text, string? by)
        {
            var t = text ?? string.Empty;
            var b = by ?? string.Empty;
            VerifyResultStringLength(context, (long)b.Length + t.Length);
            return b + t;
        }

        /// <summary>
        /// Marks a string as raw text, so that it is written as-is instead of being encoded by `TemplateContext.ValueEncoder`.
        /// </summary>
        /// <param name="context">The template context.</param>
        /// <param name="text">The input string</param>
        /// <returns>The input string as raw text, or null if the input is null.</returns>
        /// <exception cref="ArgumentNullException">The template context is null.</exception>
        /// <remarks>
        /// Only use this function with a text that is safe to write as-is. A function or an operator that builds a new
        /// text from a raw text returns a regular value. Without a `TemplateContext.ValueEncoder`, values are not
        /// encoded and this function returns the input string unchanged.
        /// ```scriban-html
        /// {{ "&lt;b&gt;bold&lt;/b&gt;" | string.raw }}
        /// ```
        /// ```html
        /// &lt;b&gt;bold&lt;/b&gt;
        /// ```
        /// </remarks>
        public static object? Raw(TemplateContext context, string? text)
        {
            if (context is null) throw new ArgumentNullException(nameof(context));
            return text is null ? null : context.ToRawText(text);
        }

        /// <summary>
        /// Removes all occurrences of a substring from a string.
        /// </summary>
        /// <param name="text">The input string</param>
        /// <param name="remove">The substring to remove from the `text` string</param>
        /// <returns>The input string with the all occurence of a substring removed</returns>
        /// <remarks>
        /// ```scriban-html
        /// {{ "Hello, world. Goodbye, world." | string.remove "world" }}
        /// ```
        /// ```html
        /// Hello, . Goodbye, .
        /// ```
        /// </remarks>
        public static string? Remove(string? text, string? remove)
        {
            if (text is null || text.Length == 0 || remove is null || remove.Length == 0)
            {
                return text;
            }
            return text.Replace(remove, string.Empty);
        }

        /// <summary>
        /// Removes the first occurrence of a substring from a string.
        /// The comparison is ordinal and case-insensitive. Liquid replacement and removal filters are case-sensitive.
        /// </summary>
        /// <param name="text">The input string</param>
        /// <param name="remove">The first occurence of substring to remove from the `text` string</param>
        /// <returns>The input string with the first occurence of a substring removed</returns>
        /// <remarks>
        /// ```scriban-html
        /// {{ "Hello, world. Goodbye, world." | string.remove_first "world" }}
        /// ```
        /// ```html
        /// Hello, . Goodbye, world.
        /// ```
        /// </remarks>
        public static string? RemoveFirst(string? text, string? remove)
        {
            if (text is null || text.Length == 0 || remove is null || remove.Length == 0)
            {
                return text;
            }
            return ReplaceFirst(text, remove, string.Empty);
        }

        /// <summary>
        /// Removes the last occurrence of a substring from a string.
        /// The comparison is ordinal and case-insensitive. Liquid replacement and removal filters are case-sensitive.
        /// </summary>
        /// <param name="text">The input string</param>
        /// <param name="remove">The last occurence of substring to remove from the `text` string</param>
        /// <returns>The input string with the first occurence of a substring removed</returns>
        /// <remarks>
        /// ```scriban-html
        /// {{ "Hello, world. Goodbye, world." | string.remove_last "world" }}
        /// ```
        /// ```html
        /// Hello, world. Goodbye, .
        /// ```
        /// </remarks>
        public static string? RemoveLast(string? text, string? remove)
        {
            if (text is null || text.Length == 0 || remove is null || remove.Length == 0)
            {
                return text;
            }
            return ReplaceFirst(text, remove, string.Empty, true);
        }

        [ScriptMemberIgnore]
        public static string Replace(string? text, string? match, string? replace)
        {
            if (text is null || text.Length == 0)
            {
                return string.Empty;
            }

            match = match ?? string.Empty;
            replace = replace ?? string.Empty;

            return text.Replace(match, replace);
        }

        /// <summary>
        /// Replaces all occurrences of a string with a substring.
        /// </summary>
        /// <param name="context">The template context</param>
        /// <param name="text">The input string</param>
        /// <param name="match">The substring to find in the `text` string</param>
        /// <param name="replace">The substring used to replace the string matched by `match` in the input `text`</param>
        /// <returns>The input string replaced</returns>
        /// <remarks>
        /// ```scriban-html
        /// {{ "Hello, world. Goodbye, world." | string.replace "world" "buddy" }}
        /// ```
        /// ```html
        /// Hello, buddy. Goodbye, buddy.
        /// ```
        /// </remarks>
        public static string Replace(TemplateContext context, string? text, string? match, string? replace)
        {
            if (context is null) throw new ArgumentNullException(nameof(context));

            // Verify the length of the result before building it
            if (context.LimitToString > 0 && text is not null && match is not null && match.Length > 0 && replace is not null && replace.Length > match.Length)
            {
                long length = text.Length;
                var lengthDelta = replace.Length - match.Length;
                var index = text.IndexOf(match, StringComparison.Ordinal);
                while (index >= 0)
                {
                    length += lengthDelta;
                    VerifyResultStringLength(context, length);
                    index = text.IndexOf(match, index + match.Length, StringComparison.Ordinal);
                }
            }

            var result = Replace(text, match, replace);
            VerifyResultStringLength(context, result.Length);
            return result;
        }

        [ScriptMemberIgnore]
        public static string ReplaceFirst(string? text, string? match, string? replace, bool fromEnd = false)
        {
            return ReplaceFirstCore(text, match, replace, fromEnd, StringComparison.OrdinalIgnoreCase);
        }

        internal static string LiquidReplaceFirst(TemplateContext context, string? text, string? match, string? replace = null, bool fromEnd = false)
        {
            return ReplaceFirstCore(text, match, replace, fromEnd, StringComparison.Ordinal, context);
        }

        private static string ReplaceFirstCore(string? text, string? match, string? replace, bool fromEnd, StringComparison comparison, TemplateContext? context = null)
        {
            if (text is null || text.Length == 0)
            {
                return string.Empty;
            }

            if (match is null || match.Length == 0)
            {
                if (context is not null) VerifyResultStringLength(context, text.Length);
                return text;
            }
            var replaceValue = replace ?? string.Empty;

            var indexOfMatch = fromEnd
                ? text.LastIndexOf(match, comparison)
                : text.IndexOf(match, comparison);

            if (indexOfMatch < 0)
            {
                if (context is not null) VerifyResultStringLength(context, text.Length);
                return text;
            }

            if (context is not null) VerifyResultStringLength(context, (long)text.Length - match.Length + replaceValue.Length);
            var builder = GetTempStringBuilder();
            try
            {
                builder.Append(text.Substring(0, indexOfMatch));
                builder.Append(replaceValue);
                builder.Append(text.Substring(indexOfMatch + match.Length));

                return builder.ToString();
            }
            finally
            {
                ReleaseBuilder(builder);
            }
        }

        /// <summary>
        /// Replaces the first occurrence of a string with a substring.
        /// The comparison is ordinal and case-insensitive. Liquid replacement and removal filters are case-sensitive.
        /// </summary>
        /// <param name="context">The template context</param>
        /// <param name="text">The input string</param>
        /// <param name="match">The substring to find in the `text` string</param>
        /// <param name="replace">The substring used to replace the string matched by `match` in the input `text`</param>
        /// <param name="fromEnd">if true start match from end</param>
        /// <returns>The input string replaced</returns>
        /// <remarks>
        /// ```scriban-html
        /// {{ "Hello, world. Goodbye, world." | string.replace_first "world" "buddy" }}
        /// ```
        /// ```html
        /// Hello, buddy. Goodbye, world.
        /// ```
        /// </remarks>
        public static string ReplaceFirst(TemplateContext context, string? text, string? match, string? replace, bool fromEnd = false)
        {
            var result = ReplaceFirst(text, match, replace, fromEnd);
            VerifyResultStringLength(context, result.Length);
            return result;
        }

        /// <summary>
        /// Removes any whitespace characters on the **right** side of the input string.
        /// </summary>
        /// <param name="text">The input string</param>
        /// <returns>The input string without any left whitespace characters</returns>
        /// <remarks>
        /// ```scriban-html
        /// {{ '   too many spaces           ' | string.rstrip  }}
        /// ```
        /// > Highlight to see the empty spaces to the right of the string
        /// ```html
        ///    too many spaces
        /// ```
        /// </remarks>
        public static string? RStrip(string? text)
        {
            return text?.TrimEnd();
        }

        /// <summary>
        /// Returns the number of characters from the input string
        /// </summary>
        /// <param name="text">The input string</param>
        /// <returns>The length of the input string</returns>
        /// <remarks>
        /// ```scriban-html
        /// {{ "test" | string.size }}
        /// ```
        /// ```html
        /// 4
        /// ```
        /// </remarks>
        public static int Size(string? text)
        {
            return text?.Length ?? 0;
        }

        /// <summary>
        /// Returns a substring starting at `start`. If `length` is omitted or `null`, returns the rest of the string, or an empty string if `start` is out of bounds.
        /// With a numeric `length`, only the part of the requested range that overlaps the string is returned.
        /// For example, `"test" | string.slice (-5) 3` returns `"te"`, but `"test" | string.slice (-5)` returns `""`.
        /// </summary>
        /// <param name="text">The input string</param>
        /// <param name="start">The zero-based starting index. Negative values count from the end of the string.</param>
        /// <param name="length">The number of characters to request. Zero or negative values return an empty string.</param>
        /// <returns>The input string sliced</returns>
        /// <remarks>
        /// ```scriban-html
        /// {{ "hello" | string.slice 0 }}
        /// {{ "hello" | string.slice 1 }}
        /// {{ "hello" | string.slice 1 3 }}
        /// {{ "hello" | string.slice 1 length:3 }}
        /// ```
        /// ```html
        /// hello
        /// ello
        /// ell
        /// ell
        /// ```
        /// </remarks>
        public static string Slice(string? text, int start, int? length = null)
        {
            if (text is null || text.Length == 0 || start >= text.Length)
            {
                return string.Empty;
            }

            if (length.HasValue)
            {
                return Slice1(text, start, length.Value);
            }

            if (start < 0)
            {
                start += text.Length;
                // A start before the beginning of the text has no remaining characters
                if (start < 0)
                {
                    return string.Empty;
                }
            }

            return text.Substring(start);
        }

        /// <summary>
        /// Returns the character at `start`, or an empty string if `start` is out of bounds.
        /// With a numeric `length`, returns the same substring as `string.slice`.
        /// </summary>
        /// <param name="text">The input string</param>
        /// <param name="start">The zero-based starting index. Negative values count from the end of the string.</param>
        /// <param name="length">The number of characters to request. Defaults to 1. Zero or negative values return an empty string.</param>
        /// <returns>The input string sliced</returns>
        /// <remarks>
        /// ```scriban-html
        /// {{ "hello" | string.slice1 0 }}
        /// {{ "hello" | string.slice1 1 }}
        /// {{ "hello" | string.slice1 1 3 }}
        /// {{ "hello" | string.slice1 1 length: 3 }}
        /// ```
        /// ```html
        /// h
        /// e
        /// ell
        /// ell
        /// ```
        /// </remarks>
        public static string Slice1(string? text, int start, int length = 1)
        {
            if (text is null || text.Length == 0 || start >= text.Length || length <= 0)
            {
                return string.Empty;
            }

            if (start < 0)
            {
                start += text.Length;
            }

            if (start < 0)
            {
                length += start;
                if (length <= 0)
                {
                    return string.Empty;
                }
                start = 0;
            }

            if (length > text.Length - start)
            {
                length = text.Length - start;
            }

            return text.Substring(start, length);
        }

        /// <summary>
        /// The `split` function takes on a substring as a parameter.
        /// The substring is used as a delimiter to divide a string into an array. You can output different parts of an array using `array` functions.
        /// </summary>
        /// <param name="text">The input string</param>
        /// <param name="match">The string used to split the input `text` string</param>
        /// <returns>An enumeration of the substrings</returns>
        [ScriptMemberIgnore]
        public static IEnumerable Split(string? text, string? match)
        {
            if (text is null || text.Length == 0)
            {
                return new ScriptRange(Enumerable.Empty<string>());
            }

            if (match is null || match.Length == 0)
            {
                return new ScriptRange(new[] { text });
            }

            return new ScriptRange(text.Split(new[] {match}, StringSplitOptions.RemoveEmptyEntries));
        }

        /// <summary>
        /// The `split` function takes on a substring as a parameter.
        /// The substring is used as a delimiter to divide a string into an array. You can output different parts of an array using `array` functions.
        /// </summary>
        /// <param name="context">The template context</param>
        /// <param name="span">The source span</param>
        /// <param name="text">The input string</param>
        /// <param name="match">The string used to split the input `text` string</param>
        /// <returns>An enumeration of the substrings</returns>
        /// <remarks>
        /// ```scriban-html
        /// {{ for word in "Hi, how are you today?" | string.split ' ' ~}}
        /// {{ word }}
        /// {{ end ~}}
        /// ```
        /// ```html
        /// Hi,
        /// how
        /// are
        /// you
        /// today?
        /// ```
        /// </remarks>
        public static IEnumerable Split(TemplateContext context, SourceSpan span, string? text, string? match)
        {
            if (context is null) throw new ArgumentNullException(nameof(context));
            context.CheckAbort();

            if (text is null || text.Length == 0)
            {
                return new ScriptRange(Enumerable.Empty<string>());
            }

            if (match is null || match.Length == 0)
            {
                return new ScriptRange(new[] { text });
            }

            var result = new List<string>();
            using var loopScope = context.EnterLoopScope();
            var startIndex = 0;
            while (startIndex < text.Length)
            {
                var matchIndex = text.IndexOf(match, startIndex, StringComparison.Ordinal);
                if (matchIndex < 0)
                {
                    context.StepLoop(span);
                    result.Add(startIndex == 0 ? text : text.Substring(startIndex));
                    break;
                }

                context.StepLoop(span);
                if (matchIndex > startIndex)
                {
                    result.Add(text.Substring(startIndex, matchIndex - startIndex));
                }

                startIndex = matchIndex + match.Length;
            }

            return new ScriptRange(result);
        }

        /// <summary>
        /// Returns a boolean indicating whether the input string starts with the specified string `value`.
        /// The comparison is ordinal: case-sensitive and independent of the current culture.
        /// </summary>
        /// <param name="text">The input string</param>
        /// <param name="value">The string to look for</param>
        /// <returns><c>true</c> if `text` starts with the specified string `value`</returns>
        /// <remarks>
        /// ```scriban-html
        /// {{ "This is easy" | string.starts_with "This" }}
        /// ```
        /// ```html
        /// true
        /// ```
        /// </remarks>
        public static bool StartsWith(string? text, string? value)
        {
            if (value is null || value.Length == 0 || text is null || text.Length == 0)
            {
                return false;
            }

            return text.StartsWith(value, StringComparison.Ordinal);
        }

        /// <summary>
        /// Removes any whitespace characters on the **left** and **right** side of the input string.
        /// </summary>
        /// <param name="text">The input string</param>
        /// <returns>The input string without any left and right whitespace characters</returns>
        /// <remarks>
        /// ```scriban-html
        /// {{ '   too many spaces           ' | string.strip  }}
        /// ```
        /// > Highlight to see the empty spaces to the right of the string
        /// ```html
        /// too many spaces
        /// ```
        /// </remarks>
        public static string? Strip(string? text)
        {
            return text?.Trim();
        }

        /// <summary>
        /// Removes any line breaks/newlines from a string.
        /// </summary>
        /// <param name="text">The input string</param>
        /// <returns>The input string without any breaks/newlines characters</returns>
        /// <remarks>
        /// ```scriban-html
        /// {{ "This is a string.\r\n With \nanother \rstring" | string.strip_newlines  }}
        /// ```
        /// ```html
        /// This is a string. With another string
        /// ```
        /// </remarks>
        public static string StripNewlines(string? text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return string.Empty;
            }

            return Regex.Replace(text, @"\r\n|\r|\n", string.Empty);
        }

        /// <summary>
        /// Converts a string to an integer
        /// </summary>
        /// <param name="context">The template context</param>
        /// <param name="text">The input string</param>
        /// <returns>A 32 bit integer or null if conversion failed</returns>
        /// <remarks>
        /// ```scriban-html
        /// {{ "123" | string.to_int + 1 }}
        /// ```
        /// ```html
        /// 124
        /// ```
        /// </remarks>
        public static object? ToInt(TemplateContext context, string? text)
        {
            return int.TryParse(text, NumberStyles.Integer, context.CurrentCulture, out int result) ? (object) result : null;
        }

        /// <summary>
        /// Converts a string to a long 64 bit integer
        /// </summary>
        /// <param name="context">The template context</param>
        /// <param name="text">The input string</param>
        /// <returns>A 64 bit integer or null if conversion failed</returns>
        /// <remarks>
        /// ```scriban-html
        /// {{ "123678912345678" | string.to_long + 1 }}
        /// ```
        /// ```html
        /// 123678912345679
        /// ```
        /// </remarks>
        public static object? ToLong(TemplateContext context, string? text)
        {
            return long.TryParse(text, NumberStyles.Integer, context.CurrentCulture, out long result) ? (object)result : null;
        }

        /// <summary>
        /// Converts a string to a float
        /// </summary>
        /// <param name="context">The template context</param>
        /// <param name="text">The input string</param>
        /// <returns>A 32 bit float or null if conversion failed</returns>
        /// <remarks>
        /// ```scriban-html
        /// {{ "123.4" | string.to_float + 1 }}
        /// ```
        /// ```html
        /// 124.4
        /// ```
        /// </remarks>
        public static object? ToFloat(TemplateContext context, string? text)
        {
            return float.TryParse(text, NumberStyles.Float | NumberStyles.AllowThousands, context.CurrentCulture, out float result) ? (object)result : null;
        }

        /// <summary>
        /// Converts a string to a double
        /// </summary>
        /// <param name="context">The template context</param>
        /// <param name="text">The input string</param>
        /// <returns>A 64 bit float or null if conversion failed</returns>
        /// <remarks>
        /// ```scriban-html
        /// {{ "123.4" | string.to_double + 1 }}
        /// ```
        /// ```html
        /// 124.4
        /// ```
        /// </remarks>
        public static object? ToDouble(TemplateContext context, string? text)
        {
            return double.TryParse(text, NumberStyles.Float | NumberStyles.AllowThousands, context.CurrentCulture, out double result) ? (object)result : null;
        }

        /// <summary>
        /// Truncates a string down to the number of characters passed as the first parameter.
        /// An ellipsis (...) is appended to the truncated string and is included in the character count.
        /// The length is measured in UTF-16 code units. If the cut would split a surrogate pair, both units are omitted.
        /// </summary>
        /// <param name="text">The input string</param>
        /// <param name="length">The maximum length of the output string, including the length of the `ellipsis`</param>
        /// <param name="ellipsis">The ellipsis to append to the end of the truncated string</param>
        /// <returns>The truncated input string</returns>
        /// <remarks>
        /// ```scriban-html
        /// {{ "The cat came back the very next day" | string.truncate 13 }}
        /// ```
        /// ```html
        /// The cat ca...
        /// ```
        /// </remarks>
        public static string Truncate(string? text, int length, string? ellipsis = null)
        {
            ellipsis = ellipsis ?? "...";
            if (text is null || text.Length == 0)
            {
                return string.Empty;
            }
            long lMinusTruncate = (long)length - ellipsis.Length;
            if (text.Length > length)
            {
                var builder = GetTempStringBuilder();
                try
                {
                    if (lMinusTruncate > 0)
                    {
                        var prefixLength = (int)lMinusTruncate;
                        if (char.IsSurrogatePair(text, prefixLength - 1))
                        {
                            prefixLength--;
                        }
                        builder.Append(text, 0, prefixLength);
                    }
                    builder.Append(ellipsis);
                    return builder.ToString();
                }
                finally
                {
                    ReleaseBuilder(builder);
                }
            }
            return text;
        }

        /// <summary>
        /// Truncates a string down to the number of words passed as the first parameter.
        /// An ellipsis (...) is appended to the truncated string. A string with no more words than `count` is returned unchanged.
        /// </summary>
        /// <param name="text">The input string</param>
        /// <param name="count">The number of words to keep from the input `text` string before appending the `ellipsis`</param>
        /// <param name="ellipsis">The ellipsis to append to the end of the truncated string</param>
        /// <returns>The truncated input string</returns>
        /// <remarks>
        /// ```scriban-html
        /// {{ "The cat came back the very next day" | string.truncatewords 4 }}
        /// ```
        /// ```html
        /// The cat came back...
        /// ```
        /// </remarks>
        [ScriptMemberIgnore]
        public static string Truncatewords(string? text, int count, string? ellipsis = null)
        {
            return TruncatewordsInternal(null, text, count, ellipsis);
        }

        /// <summary>
        /// Truncates a string down to the number of words passed as the first parameter, enforcing the context's string allocation limit.
        /// An ellipsis (...) is appended to the truncated string. A string with no more words than `count` is returned unchanged.
        /// </summary>
        /// <param name="context">The template context</param>
        /// <param name="text">The input string</param>
        /// <param name="count">The number of words to keep from the input `text` string before appending the `ellipsis`</param>
        /// <param name="ellipsis">The ellipsis to append to the end of the truncated string</param>
        /// <returns>The truncated input string</returns>
        /// <exception cref="ArgumentNullException">The template context is null.</exception>
        /// <exception cref="InvalidOperationException">The resulting string exceeds LimitToString.</exception>
        /// <remarks>
        /// ```scriban-html
        /// {{ "The cat came back the very next day" | string.truncatewords 4 }}
        /// ```
        /// ```html
        /// The cat came back...
        /// ```
        /// </remarks>
        public static string Truncatewords(TemplateContext context, string? text, int count, string? ellipsis = null)
        {
            if (context is null) throw new ArgumentNullException(nameof(context));
            return TruncatewordsInternal(context, text, count, ellipsis);
        }

        private static string TruncatewordsInternal(TemplateContext? context, string? text, int count, string? ellipsis)
        {
            ellipsis = ellipsis ?? "...";
            if (text is null || text.Length == 0)
            {
                return string.Empty;
            }

            // Scan the words up to the first one past `count`: the text is returned unchanged when there is none
            var builder = GetTempStringBuilder();
            try
            {
                int index = 0;
                int wordCount = 0;
                while (true)
                {
                    while (index < text.Length && char.IsWhiteSpace(text[index]))
                    {
                        index++;
                    }

                    if (index == text.Length)
                    {
                        // The original may contain more whitespace than the normalized prefix.
                        if (context is not null) VerifyResultStringLength(context, text.Length);
                        return text;
                    }

                    if (wordCount >= count)
                    {
                        break;
                    }

                    int start = index;
                    while (index < text.Length && !char.IsWhiteSpace(text[index]))
                    {
                        index++;
                    }

                    var wordLength = index - start;
                    var additionalLength = wordCount > 0 ? wordLength + 1 : wordLength;
                    if (context is not null)
                    {
                        VerifyResultStringLength(context, (long)builder.Length + additionalLength);
                    }

                    if (wordCount > 0)
                    {
                        builder.Append(' ');
                    }

                    builder.Append(text, start, wordLength);
                    wordCount++;
                }

                if (context is not null)
                {
                    VerifyResultStringLength(context, (long)builder.Length + ellipsis.Length);
                }

                builder.Append(ellipsis);
                return builder.ToString();
            }
            finally
            {
                ReleaseBuilder(builder);
            }
        }

        /// <summary>
        /// Converts the string to uppercase
        /// </summary>
        /// <param name="text">The input string</param>
        /// <returns>The input string upper case</returns>
        /// <remarks>
        /// ```scriban-html
        /// {{ "test" | string.upcase }}
        /// ```
        /// ```html
        /// TEST
        /// ```
        /// </remarks>
        public static string? Upcase(string? text)
        {
            return text?.ToUpperInvariant();
        }

        /// <summary>
        /// Computes the `md5` hash of the input string
        /// </summary>
        /// <param name="text">The input string</param>
        /// <returns>The `md5` hash of the input string</returns>
        /// <remarks>
        /// ```scriban-html
        /// {{ "test" | string.md5 }}
        /// ```
        /// ```html
        /// 098f6bcd4621d373cade4e832627b4f6
        /// ```
        /// </remarks>
        public static string Md5(string? text)
        {
            text = text ?? string.Empty;
            using (var md5 = System.Security.Cryptography.MD5.Create())
            {
                return Hash(md5, text);
            }
        }

        /// <summary>
        /// Computes the `sha1` hash of the input string
        /// </summary>
        /// <param name="text">The input string</param>
        /// <returns>The `sha1` hash of the input string</returns>
        /// <remarks>
        /// ```scriban-html
        /// {{ "test" | string.sha1 }}
        /// ```
        /// ```html
        /// a94a8fe5ccb19ba61c4c0873d391e987982fbbd3
        /// ```
        /// </remarks>
        public static string Sha1(string? text)
        {
            using (var sha1 = System.Security.Cryptography.SHA1.Create())
            {
                return Hash(sha1, text);
            }
        }

        /// <summary>
        /// Computes the `sha256` hash of the input string
        /// </summary>
        /// <param name="text">The input string</param>
        /// <returns>The `sha256` hash of the input string</returns>
        /// <remarks>
        /// ```scriban-html
        /// {{ "test" | string.sha256 }}
        /// ```
        /// ```html
        /// 9f86d081884c7d659a2feaa0c55ad015a3bf4f1b2b0b822cd15d6c15b0f00a08
        /// ```
        /// </remarks>
        public static string Sha256(string? text)
        {
            using (var sha256 = System.Security.Cryptography.SHA256.Create())
            {
                return Hash(sha256, text);
            }
        }

        /// <summary>
        /// Computes the `sha512` hash of the input string
        /// </summary>
        /// <param name="text">The input string</param>
        /// <returns>The `sha512` hash of the input string</returns>
        /// <remarks>
        /// ```scriban-html
        /// {{ "test" | string.sha512 }}
        /// ```
        /// ```html
        /// ee26b0dd4af7e749aa1a8ee3c10ae9923f618980772e473f8819a5d4940e0db27ac185f8a0e1d5f84f88bc887fd67b143732c304cc5fa9ad8e6f57f50028a8ff
        /// ```
        /// </remarks>
        public static string Sha512(string? text)
        {
            using (var sha512 = System.Security.Cryptography.SHA512.Create())
            {
                return Hash(sha512, text);
            }
        }

        /// <summary>
        /// Converts a string into a SHA-1 hash using a hash message authentication code (HMAC). Pass the secret key for the message as a parameter to the function.
        /// </summary>
        /// <param name="text">The input string</param>
        /// <param name="secretKey">The secret key</param>
        /// <returns>The `SHA-1` hash of the input string using a hash message authentication code (HMAC)</returns>
        /// <remarks>
        /// ```scriban-html
        /// {{ "test" | string.hmac_sha1 "secret" }}
        /// ```
        /// ```html
        /// 1aa349585ed7ecbd3b9c486a30067e395ca4b356
        /// ```
        /// </remarks>
        public static string HmacSha1(string? text, string? secretKey)
        {
            using (var hsha1 = new System.Security.Cryptography.HMACSHA1(Encoding.UTF8.GetBytes(secretKey ?? string.Empty)))
            {
                return Hash(hsha1, text);
            }
        }

        /// <summary>
        /// Converts a string into a SHA-256 hash using a hash message authentication code (HMAC). Pass the secret key for the message as a parameter to the function.
        /// </summary>
        /// <param name="text">The input string</param>
        /// <param name="secretKey">The secret key</param>
        /// <returns>The `SHA-256` hash of the input string using a hash message authentication code (HMAC)</returns>
        /// <remarks>
        /// ```scriban-html
        /// {{ "test" | string.hmac_sha256 "secret" }}
        /// ```
        /// ```html
        /// 0329a06b62cd16b33eb6792be8c60b158d89a2ee3a876fce9a881ebb488c0914
        /// ```
        /// </remarks>
        public static string HmacSha256(string? text, string? secretKey)
        {
            using (var hsha256 = new System.Security.Cryptography.HMACSHA256(Encoding.UTF8.GetBytes(secretKey ?? string.Empty)))
            {
                return Hash(hsha256, text);
            }
        }

        /// <summary>
        /// Converts a string into a SHA-512 hash using a hash message authentication code (HMAC). Pass the secret key for the message as a parameter to the function.
        /// </summary>
        /// <param name="text">The input string</param>
        /// <param name="secretKey">The secret key</param>
        /// <returns>The `SHA-512` hash of the input string using a hash message authentication code (HMAC)</returns>
        /// <remarks>
        /// ```scriban-html
        /// {{ "test" | string.hmac_sha512 "secret" }}
        /// ```
        /// ```html
        /// f8a4f0a209167bc192a1bffaa01ecdb09e06c57f96530d92ec9ccea0090d290e55071306d6b654f26ae0c8721f7e48a2d7130b881151f2cec8d61d941a6be88a
        /// ```
        /// </remarks>
        public static string HmacSha512(string? text, string? secretKey)
        {
            using (var hsha512 = new System.Security.Cryptography.HMACSHA512(Encoding.UTF8.GetBytes(secretKey ?? string.Empty)))
            {
                return Hash(hsha512, text);
            }
        }

        private static string Hash(System.Security.Cryptography.HashAlgorithm algo, string? text)
        {
            text = text ?? string.Empty;
            var bytes = Encoding.UTF8.GetBytes(text);
            var hash = algo.ComputeHash(bytes);
            var sb = GetTempStringBuilder();
            try
            {
                for (var i = 0; i < hash.Length; i++)
                {
                    var b = hash[i];
                    sb.Append(b.ToString("x2"));
                }
                return sb.ToString();
            }
            finally
            {
                ReleaseBuilder(sb);
            }
        }

        [ScriptMemberIgnore]
        public static string PadLeft(string? text, int width)
        {
            return (text ?? string.Empty).PadLeft(width);
        }

        /// <summary>
        /// Pads a string with leading spaces to a specified total length.
        /// </summary>
        /// <param name="context">The template context</param>
        /// <param name="text">The input string</param>
        /// <param name="width">The number of characters in the resulting string</param>
        /// <returns>The input string padded</returns>
        /// <remarks>
        /// ```scriban-html
        /// hello{{ "world" | string.pad_left 10 }}
        /// ```
        /// ```html
        /// hello     world
        /// ```
        /// </remarks>
        public static string PadLeft(TemplateContext context, string? text, int width)
        {
            VerifyPaddingWidth(context, width);
            return PadLeft(text, width);
        }

        [ScriptMemberIgnore]
        public static string PadRight(string? text, int width)
        {
            return (text ?? string.Empty).PadRight(width);
        }

        /// <summary>
        /// Pads a string with trailing spaces to a specified total length.
        /// </summary>
        /// <param name="context">The template context</param>
        /// <param name="text">The input string</param>
        /// <param name="width">The number of characters in the resulting string</param>
        /// <returns>The input string padded</returns>
        /// <remarks>
        /// ```scriban-html
        /// {{ "hello" | string.pad_right 10 }}world
        /// ```
        /// ```html
        /// hello     world
        /// ```
        /// </remarks>
        public static string PadRight(TemplateContext context, string? text, int width)
        {
            VerifyPaddingWidth(context, width);
            return PadRight(text, width);
        }

        private static void VerifyPaddingWidth(TemplateContext context, int width)
        {
            if (context is null) throw new ArgumentNullException(nameof(context));

            if (context.LimitToString > 0 && width > context.LimitToString)
            {
                throw ScriptRuntimeException.MarkAsLimitException(new ArgumentOutOfRangeException(nameof(width), $"Padding width `{width}` exceeds the configured LimitToString `{context.LimitToString}`."));
            }
        }

        internal static void VerifyResultStringLength(TemplateContext context, long length)
        {
            if (context is null) throw new ArgumentNullException(nameof(context));

            VerifyResultStringLength(context.LimitToString, length);
        }

        internal static void VerifyResultStringLength(int limitToString, long length)
        {
            if (limitToString > 0 && length > limitToString)
            {
                throw ScriptRuntimeException.MarkAsLimitException(new InvalidOperationException($"The resulting string length exceeds the configured LimitToString `{limitToString}`."));
            }
        }

        /// <summary>
        /// Verifies that the precision specifier of a standard format string (e.g `F2`, `D10`, `X8`) does not produce
        /// a string longer than <see cref="TemplateContext.LimitToString"/>. Custom format strings (e.g `0.00`) are not checked.
        /// </summary>
        internal static void VerifyFormatPrecision(TemplateContext context, string format)
        {
            if (context is null) throw new ArgumentNullException(nameof(context));

            var limitToString = context.LimitToString;
            if (limitToString <= 0 || format.Length < 2 || !((format[0] >= 'A' && format[0] <= 'Z') || (format[0] >= 'a' && format[0] <= 'z')))
            {
                return;
            }

            long precision = 0;
            for (int i = 1; i < format.Length; i++)
            {
                var c = format[i];
                if (c < '0' || c > '9')
                {
                    // Not a standard format string
                    return;
                }

                // Saturate to avoid overflow on very long precision specifiers
                if (precision <= limitToString)
                {
                    precision = precision * 10 + (c - '0');
                }
            }

            VerifyResultStringLength(limitToString, precision);
        }

        /// <summary>
        /// Encodes a string to its Base64 representation.
        /// Its character encoded will be UTF-8.
        /// </summary>
        /// <param name="text">The string to encode</param>
        /// <returns>The encoded string</returns>
        /// <remarks>
        /// ```scriban-html
        /// {{ "hello" | string.base64_encode }}
        /// ```
        /// ```html
        /// aGVsbG8=
        /// ```
        /// </remarks>
        [ScriptMemberIgnore]
        public static string Base64Encode(string? text)
        {
            return Convert.ToBase64String(Encoding.UTF8.GetBytes(text ?? string.Empty));
        }

        /// <summary>
        /// Encodes a string as Base64 using UTF-8, enforcing the context's string allocation limit.
        /// </summary>
        /// <param name="context">The template context.</param>
        /// <param name="text">The input string.</param>
        /// <returns>The Base64 representation.</returns>
        /// <exception cref="InvalidOperationException">The result exceeds LimitToString.</exception>
        /// <remarks>
        /// ```scriban-html
        /// {{ "hello" | string.base64_encode }}
        /// ```
        /// ```html
        /// aGVsbG8=
        /// ```
        /// </remarks>
        public static string Base64Encode(TemplateContext context, string? text)
        {
            var byteCount = Encoding.UTF8.GetByteCount(text ?? string.Empty);
            VerifyResultStringLength(context, ((long)byteCount + 2) / 3 * 4);
            return Base64Encode(text);
        }

        /// <summary>
        ///  Decodes a Base64-encoded string to a byte array.
        /// The encoding of the bytes is assumed to be UTF-8.
        /// </summary>
        /// <param name="text">The string to decode</param>
        /// <returns>The decoded string</returns>
        /// <remarks>
        /// ```scriban-html
        /// {{ "aGVsbG8=" | string.base64_decode }}
        /// ```
        /// ```html
        /// hello
        /// ```
        /// </remarks>
        public static string Base64Decode(string? text)
        {
            var decoded = Convert.FromBase64String(text ?? string.Empty);
            return Encoding.UTF8.GetString(decoded);
        }


        /// <summary>
        /// Reports the zero-based index of the first occurrence of the specified string in this instance.
        /// The search starts at a specified character position and examines a specified number of character positions.
        /// </summary>
        /// <param name="text">The string to search</param>
        /// <param name="search">The string to find the index of.</param>
        /// <param name="startIndex">
        /// If provided, the search starting position.
        /// If <see langword="null"/>, search will start at the beginning of <paramref name="text"/>.
        /// </param>
        /// <param name="count">
        /// If provided, the number of character positions to examine.
        /// If <see langword="null"/>, all character positions will be considered.
        /// </param>
        /// <param name="stringComparison">
        /// If provided, the comparison rules for the search.
        /// If <see langword="null"/>, <see cref="StringComparison.CurrentCulture"/>
        /// Allowed values are one of the following:
        ///     'CurrentCulture', 'CurrentCultureIgnoreCase', 'InvariantCulture', 'InvariantCultureIgnoreCase', 'Ordinal', 'OrdinalIgnoreCase'
        /// </param>
        /// <returns>
        /// The zero-based index position of the <paramref name="search"/> parameter from the start of <paramref name="text"/>
        /// if <paramref name="search"/> is found, or -1 if it is not. If value is <see cref="String.Empty"/>,
        /// the return value is <paramref name="startIndex"/> (if <paramref name="startIndex"/> is not provided, the return value would be zero).
        /// </returns>
        public static int IndexOf(string text, string search, int? startIndex = null, int? count = null, string? stringComparison = null)
        {
            text = text ?? throw new ArgumentNullException(nameof(text));
            search = search ?? throw new ArgumentNullException(nameof(search));
            var comparison = GetComparison(stringComparison, StringComparison.CurrentCulture, throwExceptions: true);
            var start = startIndex ?? 0;
            var ct = count ?? text.Length - start;
            return text.IndexOf(search, start, ct, comparison);
        }

        private static StringComparison GetComparison(string? stringComparison, StringComparison defaultValue, bool throwExceptions)
            => (Value: stringComparison, Throw: throwExceptions) switch
        {
            (Value: null, Throw: _) => defaultValue,
            (Value: _, Throw: _) when Enum.TryParse<StringComparison>(stringComparison, out var value) => value,
            (Value: _, Throw: true) => throw new ArgumentException($"'{TemplateContext.FormatErrorString(stringComparison)}' is not a valid {nameof(stringComparison)}", nameof(stringComparison)),
            (Value: _, Throw: false) => defaultValue
        };
    }
}
