// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

#nullable enable

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Scriban.Runtime;
using Scriban.Syntax;

namespace Scriban.Functions
{
    /// <summary>
    /// A datetime object represents an instant in time, expressed as a date and time of day.
    ///
    /// | Name             | Description
    /// |--------------    |-----------------
    /// | `.kind`          | Indicates whether the time is local (`Local`), UTC (`Utc`) or unspecified (`Unspecified`)
    /// | `.year`          | Gets the year of a date object
    /// | `.month`         | Gets the month of a date object
    /// | `.day`           | Gets the day in the month of a date object
    /// | `.day_of_year`   | Gets the day within the year
    /// | `.hour`          | Gets the hour of the date object
    /// | `.minute`        | Gets the minute of the date object
    /// | `.second`        | Gets the second of the date object
    /// | `.millisecond`   | Gets the millisecond of the date object
    ///
    /// [:top:](#builtins)
    /// #### Binary operations
    ///
    /// The subtract operation `date1 - date2`: Subtract `date2` from `date1` and return a timespan internal object (see timespan object below).
    ///
    /// Other comparison operators(`==`, `!=`, `&lt;=`, `&gt;=`, `&lt;`, `&gt;`) are also working with date objects.
    ///
    /// A `timespan` and also the added to a `datetime` object.
    /// </summary>
    /// <seealso cref="Scriban.Runtime.ScriptObject" />
#if SCRIBAN_PUBLIC
    public
#else
    internal
#endif
    partial class DateTimeFunctions : ScriptObject, IScriptCustomFunction, IScriptFunctionInfo
    {
        private const string FormatKey = "format";

        // LimitToString and active context of the TemplateContext calling `date.to_string` or formatting a DateTime
        [ThreadStatic] private static int _toStringLimit;
        [ThreadStatic] private static TemplateContext? _toStringContext;

        // This is exposed as well as default_format
        public const string DefaultFormat = "%d %b %Y";

        [ScriptMemberIgnore]
        public static readonly ScriptVariable DateVariable = new ScriptVariableGlobal("date");

