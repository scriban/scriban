// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

#nullable enable

using System;
using System.Text.RegularExpressions;
using Scriban.Runtime;

namespace Scriban.Functions
{
    /// <summary>
    /// Functions exposed through `regex` builtin object.
    ///
    /// > [!TIP]
    /// > If your regular expression contains backslashes (` \ `), you will need to do one of the following:
    /// >
    /// > - Anywhere you would use a ` \ `, use two. For example: `"\d+\.\d+"` becomes `"\\d+\\.\\d+"`
    /// > - Use [verbatim strings](language.md#31-strings). For example: `"\d+\.\d+"` becomes `` `\d+\.\d+` ``
    /// </summary>
    /// <seealso cref="Scriban.Runtime.ScriptObject" />
#if SCRIBAN_PUBLIC
    public
#else
    internal
#endif
    class RegexFunctions : ScriptObject
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="RegexFunctions"/> class.
        /// </summary>
        public RegexFunctions()
        {
            // Override the imported `escape` function to verify LimitToString with the TemplateContext
            SetValue("escape", DynamicCustomFunction.Create(new Func<TemplateContext, string, string>(EscapeWithLimit)), true);
        }

        private static string EscapeWithLimit(TemplateContext context, string pattern)
        {
            if (pattern is not null && context.LimitToString > 0 && (long)pattern.Length * 2 > context.LimitToString)
            {
                long length = pattern.Length;
                foreach (var c in pattern)
                {
                    // Characters escaped by Regex.Escape, each one with an additional `\`
                    switch (c)
                    {
                        case '\t': case '\n': case '\f': case '\r': case ' ': case '#': case '$': case '(': case ')':
                        case '*': case '+': case '.': case '?': case '[': case '\\': case '^': case '{': case '|':
                            length++;
                            break;
                    }
                }
                StringFunctions.VerifyResultStringLength(context, length);
            }
            return Escape(pattern!);
        }

        /// <summary>
        /// Escapes a minimal set of characters (`\`, `*`, `+`, `?`, `|`, `{`, `[`, `(`,`)`, `^`, `$`,`.`, `#`, and white space)
        /// by replacing them with their escape codes.
        /// This instructs the regular expression engine to interpret these characters literally rather than as metacharacters.
        /// </summary>
        /// <param name="pattern">The input string that contains the text to convert.</param>
        /// <returns>A string of characters with metacharacters converted to their escaped form.</returns>
        /// <remarks>
        /// ```scriban-html
        /// {{ "(abc.*)" | regex.escape }}
        /// ```
        /// ```html
        /// \(abc\.\*\)
        /// ```
        /// </remarks>
        public static string Escape(string pattern)
        {
            return Regex.Escape(pattern);
        }

        /// <summary>
        /// Searches an input string for a substring that matches a regular expression pattern and returns an array with the match occurences.
        /// </summary>
        /// <param name="context">The template context (to fetch the timeout configuration)</param>
        /// <param name="text">The string to search for a match.</param>
        /// <param name="pattern">The regular expression pattern to match.</param>
        /// <param name="options">A string with regex options, that can contain the following option characters (default is `null`):
        /// - `i`: Specifies case-insensitive matching.
        /// - `m`: Multiline mode. Changes the meaning of `^` and `$` so they match at the beginning and end, respectively, of any line, and not just the beginning and end of the entire string.
        /// - `s`: Specifies single-line mode. Changes the meaning of the dot `.` so it matches every character (instead of every character except `\n`).
        /// - `x`: Eliminates unescaped white space from the pattern and enables comments marked with `#`.
        /// </param>
        /// <returns>An array that contains all the match groups. The first group contains the entire match. The other elements contain regex matched groups `(..)`. An empty array returned means no match.</returns>
        /// <remarks>
        /// ```scriban-html
        /// {{ "this is a text123" | regex.match `(\w+) a ([a-z]+\d+)` }}
        /// ```
        /// ```html
        /// ["is a text123", "is", "text123"]
        /// ```
        /// Notice that the first element returned in the array is the entire regex match, followed by the regex group matches.
        /// </remarks>
        public static ScriptArray Match(TemplateContext context, string text, string pattern, string? options = null)
        {
            var match = Regex.Match(text, pattern, GetOptions(options), context.RegexTimeOut);
            var matchObject = new ScriptArray();

            if (match.Success)
            {
                foreach (Group group in match.Groups)
                {
                    matchObject.Add(group.Value);
                }
            }

            // otherwise return an empty array
            return matchObject;
        }

        /// <summary>
        /// Searches an input string for multiple substrings that matches a regular expression pattern and returns an array with the match occurences.
        /// </summary>
        /// <param name="context">The template context (to fetch the timeout configuration)</param>
        /// <param name="text">The string to search for a match.</param>
        /// <param name="pattern">The regular expression pattern to match.</param>
        /// <param name="options">A string with regex options, that can contain the following option characters (default is `null`):
        /// - `i`: Specifies case-insensitive matching.
        /// - `m`: Multiline mode. Changes the meaning of `^` and `$` so they match at the beginning and end, respectively, of any line, and not just the beginning and end of the entire string.
        /// - `s`: Specifies single-line mode. Changes the meaning of the dot `.` so it matches every character (instead of every character except `\n`).
        /// - `x`: Eliminates unescaped white space from the pattern and enables comments marked with `#`.
        /// </param>
        /// <returns>An array of matches that contains all the match groups. The first group contains the entire match. The other elements contain regex matched groups `(..)`. An empty array returned means no match.</returns>
        /// <remarks>
        /// ```scriban-html
        /// {{ "this is a text123" | regex.matches `(\w+)` }}
        /// ```
        /// ```html
        /// [["this", "this"], ["is", "is"], ["a", "a"], ["text123", "text123"]]
        /// ```
        /// Notice that the first element returned in the sub array is the entire regex match, followed by the regex group matches.
        /// </remarks>
        public static ScriptArray Matches(TemplateContext context, string text, string pattern, string? options = null)
        {
            if (context is null) throw new ArgumentNullException(nameof(context));

            var regex = new Regex(pattern, GetOptions(options), context.RegexTimeOut);
            context.CheckAbort();
            var match = regex.Match(text);
            var allMatches = new ScriptArray();

            using var loopScope = context.EnterLoopScope();
            var span = context.CurrentSpan;
            long totalLength = 0;

            while (match.Success)
            {
                context.StepLoop(span);

                var groupCount = match.Groups.Count;
                var matchObject = new ScriptArray(groupCount);
                for (var i = 0; i < groupCount; i++)
                {
                    if (i > 0)
                    {
                        context.StepLoop(span);
                    }

                    var group = match.Groups[i];
                    totalLength += group.Length;
                    StringFunctions.VerifyResultStringLength(context, totalLength);
                    matchObject.Add(group.Value);
                }

                allMatches.Add(matchObject);
                match = match.NextMatch();
            }

            // otherwise return an empty array
            return allMatches;
        }