        // Code from DotLiquid https://github.com/dotliquid/dotliquid/blob/master/src/DotLiquid/Util/StrFTime.cs
        // Apache License, Version 2.0
        private static readonly Dictionary<char, (Func<DateTime, CultureInfo, string>, string?)> Formats = new Dictionary<char, (Func<DateTime, CultureInfo, string>, string?)>
        {
            { 'a', ((dateTime, cultureInfo) => dateTime.ToString("ddd", cultureInfo), "ddd") },
            { 'A', ((dateTime, cultureInfo) => dateTime.ToString("dddd", cultureInfo), "dddd") },
            { 'b', ((dateTime, cultureInfo) => dateTime.ToString("MMM", cultureInfo), "MMM") },
            { 'B', ((dateTime, cultureInfo) => dateTime.ToString("MMMM", cultureInfo), "MMMM") },
            { 'c', ((dateTime, cultureInfo) => dateTime.ToString("ddd MMM dd HH:mm:ss yyyy", cultureInfo), "ddd MMM dd HH:mm:ss yyyy") },
            { 'C', ((dateTime, cultureInfo) => (dateTime.Year / 100).ToString("D2", cultureInfo), null) },
            { 'd', ((dateTime, cultureInfo) => dateTime.ToString("dd", cultureInfo), "dd") },
            { 'D', ((dateTime, cultureInfo) => dateTime.ToString("MM/dd/yy", cultureInfo), "MM/dd/yy") },
            { 'e', ((dateTime, cultureInfo) => dateTime.ToString("%d", cultureInfo).PadLeft(2, ' '), "%d") },
            { 'F', ((dateTime, cultureInfo) => dateTime.ToString("yyyy-MM-dd", cultureInfo), "yyyy-MM-dd") },
            { 'h', ((dateTime, cultureInfo) => dateTime.ToString("MMM", cultureInfo), "MMM") },
            { 'H', ((dateTime, cultureInfo) => dateTime.ToString("HH", cultureInfo), "HH") },
            { 'I', ((dateTime, cultureInfo) => dateTime.ToString("hh", cultureInfo), "hh") },
            { 'j', ((dateTime, cultureInfo) => dateTime.DayOfYear.ToString("D3", cultureInfo), null) },
            { 'k', ((dateTime, cultureInfo) => dateTime.ToString("%H", cultureInfo).PadLeft(2, ' '), "%H") },
            { 'l', ((dateTime, cultureInfo) => dateTime.ToString("%h", cultureInfo).PadLeft(2, ' '), "%h") },
            { 'L', ((dateTime, cultureInfo) => dateTime.ToString("fff", cultureInfo), "fff") },
            { 'm', ((dateTime, cultureInfo) => dateTime.ToString("MM", cultureInfo), "MM") },
            { 'M', ((dateTime, cultureInfo) => dateTime.ToString("mm", cultureInfo), "mm") },
            { 'n', ((dateTime, cultureInfo) => "\n", null) },
            { 'N', ((dateTime, cultureInfo) => dateTime.ToString("fffffff00", cultureInfo), "fffffff00") },
            { 'p', ((dateTime, cultureInfo) => dateTime.ToString("tt", cultureInfo), "tt") },
            { 'P', ((dateTime, cultureInfo) => dateTime.ToString("tt", cultureInfo).ToLowerInvariant(), "tt") },
            { 'r', ((dateTime, cultureInfo) => dateTime.ToString("hh:mm:ss tt", cultureInfo), "hh:mm:ss tt") },
            { 'R', ((dateTime, cultureInfo) => dateTime.ToString("HH:mm", cultureInfo), "HH:mm") },
            { 's', ((dateTime, cultureInfo) => ((dateTime.ToUniversalTime().Ticks - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).Ticks) / TimeSpan.TicksPerSecond).ToString(cultureInfo), null) },
            { 'S', ((dateTime, cultureInfo) => dateTime.ToString("ss", cultureInfo), "ss") },
            { 't', ((dateTime, cultureInfo) => "\t", null) },
            { 'T', ((dateTime, cultureInfo) => dateTime.ToString("HH:mm:ss", cultureInfo), "HH:mm:ss") },
            { 'u', ((dateTime, cultureInfo) => ((dateTime.DayOfWeek == DayOfWeek.Sunday) ? 7 : (int) dateTime.DayOfWeek).ToString(cultureInfo), null) },
            { 'U', ((dateTime, cultureInfo) => GetWeekOfYear(dateTime, cultureInfo, DayOfWeek.Sunday).ToString("D2", cultureInfo), null) },
            { 'v', ((dateTime, cultureInfo) => string.Format(CultureInfo.InvariantCulture, "{0,2}-{1}-{2:D4}", dateTime.Day, dateTime.ToString("MMM", CultureInfo.InvariantCulture).ToUpper(), dateTime.Year), null) },
            { 'V', ((dateTime, cultureInfo) => GetIsoWeekOfYear(dateTime, cultureInfo.Calendar).ToString("D2", cultureInfo), null) },
            { 'W', ((dateTime, cultureInfo) => GetWeekOfYear(dateTime, cultureInfo, DayOfWeek.Monday).ToString("D2", cultureInfo), null) },
            { 'w', ((dateTime, cultureInfo) => ((int) dateTime.DayOfWeek).ToString(cultureInfo), null) },
            { 'x', ((dateTime, cultureInfo) => dateTime.ToString("d", cultureInfo), "d") },
            { 'X', ((dateTime, cultureInfo) => dateTime.ToString("T", cultureInfo), "T") },
            { 'y', ((dateTime, cultureInfo) => dateTime.ToString("yy", cultureInfo), "yy") },
            { 'Y', ((dateTime, cultureInfo) => dateTime.ToString("yyyy", cultureInfo), "yyyy") },
            { 'Z', ((dateTime, cultureInfo) => dateTime.ToString("zzz", cultureInfo), "zzz") },
            { '%', ((dateTime, cultureInfo) => "%", null) }
        };