        /// <summary>
        /// In a specified input string, replaces strings that match a regular expression pattern with a specified replacement string.
        /// </summary>
        /// <param name="context">The template context (to fetch the timeout configuration)</param>
        /// <param name="text">The string to search for a match.</param>
        /// <param name="pattern">The regular expression pattern to match.</param>
        /// <param name="replace">The replacement string.</param>
        /// <param name="options">A string with regex options, that can contain the following option characters (default is `null`):
        /// - `i`: Specifies case-insensitive matching.
        /// - `m`: Multiline mode. Changes the meaning of `^` and `$` so they match at the beginning and end, respectively, of any line, and not just the beginning and end of the entire string.
        /// - `s`: Specifies single-line mode. Changes the meaning of the dot `.` so it matches every character (instead of every character except `\n`).
        /// - `x`: Eliminates unescaped white space from the pattern and enables comments marked with `#`.
        /// </param>
        /// <returns>A new string that is identical to the input string, except that the replacement string takes the place of each matched string. If pattern is not matched in the current instance, the method returns the current instance unchanged.</returns>
        /// <remarks>
        /// ```scriban-html
        /// {{ "abbbbcccd" | regex.replace "b+c+" "-Yo-" }}
        /// ```
        /// ```html
        /// a-Yo-d
        /// ```
        /// </remarks>
        public static string Replace(TemplateContext context, string text, string pattern, string replace, string? options = null)
        {
            if (context is null) throw new ArgumentNullException(nameof(context));
            if (text is null) throw new ArgumentNullException(nameof(text));
            if (pattern is null) throw new ArgumentNullException(nameof(pattern));
            if (replace is null) throw new ArgumentNullException(nameof(replace));

            context.CheckAbort();
            var regexOptions = GetOptions(options);
            if (context.LimitToString <= 0)
            {
                return Regex.Replace(text, pattern, replace, regexOptions, context.RegexTimeOut);
            }

            var regex = new Regex(pattern, regexOptions, context.RegexTimeOut);
            var hasSubstitutions = replace.IndexOf('$') >= 0;
            if (hasSubstitutions && replace.Length >= 11)
            {
                ValidateCaptureNumbers(regex, replace);
            }

            var groupNumbers = hasSubstitutions ? regex.GetGroupNumbers() : Array.Empty<int>();
            var lastGroupNumber = hasSubstitutions ? groupNumbers[groupNumbers.Length - 1] : 0;
            var hasContiguousGroups = lastGroupNumber == groupNumbers.Length - 1;

            // Track the length of the output produced so far (including substitutions like `$0`)
            // and verify LimitToString before match.Result(replace) allocates the replacement string.
            long inputConsumed = 0;
            long outputLength = 0;
            var result = regex.Replace(text, match =>
            {
                context.CheckAbort();
                outputLength += match.Index - inputConsumed;
                StringFunctions.VerifyResultStringLength(context, outputLength);

                if (hasSubstitutions)
                {
                    outputLength = VerifyExpandedReplacementLength(context, regex, groupNumbers, hasContiguousGroups, lastGroupNumber, text, match, replace, outputLength);
                }
                else
                {
                    outputLength += replace.Length;
                    StringFunctions.VerifyResultStringLength(context, outputLength);
                }

                inputConsumed = match.Index + match.Length;
                return hasSubstitutions ? match.Result(replace) : replace;
            });

            outputLength += text.Length - inputConsumed;
            StringFunctions.VerifyResultStringLength(context, outputLength);
            StringFunctions.VerifyResultStringLength(context, result.Length);
            return result;
        }

        private static void ValidateCaptureNumbers(Regex regex, string replace)
        {
            // Int32 overflow requires at least ten consecutive digits. Avoid building the
            // runtime's replacement table for large repetitions of short substitutions.
            var digits = 0;
            foreach (var ch in replace)
            {
                digits = ch is >= '0' and <= '9' ? digits + 1 : 0;
                if (digits == 10)
                {
                    // Let .NET parse escapes and report the exact error before matching,
                    // even on no match. A zero count parses without expanding anything.
                    regex.Replace(string.Empty, replace, count: 0);
                    return;
                }
            }
        }

        private static long VerifyExpandedReplacementLength(
            TemplateContext context,
            Regex regex,
            int[] groupNumbers,
            bool hasContiguousGroups,
            int lastGroupNumber,
            string text,
            Match match,
            string replace,
            long currentLength)
        {
            var i = 0;
            var length = replace.Length;
            while (i < length)
            {
                var dollarIndex = replace.IndexOf('$', i);
                if (dollarIndex < 0)
                {
                    currentLength += length - i;
                    StringFunctions.VerifyResultStringLength(context, currentLength);
                    break;
                }

                if (dollarIndex > i)
                {
                    currentLength += dollarIndex - i;
                    StringFunctions.VerifyResultStringLength(context, currentLength);
                }

                i = dollarIndex;
                if (i + 1 >= length)
                {
                    currentLength += 1;
                    StringFunctions.VerifyResultStringLength(context, currentLength);
                    break;
                }

                var next = replace[i + 1];
                switch (next)
                {
                    case '$':
                        currentLength += 1;
                        i += 2;
                        break;
                    case '&':
                        currentLength += match.Length;
                        i += 2;
                        break;
                    case '`':
                        currentLength += match.Index;
                        i += 2;
                        break;
                    case '\'':
                        currentLength += text.Length - (match.Index + match.Length);
                        i += 2;
                        break;
                    case '+':
                        currentLength += match.Groups[lastGroupNumber].Length;
                        i += 2;
                        break;
                    case '_':
                        currentLength += text.Length;
                        i += 2;
                        break;
                    case '{':
                    {
                        var closeIndex = -1;
                        var allAsciiDigits = true;
                        for (var j = i + 2; j < length; j++)
                        {
                            var ch = replace[j];
                            if (ch == '}')
                            {
                                closeIndex = j;
                                break;
                            }
                            if (ch == '$')
                            {
                                break;
                            }
                            if (ch < '0' || ch > '9')
                            {
                                allAsciiDigits = false;
                            }
                        }

                        if (closeIndex > i + 2)
                        {
                            if (allAsciiDigits)
                            {
                                if (TryParseNonNegativeInt(replace, i + 2, closeIndex, out var groupNum) &&
                                    HasGroupNumber(groupNumbers, hasContiguousGroups, groupNum))
                                {
                                    currentLength += match.Groups[groupNum].Length;
                                }
                                else
                                {
                                    currentLength += closeIndex + 1 - i;
                                }
                            }
                            else if (replace[i + 2] is >= '0' and <= '9')
                            {
                                // A numeric reference must end at '}'. GroupNumberFromName also
                                // accepts trailing NULs, but the replacement parser does not.
                                currentLength += closeIndex + 1 - i;
                            }
                            else
                            {
                                var name = replace.Substring(i + 2, closeIndex - (i + 2));
                                var groupNum = regex.GroupNumberFromName(name);
                                if (groupNum >= 0)
                                {
                                    currentLength += match.Groups[groupNum].Length;
                                }
                                else
                                {
                                    currentLength += closeIndex + 1 - i;
                                }
                            }

                            i = closeIndex + 1;
                        }
                        else
                        {
                            currentLength += 1;
                            i += 1;
                        }
                        break;
                    }
                    default:
                        if (next >= '0' && next <= '9')
                        {
                            var end = i + 2;
                            while (end < length && replace[end] >= '0' && replace[end] <= '9')
                            {
                                end++;
                            }

                            if (TryParseNonNegativeInt(replace, i + 1, end, out var groupNum) &&
                                HasGroupNumber(groupNumbers, hasContiguousGroups, groupNum))
                            {
                                currentLength += match.Groups[groupNum].Length;
                            }
                            else
                            {
                                currentLength += end - i;
                            }

                            i = end;
                        }
                        else
                        {
                            currentLength += 1;
                            i += 1;
                        }
                        break;
                }

                StringFunctions.VerifyResultStringLength(context, currentLength);
            }

            return currentLength;
        }

        private static bool TryParseNonNegativeInt(string text, int start, int end, out int value)
        {
            value = 0;
            for (var i = start; i < end; i++)
            {
                var digit = text[i] - '0';
                if (value > (int.MaxValue - digit) / 10)
                {
                    value = 0;
                    return false;
                }
                value = value * 10 + digit;
            }
            return true;
        }

        private static bool HasGroupNumber(int[] groupNumbers, bool hasContiguousGroups, int groupNum)
        {
            if (hasContiguousGroups)
            {
                return groupNum >= 0 && groupNum < groupNumbers.Length;
            }
            return Array.IndexOf(groupNumbers, groupNum) >= 0;
        }