        /// <summary>
        /// Gets the week of the year for <c>%U</c> and <c>%W</c>: week 1 starts on the first
        /// <paramref name="firstDayOfWeek"/> of the year and the days before it are in week 0.
        /// </summary>
        private static int GetWeekOfYear(DateTime dateTime, CultureInfo cultureInfo, DayOfWeek firstDayOfWeek)
        {
            if (cultureInfo.Calendar is not GregorianCalendar)
            {
                return cultureInfo.Calendar.GetWeekOfYear(dateTime, cultureInfo.DateTimeFormat.CalendarWeekRule, firstDayOfWeek);
            }

            // Calendar.GetWeekOfYear never returns 0.
            var daysSinceFirstDayOfWeek = ((int)dateTime.DayOfWeek - (int)firstDayOfWeek + 7) % 7;
            return (dateTime.DayOfYear + 6 - daysSinceFirstDayOfWeek) / 7;
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="DateTimeFunctions"/> class.
        /// </summary>
        public DateTimeFunctions()
        {
            SetValue("default_format", DefaultFormat, true);
            SetValue(FormatKey, DefaultFormat, false);
            Format = DefaultFormat;
            CreateImportFunctions();
        }

        /// <summary>
        /// Gets or sets the format used to format all dates
        /// </summary>
        public string Format
        {
            get => GetSafeValue<string>(FormatKey) ?? DefaultFormat;
            set => SetValue(FormatKey, value, false);
        }

        /// <summary>
        /// Returns a datetime object of the current local time, including the hour, minutes, seconds and milliseconds.
        /// </summary>
        /// <remarks>
        /// ```scriban-html
        /// {{ date.now.kind }}
        /// ```
        /// ```html
        /// Local
        /// ```
        /// </remarks>
        public static DateTime Now() => DateTime.Now;

        /// <summary>
        /// Returns a datetime object of the current UTC time, including the hour, minutes, seconds and milliseconds.
        /// </summary>
        /// <remarks>
        /// ```scriban-html
        /// {{ date.utc_now.kind }}
        /// ```
        /// ```html
        /// Utc
        /// ```
        /// </remarks>
        public static DateTime UtcNow() => DateTime.UtcNow;

        /// <summary>
        /// Adds the specified number of days to the input date.
        /// </summary>
        /// <param name="date">The date.</param>
        /// <param name="days">The days.</param>
        /// <returns>A new date</returns>
        /// <remarks>
        /// ```scriban-html
        /// {{ date.parse '2016/01/05' | date.add_days 1 }}
        /// ```
        /// ```html
        /// 06 Jan 2016
        /// ```
        /// </remarks>
        public static DateTime AddDays(DateTime date, double days)
        {
            return date.AddDays(days);
        }

        /// <summary>
        /// Adds the specified number of months to the input date.
        /// </summary>
        /// <param name="date">The date.</param>
        /// <param name="months">The months.</param>
        /// <returns>A new date</returns>
        /// <remarks>
        /// ```scriban-html
        /// {{ date.parse '2016/01/05' | date.add_months 1 }}
        /// ```
        /// ```html
        /// 05 Feb 2016
        /// ```
        /// </remarks>
        public static DateTime AddMonths(DateTime date, int months)
        {
            return date.AddMonths(months);
        }

        /// <summary>
        /// Adds the specified number of years to the input date.
        /// </summary>
        /// <param name="date">The date.</param>
        /// <param name="years">The years.</param>
        /// <returns>A new date</returns>
        /// <remarks>
        /// ```scriban-html
        /// {{ date.parse '2016/01/05' | date.add_years 1 }}
        /// ```
        /// ```html
        /// 05 Jan 2017
        /// ```
        /// </remarks>
        public static DateTime AddYears(DateTime date, int years)
        {
            return date.AddYears(years);
        }

        /// <summary>
        /// Adds the specified number of hours to the input date.
        /// </summary>
        /// <param name="date">The date.</param>
        /// <param name="hours">The hours.</param>
        /// <returns>A new date</returns>
        public static DateTime AddHours(DateTime date, double hours)
        {
            return date.AddHours(hours);
        }

        /// <summary>
        /// Adds the specified number of minutes to the input date.
        /// </summary>
        /// <param name="date">The date.</param>
        /// <param name="minutes">The minutes.</param>
        /// <returns>A new date</returns>
        public static DateTime AddMinutes(DateTime date, double minutes)
        {
            return date.AddMinutes(minutes);
        }

        /// <summary>
        /// Adds the specified number of seconds to the input date.
        /// </summary>
        /// <param name="date">The date.</param>
        /// <param name="seconds">The seconds.</param>
        /// <returns>A new date</returns>
        public static DateTime AddSeconds(DateTime date, double seconds)
        {
            return date.AddSeconds(seconds);
        }

        /// <summary>
        /// Adds the specified number of milliseconds to the input date.
        /// </summary>
        /// <param name="date">The date.</param>
        /// <param name="millis">The milliseconds.</param>
        /// <returns>A new date</returns>
        public static DateTime AddMilliseconds(DateTime date, double millis)
        {
            return date.AddMilliseconds(millis);
        }

        private static readonly Regex PlusFollowedByNumberRegex = new Regex(@"\+\d");

        private static string? ParseCustomFormat(CultureInfo culture, string? pattern, out CultureInfo cultureOverride, ref DateTimeStyles styles, int limitToString = 0, TemplateContext? context = null)
        {
            cultureOverride = culture;
            if (pattern is null)
            {
                return null;
            }

            // Parsing uses one culture for the entire pattern. Resolve it before expanding
            // culture-specific patterns, even when %g appears after %x or %X.
            for (int i = 0; i < pattern.Length - 1; i++)
            {
                if (pattern[i] == '%')
                {
                    i++;
                    if (pattern[i] == 'g')
                    {
                        cultureOverride = CultureInfo.InvariantCulture;
                        break;
                    }
                }
            }

            var builder = new StringBuilder();
            for (int i = 0; i < pattern.Length; i++)
            {
                context?.CheckAbort();
                var c = pattern[i];
                if (c == '%' && (i + 1) < pattern.Length)
                {
                    i++;
                    var flag = ReadFlag(pattern, ref i);
                    var format = pattern[i];

                    // The invariant culture override was resolved before expanding patterns.
                    if (format == 'g')
                    {
                        continue;
                    }

                    if (Formats.TryGetValue(format, out var formatterPair))
                    {
                        if (formatterPair.Item2 is null)
                        {
                            throw new ArgumentException($"The pattern %{format} is not supported for the parse method", nameof(pattern));
                        }
                        var expanded = ExpandStandardFormat(formatterPair.Item2, cultureOverride);
                        if (flag is '-' or '_' && expanded.Length == 2 && PaddedNumberFormats.IndexOf(format) >= 0)
                        {
                            // "dd" only accepts two digits, "%d" accepts one or two.
                            if (expanded[0] != '%') expanded = "%" + expanded[1];
                            if (flag == '_') styles |= DateTimeStyles.AllowLeadingWhite | DateTimeStyles.AllowInnerWhite;
                        }
                        StringFunctions.VerifyResultStringLength(limitToString, (long)builder.Length + expanded.Length);
                        builder.Append(expanded);
                    }
                    else
                    {
                        StringFunctions.VerifyResultStringLength(limitToString, (long)builder.Length + 2);
                        builder.Append('%');
                        builder.Append(format);
                    }
                }
                else
                {
                    StringFunctions.VerifyResultStringLength(limitToString, (long)builder.Length + 1);
                    builder.Append(c);
                }
            }
            return builder.ToString();
        }

        /// <summary>
        /// Standard format specifiers only keep their meaning when they are the entire format string, so they are
        /// expanded to the equivalent custom pattern before being combined with other specifiers.
        /// </summary>
        private static string ExpandStandardFormat(string format, CultureInfo culture) => format switch
        {
            "d" => culture.DateTimeFormat.ShortDatePattern,
            "T" => culture.DateTimeFormat.LongTimePattern,
            _ => format,
        };

        private static DateTime? ParseDateTime(TemplateContext context, string? text, string? pattern = null, string? culture = null, bool liquid = false)
        {
            if (text is null || text.Length == 0)
            {
                return null;
            }

            bool hasOffset = PlusFollowedByNumberRegex.IsMatch(text);
            bool hasZ = text.TrimEnd().EndsWith("Z", StringComparison.OrdinalIgnoreCase);
            var dateTimeStyle = hasOffset || hasZ ? DateTimeStyles.None : DateTimeStyles.AssumeLocal;

            var currentCulture = (culture is not null ? MathFunctions.GetCultureInfo(culture) : context.CurrentCulture) ?? context.CurrentCulture;
            var customFormat = ParseCustomFormat(currentCulture, pattern, out var inputCulture, ref dateTimeStyle, context.LimitToString, context);

            var result = new DateTime();
            if (customFormat is not null)
            {
                if (hasOffset || hasZ)
                {
                    if (DateTimeOffset.TryParseExact(text, customFormat, inputCulture, dateTimeStyle, out var dateTimeOffset))
                    {
                        result = dateTimeOffset.LocalDateTime;
                    }
                }
                else if (DateTime.TryParseExact(text, customFormat, inputCulture, dateTimeStyle, out result))
                {

                }
            }
            else
            {
                if (hasOffset || hasZ)
                {
                    if (DateTimeOffset.TryParse(text, inputCulture, dateTimeStyle, out var dateTimeOffset))
                    {
                        return dateTimeOffset.LocalDateTime;
                    }
                }
                else if (DateTime.TryParse(text, inputCulture, dateTimeStyle, out result))
                {
                    return result;
                }

                // Native date.parse returns the default date on failure; Liquid preserves its input.
                if (liquid) return null;
            }
            return result;
        }

        /// <summary>
        /// Parses the specified input string to a date object.
        /// The patterns `%x` and `%X` use the culture's short date and long time patterns and can be combined.
        /// The modifier `%g` selects invariant culture for the entire input pattern, regardless of its position.
        /// For two-digit numeric fields, `-` and `_` accept one or two digits. Using `_` also allows leading and inner whitespace
        /// throughout the input, so `%_d/%_m/%Y` can read ` 5/ 1/2016`. Use `%Y` with four digits for the full year.
        /// Inputs with `Z` or an explicit UTC offset are converted to the host's local time, which can change the calendar date.
        /// For example, `2021/11/30 09:50:23Z` and `20/01/2022 08:32:48 +00:00` (with culture `en-GB`) represent UTC instants,
        /// but their rendered dates depend on the host's time zone. The examples below omit offsets so their dates do not depend on the time zone.
        /// </summary>
        /// <param name="context">The template context.</param>
        /// <param name="text">A text representing a date.</param>
        /// <param name="pattern">The date format pattern. See `to_string` method about the format of a pattern.</param>
        /// <param name="culture">The culture used to format the datetime. Default is current culture.</param>
        /// <returns>A date object</returns>
        /// <remarks>
        /// ```scriban-html
        /// {{ date.parse '2016/01/05' }}
        /// {{ date.parse '2018--06--17' '%Y--%m--%d' }}
        /// {{ date.parse '2021/11/30 09:50:23' }}
        /// {{ date.parse '20/01/2022 08:32:48' culture:'en-GB' }}
        /// ```
        /// ```html
        /// 05 Jan 2016
        /// 17 Jun 2018
        /// 30 Nov 2021
        /// 20 Jan 2022
        /// ```
        /// </remarks>
        public static DateTime? Parse(TemplateContext context, string? text, string? pattern = null, string? culture = null)
        {
            return ParseDateTime(context, text, pattern, culture);
        }

        /// <summary>
        /// Parses the specified input string to a formatted date string.
        /// </summary>
        /// <param name="context">The template context.</param>
        /// <param name="text">A text representing a date.</param>
        /// <param name="output_pattern">The output date format pattern. See `to_string` method about the format of a pattern.</param>
        /// <param name="output_culture">The culture used to format the datetime. Default is current culture.</param>
        /// <param name="input_pattern">The input date format pattern. See `to_string` method about the format of a pattern.</param>
        /// <param name="input_culture">The culture used to parse the input datetime. Default is current culture.</param>
        /// <returns>A formatted date string</returns>
        /// <remarks>
        /// ```scriban-html
        /// {{ date.parse_to_string '2016/01/05' '%Y--%m--%d' }}
        /// {{ "03 14, 2016" | date.parse_to_string "%b %d, %y" input_pattern: "%m %d, %Y" }}
        /// {{ "2025-01-01 14:01:23" | date.parse_to_string "%r" input_pattern: "%Y-%m-%d %k:%M:%S" }}
        /// {{ "03/01/2025 14:01:23" | date.parse_to_string "%F" input_culture:'en-US' output_culture:'en-GB' }}
        /// ```
        /// ```html
        /// 2016--01--05
        /// Mar 14, 16
        /// 02:01:23 PM
        /// 2025-03-01
        /// ```
        /// </remarks>
        public static string? ParseToString(TemplateContext context, string? text, string? output_pattern = null, string? output_culture = null, string? input_pattern = null, string? input_culture = null)
        {
            var datetime = ParseDateTime(context, text, input_pattern, input_culture);
            if (datetime is null)
            {
                return null;
            }
            var outputCulture = (output_culture is not null ? MathFunctions.GetCultureInfo(output_culture) : context.CurrentCulture) ?? context.CurrentCulture;
            return FormatDateTime(datetime.Value, output_pattern ?? DefaultFormat, outputCulture, context.LimitToString, context);
        }

        public override IScriptObject Clone(bool deep)
        {
            var dateFunctions = (DateTimeFunctions)base.Clone(deep);
            // This is important to call the CreateImportFunctions as it is instance specific (using DefaultFormat from `date` object)
            dateFunctions.CreateImportFunctions();
            return dateFunctions;
        }

        /// <summary>
        /// Converts a datetime object to a textual representation using the specified format string.
        ///
        /// By default, if you are using a date, it will use the format specified by `date.format` which defaults to `date.default_format` (readonly) which default to `%d %b %Y`
        ///
        /// You can override the format used for formatting all dates by assigning the a new format: `date.format = '%a %b %e %T %Y';`
        ///
        /// You can recover the default format by using `date.format = date.default_format;`
        ///
        /// By default, the to_string format is using the **current culture**, but you can switch to an invariant culture by using the modifier `%g`
        ///
        /// For example, using `%g %d %b %Y` will output the date using an invariant culture.
        ///
        /// If you are using `%g` alone, it will output the date with `date.format` using an invariant culture.
        ///
        /// Suppose that `date.now` would return the date `2013-09-12 22:49:27 +0530`, the following table explains the format modifiers:
        ///
        /// | Format | Result            | Description
        /// |--------|-------------------|--------------------------------------------
        /// | `"%a"` |  `"Thu"`          | Name of week day in short form of the
        /// | `"%A"` |  `"Thursday"`     | Week day in full form of the time
        /// | `"%b"` |  `"Sep"`          | Month in short form of the time
        /// | `"%B"` |  `"September"`    | Month in full form of the time
        /// | `"%c"` |                   | Date and time (%a %b %e %T %Y)
        /// | `"%C"` |  `"20"`           | Century of the time
        /// | `"%d"` |  `"12"`           | Day of the month of the time
        /// | `"%D"` |  `"09/12/13"`     | Date (%m/%d/%y)
        /// | `"%e"` |  `"12"`           | Day of the month, blank-padded ( 1..31)
        /// | `"%F"` |  `"2013-09-12"`   | ISO 8601 date (%Y-%m-%d)
        /// | `"%h"` |  `"Sep"`          | Alias for %b
        /// | `"%H"` |  `"22"`           | Hour of the time in 24 hour clock format
        /// | `"%I"` |  `"10"`           | Hour of the time in 12 hour clock format
        /// | `"%j"` |  `"255"`          | Day of the year (001..366) (3 digits, left padded with zero)
        /// | `"%k"` |  `"22"`           | Hour of the time in 24 hour clock format, blank-padded ( 0..23)
        /// | `"%l"` |  `"10"`           | Hour of the time in 12 hour clock format, blank-padded ( 0..12)
        /// | `"%L"` |  `"000"`          | Millisecond of the time (3 digits, left padded with zero)
        /// | `"%m"` |  `"09"`           | Month of the time
        /// | `"%M"` |  `"49"`           | Minutes of the time (2 digits, left padded with zero e.g 01 02)
        /// | `"%n"` |                   | Newline character (\n)
        /// | `"%N"` |  `"000000000"`    | Nanoseconds of the time (9 digits, left padded with zero)
        /// | `"%p"` |  `"PM"`           | Gives AM / PM of the time
        /// | `"%P"` |  `"pm"`           | Gives am / pm of the time
        /// | `"%r"` |  `"10:49:27 PM"`  | Long time in 12 hour clock format (%I:%M:%S %p)
        /// | `"%R"` |  `"22:49"`        | Short time in 24 hour clock format (%H:%M)
        /// | `"%s"` |                   | Number of seconds since 1970-01-01 00:00:00 +0000
        /// | `"%S"` |  `"27"`           | Seconds of the time
        /// | `"%t"` |                   | Tab character (\t)
        /// | `"%T"` |  `"22:49:27"`     | Long time in 24 hour clock format (%H:%M:%S)
        /// | `"%u"` |  `"4"`            | Day of week of the time (from 1 for Monday to 7 for Sunday)
        /// | `"%U"` |  `"36"`           | Week number of the current year, starting with the first Sunday as the first day of the first week (00..53)
        /// | `"%v"` |  `"12-SEP-2013"`  | VMS date (%e-%b-%Y) (culture invariant)
        /// | `"%V"` |  `"37"`           | ISO 8601 week (01..53) for Gregorian calendars: a week belongs to the year of its Thursday, so 2024-12-30 is week 01. Other calendars retain their Monday-based first-four-day week rule.
        /// | `"%W"` |  `"36"`           | Week number of the current year, starting with the first Monday as the first day of the first week (00..53)
        /// | `"%w"` |  `"4"`            | Day of week of the time (from 0 for Sunday to 6 for Saturday)
        /// | `"%x"` |                   | Preferred representation for the date alone, no time
        /// | `"%X"` |                   | Preferred representation for the time alone, no date
        /// | `"%y"` |  `"13"`           | Gives year without century of the time
        /// | `"%Y"` |  `"2013"`         | Year of the time
        /// | `"%Z"` |  `"+05:30"`       | Gives Time Zone of the time
        /// | `"%%"` |  `"%"`            | Output the character `%`
        ///
        /// A flag between `%` and the letter changes how the value is written: `-` removes the padding of a number, `_` pads it with spaces, `0` pads it with zeros, and `^` converts the value to upper case. For example, `%-d/%-m` gives `5/1` for 2016-01-05 and `%^b` gives `JAN`.
        ///
        /// For Gregorian calendars, `%U` and `%W` count from the first Sunday and Monday respectively, not the culture's week rule. For example, 2016-01-01 gives `00 00` and 2016-01-05 gives `01 01` (previously `02 02` with invariant culture). Other calendars retain their week rules.
        ///
        /// Note that the format is using a good part of the ruby format ([source](http://apidock.com/ruby/DateTime/strftime))
        /// ```scriban-html
        /// {{ date.parse '2016/01/05' | date.to_string '%d %b %Y' }}
        /// {{ date.parse '2016/01/05' | date.to_string '%d %B %Y' 'fr-FR' }}
        /// {{ date.parse '2016/01/05' | date.to_string '%B %-d, %Y' }}
        /// ```
        /// ```html
        /// 05 Jan 2016
        /// 05 janvier 2016
        /// January 5, 2016
        /// ```
        /// </summary>
        /// <param name="datetime">The input datetime to format</param>
        /// <param name="pattern">The date format pattern.</param>
        /// <param name="culture">The culture used to format the datetime</param>
        /// <returns>
        /// A <see cref="System.String" /> that represents this instance.
        /// </returns>
        public virtual string? ToString(DateTime? datetime, string pattern, CultureInfo culture)
        {
            if (pattern is null) throw new ArgumentNullException(nameof(pattern));
            if (!datetime.HasValue) return null;

            // If pattern is %g only, use the default date
            if (pattern == "%g")
            {
                pattern = "%g " + Format;
            }

            return FormatDateTime(datetime.Value, pattern, culture, _toStringLimit, _toStringContext);
        }

        internal string? ToString(TemplateContext context, DateTime? datetime, string pattern, CultureInfo culture)
        {
            // Pass LimitToString and active context to FormatDateTime through ToString, which has no TemplateContext parameter
            var previousLimit = _toStringLimit;
            var previousContext = _toStringContext;
            _toStringLimit = context.LimitToString;
            _toStringContext = context;
            try
            {
                return ToString(datetime, pattern, culture);
            }
            finally
            {
                _toStringLimit = previousLimit;
                _toStringContext = previousContext;
            }
        }

        private static int GetIsoWeekOfYear(DateTime dateTime, Calendar calendar)
        {
            if (calendar is not GregorianCalendar)
            {
                return calendar.GetWeekOfYear(dateTime, CalendarWeekRule.FirstFourDayWeek, DayOfWeek.Monday);
            }

            // An ISO 8601 week belongs to the year that contains its Thursday.
            // Calendar.GetWeekOfYear returns 53 for the last days of December that are already in week 1.
            var daysSinceMonday = ((int)dateTime.DayOfWeek + 6) % 7;
            var thursday = dateTime.AddDays(3 - daysSinceMonday);
            return (thursday.DayOfYear - 1) / 7 + 1;
        }

        // The specifiers that write a number padded with zeros or spaces. The zeros of the fractions %L and %N are not padding.
        private const string PaddedNumberFormats = "CdeHIjklmMSUVWyY";

        /// <summary>
        /// Moves <paramref name="index"/> from a flag to its specifier, for example from <c>-</c> to <c>d</c> in <c>%-d</c>.
        /// Returns null and keeps the index if there is no flag or no known specifier after it.
        /// </summary>
        private static char? ReadFlag(string pattern, ref int index)
        {
            var flag = pattern[index];
            if (flag is not ('-' or '_' or '0' or '^') || index + 1 >= pattern.Length) return null;

            var format = pattern[index + 1];
            if (format == '%' || !Formats.ContainsKey(format)) return null;

            index++;
            return flag;
        }

        private static string ApplyFlag(string text, char format, char flag, CultureInfo culture)
        {
            if (flag == '^') return text.ToUpper(culture);
            if (PaddedNumberFormats.IndexOf(format) < 0) return text;

            var number = text.TrimStart(' ', '0');
            if (number.Length == 0) number = "0";
            return flag == '-' ? number : number.PadLeft(text.Length, flag == '_' ? ' ' : '0');
        }

        private static string FormatDateTime(DateTime datetime, string pattern, CultureInfo culture, int limitToString, TemplateContext? context = null)
        {
            var builder = new StringBuilder();

            for (int i = 0; i < pattern.Length; i++)
            {
                context?.CheckAbort();
                var c = pattern[i];
                if (c == '%' && (i + 1) < pattern.Length)
                {
                    i++;
                    var flag = ReadFlag(pattern, ref i);
                    var format = pattern[i];

                    // Switch to invariant culture
                    if (format == 'g')
                    {
                        culture = CultureInfo.InvariantCulture;
                        continue;
                    }

                    if (Formats.TryGetValue(format, out var formatterPair))
                    {
                        var formatter = formatterPair.Item1;
                        var text = formatter.Invoke(datetime, culture);
                        if (flag is not null)
                        {
                            text = ApplyFlag(text, format, flag.Value, culture);
                        }
                        StringFunctions.VerifyResultStringLength(limitToString, (long)builder.Length + text.Length);
                        builder.Append(text);
                    }
                    else
                    {
                        StringFunctions.VerifyResultStringLength(limitToString, (long)builder.Length + 2);
                        builder.Append('%');
                        builder.Append(format);
                    }
                }
                else
                {
                    StringFunctions.VerifyResultStringLength(limitToString, (long)builder.Length + 1);
                    builder.Append(c);
                }
            }

            return builder.ToString();
        }

        public virtual object? Invoke(TemplateContext context, ScriptNode? callerContext, ScriptArray arguments, ScriptBlockStatement? blockStatement)
        {
            var callerSpan = callerContext?.Span ?? context.CurrentSpan;
            // If we access `date` without any parameter, it calls by default the "parse" function
            // otherwise it is the 'date' object itself
            switch (arguments.Count)
            {
                case 0:
                    return this;
                case 1:
                    var text = context.ObjectToString(arguments[0]);
                    return text is null ? null : ParseDateTime(context, text);
                case 2 when context.IsLiquid:
                    return LiquidDate(context, arguments[0], context.ObjectToString(arguments[1]));
                default:
                    throw new ScriptRuntimeException(callerSpan, $"Invalid number of parameters `{arguments.Count}` for `date` object/function.");
            }
        }

        internal string? LiquidDate(TemplateContext context, object? text, string? output_pattern = null, string? output_culture = null, string? input_pattern = null, string? input_culture = null)
        {
            // Retain the extra arguments accepted by translated date.parse_to_string calls.
            if (output_culture is not null || input_pattern is not null || input_culture is not null)
            {
                return ParseToString(context, context.ObjectToString(text), output_pattern, output_culture, input_pattern, input_culture);
            }

            if (text is null || output_pattern is null || output_pattern.Length == 0) return context.ObjectToString(text);

            // Formatting a DateTime as text before parsing it would discard the time.
            if (text is DateTime date) return ToString(context, date, output_pattern, context.CurrentCulture);
            var input = context.ObjectToString(text);
            var parsed = input is "now" or "today" ? Now() : ParseDateTime(context, input, liquid: true);
            return parsed is null ? input : ToString(context, parsed, output_pattern, context.CurrentCulture);
        }

        public int RequiredParameterCount => 0;

        public int ParameterCount => 0;

        public ScriptVarParamKind VarParamKind => ScriptVarParamKind.Direct;

        public Type ReturnType => typeof(object);

        private const string Parameter1Name = "text";

        public ScriptParameterInfo GetParameterInfo(int index)
        {
            return new ScriptParameterInfo(typeof(object), Parameter1Name);
        }

#if !SCRIBAN_NO_ASYNC
        public ValueTask<object?> InvokeAsync(TemplateContext context, ScriptNode? callerContext, ScriptArray arguments, ScriptBlockStatement? blockStatement)
        {
            return new ValueTask<object?>(Invoke(context, callerContext, arguments, blockStatement));
        }
#endif

        [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "Importing a known delegate with a compile-time-known target method.")]
        private void CreateImportFunctions()
        {
            // This function is very specific, as it is calling a member function of this instance
            // in order to retrieve the `date.format`. Write directly to Store so cloning a read-only
            // DateTimeFunctions instance can still rebind `to_string` to the cloned instance.
            Store["to_string"] = new InternalValue(DynamicCustomFunction.Create(new Func<TemplateContext, DateTime?, string, string?, string?>(ToStringTrampoline)), true);
        }

        private string? ToStringTrampoline(TemplateContext context, DateTime? date, string pattern, string? culture = null)
        {
            var cultureObject = culture is not null ? MathFunctions.GetCultureInfo(culture) : null;
            return ToString(context, date, pattern, cultureObject ?? context.CurrentCulture);
        }
    }
}