        /// <summary>
        /// Splits an input string into an array of substrings at the positions defined by a regular expression match.
        /// </summary>
        /// <param name="context">The template context (to fetch the timeout configuration)</param>
        /// <param name="text">The string to split.</param>
        /// <param name="pattern">The regular expression pattern to match.</param>
        /// <param name="options">A string with regex options, that can contain the following option characters (default is `null`):
        /// - `i`: Specifies case-insensitive matching.
        /// - `m`: Multiline mode. Changes the meaning of `^` and `$` so they match at the beginning and end, respectively, of any line, and not just the beginning and end of the entire string.
        /// - `s`: Specifies single-line mode. Changes the meaning of the dot `.` so it matches every character (instead of every character except `\n`).
        /// - `x`: Eliminates unescaped white space from the pattern and enables comments marked with `#`.
        /// </param>
        /// <returns>A string array.</returns>
        /// <remarks>
        /// ```scriban-html
        /// {{ "a, b   , c,    d" | regex.split `\s*,\s*` }}
        /// ```
        /// ```html
        /// ["a", "b", "c", "d"]
        /// ```
        /// </remarks>
        public static ScriptArray Split(TemplateContext context, string text, string pattern, string? options = null)
        {
            if (context is null) throw new ArgumentNullException(nameof(context));
            if (text is null) throw new ArgumentNullException(nameof(text));
            if (pattern is null) throw new ArgumentNullException(nameof(pattern));

            var regex = new Regex(pattern, GetOptions(options), context.RegexTimeOut);
            context.CheckAbort();
            var match = regex.Match(text);
            var result = new ScriptArray();

            using var loopScope = context.EnterLoopScope();
            var span = context.CurrentSpan;

            if (!match.Success)
            {
                context.CheckAbort();
                StringFunctions.VerifyResultStringLength(context, text.Length);
                result.Add(text);
                return result;
            }

            var groupNumbers = regex.GetGroupNumbers();
            var prevAt = 0;
            long totalLength = 0;

            while (match.Success)
            {
                context.StepLoop(span);

                var segmentLength = match.Index - prevAt;
                totalLength += segmentLength;
                StringFunctions.VerifyResultStringLength(context, totalLength);
                result.Add(text.Substring(prevAt, segmentLength));

                var groupCount = match.Groups.Count;
                for (var i = 1; i < groupCount; i++)
                {
                    context.StepLoop(span);
                    // Regex.Split tests participation by slot but reads the value by number.
                    // These differ when the pattern uses sparse explicit group numbers.
                    if (match.Groups[groupNumbers[i]].Success)
                    {
                        var group = match.Groups[i];
                        totalLength += group.Length;
                        StringFunctions.VerifyResultStringLength(context, totalLength);
                        result.Add(group.Value);
                    }
                }

                prevAt = match.Index + match.Length;
                match = match.NextMatch();
            }

            var trailingLength = text.Length - prevAt;
            totalLength += trailingLength;
            StringFunctions.VerifyResultStringLength(context, totalLength);
            result.Add(text.Substring(prevAt, trailingLength));

            return result;
        }

        /// <summary>
        /// Converts any escaped characters in the input string.
        /// </summary>
        /// <param name="pattern">The input string containing the text to convert.</param>
        /// <returns>A string of characters with any escaped characters converted to their unescaped form.</returns>
        /// <remarks>
        /// ```scriban-html
        /// {{ "\\(abc\\.\\*\\)" | regex.unescape }}
        /// ```
        /// ```html
        /// (abc.*)
        /// ```
        /// </remarks>
        public static string Unescape(string pattern)
        {
            return Regex.Unescape(pattern);
        }

        private static RegexOptions GetOptions(string? options)
        {
            if (options is null)
            {
                return RegexOptions.None;
            }
            var regexOptions = RegexOptions.None;
            for (int i = 0; i < options.Length; i++)
            {
                switch (options[i])
                {
                    case 'i':
                        regexOptions |= RegexOptions.IgnoreCase;
                        break;
                    case 'm':
                        regexOptions |= RegexOptions.Multiline;
                        break;
                    case 's':
                        regexOptions |= RegexOptions.Singleline;
                        break;
                    case 'x':
                        regexOptions |= RegexOptions.IgnorePatternWhitespace;
                        break;
                }
            }
            return regexOptions;
        }
    }
}
