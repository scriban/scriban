// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

#nullable enable

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using System.Reflection;
using Scriban.Helpers;
using Scriban.Parsing;
using Scriban.Runtime;
using Scriban.Syntax;

namespace Scriban.Functions
{
    /// <summary>
    /// Math functions available through the object 'math' in scriban.
    /// </summary>
#if SCRIBAN_PUBLIC
    public
#else
    internal
#endif
    partial class MathFunctions : ScriptObject
    {
        private const string RandomTagKey = "random";

        /// <summary>Initializes the math functions available to templates.</summary>
        public MathFunctions()
        {
            // Preserve integer inputs before the public double overload can round them.
            Func<TemplateContext, SourceSpan, object?, object?, object?> divide = DivideValues;
            SetValue("divided_by", DynamicCustomFunction.Create(null, divide.Method), true);
        }

        /// <summary>
        /// Returns the absolute value of a specified number.
        /// </summary>
        /// <param name="context">The template context</param>
        /// <param name="span">The source span</param>
        /// <param name="value">The input value</param>
        /// <returns>The absolute value of the input value</returns>
        /// <remarks>
        /// ```scriban-html
        /// {{ -15.5| math.abs }}
        /// {{ -5| math.abs }}
        /// ```
        /// ```html
        /// 15.5
        /// 5
        /// ```
        /// </remarks>
        public static object? Abs(TemplateContext context, SourceSpan span, object? value)
        {
            if (value is null)
            {
                return null;
            }

            if (value is int)
            {
                // The absolute value of int.MinValue only fits in a long
                return (int)value == int.MinValue ? Math.Abs((long)(int)value) : (object)Math.Abs((int) value);
            }
            if (value is float)
            {
                return Math.Abs((float)value);
            }
            if (value is double)
            {
                return Math.Abs((double)value);
            }
            if (value is sbyte)
            {
                return Math.Abs((sbyte)value);
            }
            if (value is short)
            {
                return Math.Abs((short)value);
            }
            if (value is long)
            {
                // The absolute value of long.MinValue only fits in a BigInteger
                return (long)value == long.MinValue ? BigInteger.Abs((long)value) : (object)Math.Abs((long)value);
            }
            if (value is BigInteger)
            {
                return BigInteger.Abs((BigInteger)value);
            }
            if (value is decimal)
            {
                return Math.Abs((decimal)value);
            }

            // If it is a primitive it is already unsigned
            if (value.GetType().IsPrimitive)
            {
                return value;
            }

            // otherwise we don't have a number, throw an exception just in case
            throw new ScriptRuntimeException(span, $"The value `{context.FormatErrorValue(value)}` is not a number");
        }

        /// <summary>
        /// Returns the smallest integer greater than or equal to the specified number.
        /// </summary>
        /// <param name="value">The input value</param>
        /// <returns>The smallest integer greater than or equal to the specified number.</returns>
        /// <remarks>
        /// ```scriban-html
        /// {{ 4.6 | math.ceil }}
        /// {{ 4.3 | math.ceil }}
        /// ```
        /// ```html
        /// 5
        /// 5
        /// ```
        /// </remarks>
        public static double Ceil(double value)
        {
            return Math.Ceiling(value);
        }

        /// <summary>
        /// Divides the specified value by another value. A nonzero integer divisor rounds the result down.
        /// For integer inputs, templates divide exactly and return an `int`, `long`, or `BigInteger` as needed.
        /// For example, `9007199254740993 | math.divided_by 1` stays `9007199254740993`.
        /// </summary>
        /// <param name="context">The template context</param>
        /// <param name="span">The source span</param>
        /// <param name="value">The input value</param>
        /// <param name="divisor">The divisor value</param>
        /// <returns>The division of `value` by `divisor`.</returns>
        /// <remarks>
        /// ```scriban-html
        /// {{ 8.4 | math.divided_by 2.0 | math.round 1 }}
        /// {{ 8.4 | math.divided_by 2 }}
        /// ```
        /// ```html
        /// 4.2
        /// 4
        /// ```
        /// </remarks>
        public static object? DividedBy(TemplateContext context, SourceSpan span, double value, object? divisor)
        {
            var result = ScriptBinaryExpression.Evaluate(context, span, ScriptBinaryOperator.Divide, value, divisor);

            if (result is double quotient && TryGetInteger(divisor, out var integer))
            {
                // Preserve the existing runtime conversion for an int zero divisor.
                if (integer.IsZero || double.IsNaN(quotient) || double.IsInfinity(quotient))
                {
                    if (divisor is int) return (int)Math.Floor(quotient);
                    return result;
                }
                var floor = Math.Floor(quotient);
                if (floor >= int.MinValue && floor <= int.MaxValue)
                {
                    return (int) floor;
                }
                // long.MaxValue rounds up to 2^63 as a double, which does not fit in a long
                if (floor >= long.MinValue && floor < long.MaxValue)
                {
                    return (long) floor;
                }
            }
            return result;
        }

        private static object? DivideValues(TemplateContext context, SourceSpan span, object? value, object? divisor)
        {
            // DivRem truncates towards zero. Floor also rounds down negative fractions.
            if (value is int a && divisor is int b && b != 0)
            {
                // Widen before dividing so int.MinValue / -1 cannot overflow.
                var quotient = Math.DivRem((long)a, b, out var remainder);
                if (remainder != 0 && (a < 0) != (b < 0)) quotient--;
                return ScriptBinaryExpression.FitToBestInteger(quotient);
            }
            if (TryGetInteger(divisor, out var right) && !right.IsZero && TryGetInteger(value, out var left))
            {
                context.CheckAbort();
                var quotient = BigInteger.DivRem(left, right, out var remainder);
                if (!remainder.IsZero && left.Sign != right.Sign) quotient--;
                return ScriptBinaryExpression.FitToBestInteger(quotient);
            }

            return DividedBy(context, span, context.ToObject<double>(span, value), divisor);
        }

        private static bool TryGetInteger(object? value, out BigInteger integer)
        {
            switch (value)
            {
                case BigInteger big: integer = big; return true;
                case ulong unsigned: integer = unsigned; return true;
                case int number: integer = number; return true;
                case long number: integer = number; return true;
                case sbyte or byte or short or ushort or uint:
                    integer = Convert.ToInt64(value, CultureInfo.InvariantCulture);
                    return true;
                default:
                    integer = default;
                    return false;
            }
        }

        /// <summary>
        /// Returns the largest integer less than or equal to the specified number.
        /// </summary>
        /// <param name="value">The input value</param>
        /// <returns>The largest integer less than or equal to the specified number.</returns>
        /// <remarks>
        /// ```scriban-html
        /// {{ 4.6 | math.floor }}
        /// {{ 4.3 | math.floor }}
        /// ```
        /// ```html
        /// 4
        /// 4
        /// ```
        /// </remarks>
        public static double Floor(double value)
        {
            return Math.Floor(value);
        }

        // A new CultureInfo rebuilds its NumberFormatInfo on first use, which costs far more than formatting a number,
        // so keep one read-only instance per culture name (same data and user overrides as new CultureInfo(name)).
        // Validate culture names against installed/known cultures before touching CultureInfo so untrusted templates
        // cannot grow .NET's process-wide CultureData cache with synthetic BCP-47 private-use tags.
        private const int MaxFormatCultures = 128;
        private static readonly ConcurrentDictionary<string, CultureInfo> _formatCultures = new(StringComparer.OrdinalIgnoreCase);
        private static readonly Lazy<HashSet<string>> _knownCultureNames = new(CreateKnownCultureNames);

        private static HashSet<string> CreateKnownCultureNames()
        {
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { string.Empty };
            var cultures = CultureInfo.GetCultures(CultureTypes.AllCultures);
            foreach (var ci in cultures)
            {
                var name = ci.Name;
                if (string.IsNullOrEmpty(name))
                {
                    continue;
                }

                names.Add(name);

                // Also allow legacy <lang>-<region> aliases for installed <lang>-<Script>-<region> cultures
                // (e.g. zh-CN for zh-Hans-CN, zh-TW for zh-Hant-TW, sr-RS for sr-Cyrl-RS).
                var firstDash = name.IndexOf('-');
                if (firstDash > 0)
                {
                    var secondDash = name.IndexOf('-', firstDash + 1);
                    if (secondDash > firstDash + 1 && name.IndexOf('-', secondDash + 1) < 0 && secondDash - firstDash - 1 == 4)
                    {
                        names.Add(string.Concat(name.Substring(0, firstDash), "-", name.Substring(secondDash + 1)));
                    }
                }
            }

            // Well-known legacy aliases not enumerated directly by CultureInfo.GetCultures when non-invariant globalization is active.
            if (names.Count > 1)
            {
                names.Add("zh-CHS");
                names.Add("zh-CHT");
                names.Add("no");
            }

            return names;
        }

        private static void ValidateKnownCulture(string culture)
        {
            if (!_knownCultureNames.Value.Contains(culture))
            {
                var displayCulture = TemplateContext.FormatErrorString(culture);
                throw new CultureNotFoundException(nameof(culture), displayCulture, $"Culture `{displayCulture}` is not supported.");
            }
        }

        internal static CultureInfo GetCultureInfo(string culture)
        {
            if (culture.Length == 0)
            {
                return CultureInfo.InvariantCulture;
            }

            ValidateKnownCulture(culture);
            return CultureInfo.GetCultureInfo(culture);
        }

        internal static CultureInfo GetFormatCulture(string culture)
        {
            if (culture.Length == 0)
            {
                return CultureInfo.InvariantCulture;
            }

            if (_formatCultures.TryGetValue(culture, out var cultureInfo))
            {
                return cultureInfo;
            }

            ValidateKnownCulture(culture);
            cultureInfo = CultureInfo.ReadOnly(new CultureInfo(culture));
            return _formatCultures.Count < MaxFormatCultures ? _formatCultures.GetOrAdd(culture, cultureInfo) : cultureInfo;
        }

        /// <summary>
        /// Formats a number value with specified [.NET standard numeric format strings](https://docs.microsoft.com/en-us/dotnet/standard/base-types/standard-numeric-format-strings)
        /// </summary>
        /// <param name="context">The template context</param>
        /// <param name="span">The source span</param>
        /// <param name="value">The input value</param>
        /// <param name="format">The format string.</param>
        /// <param name="culture">The culture as a string (e.g `en-US`). By default the culture from <see cref="TemplateContext.CurrentCulture"/> is used</param>
        /// <returns>The largest integer less than or equal to the specified number.</returns>
        /// <remarks>
        /// ```scriban-html
        /// {{ 255 | math.format "X4" }}
        /// ```
        /// ```html
        /// 00FF
        /// ```
        /// </remarks>
        public static string Format(TemplateContext context, SourceSpan span, object? value, string? format, string? culture = null)
        {
            if (value is null)
            {
                return string.Empty;
            }
            format = format ?? string.Empty;
            var formattable = value as IFormattable;
            if (!IsNumber(value) || formattable is null)
            {
                throw new ScriptRuntimeException(span, $"Unexpected `{context.FormatErrorValue(value)}`. Must be a formattable number");
            }
            context.CheckAbort();
            StringFunctions.VerifyFormatPrecision(context, format);
            return formattable.ToString(format, culture is not null ? GetFormatCulture(culture) : context.CurrentCulture);
        }

        /// <summary>
        /// Returns a boolean indicating if the input value is a number
        /// </summary>
        /// <param name="value">The input value</param>
        /// <returns>**true** if the input value is a number; otherwise false.</returns>
        /// <remarks>
        /// ```scriban-html
        /// {{ 255 | math.is_number }}
        /// {{ "yo" | math.is_number }}
        /// {{ null | math.is_number }}
        /// ```
        /// ```html
        /// true
        /// false
        /// false
        /// ```
        /// </remarks>
        public static bool IsNumber(object? value)
        {
            return value is sbyte
                   || value is byte
                   || value is short
                   || value is ushort
                   || value is int
                   || value is uint
                   || value is long
                   || value is ulong
                   || value is float
                   || value is double
                   || value is decimal
                   || value is BigInteger;
        }

        /// <summary>
        /// Subtracts from the input value the `with` value
        /// </summary>
        /// <param name="context">The template context</param>
        /// <param name="span">The source span</param>
        /// <param name="value">The input value</param>
        /// <param name="with">The with value to subtract from `value`</param>
        /// <returns>The results of the subtraction: `value` - `with`</returns>
        /// <remarks>
        /// ```scriban-html
        /// {{ 255 | math.minus 5}}
        /// ```
        /// ```html
        /// 250
        /// ```
        /// </remarks>
        public static object? Minus(TemplateContext context, SourceSpan span, object? value, object? with)
        {
            return ScriptBinaryExpression.Evaluate(context, span, ScriptBinaryOperator.Subtract, value, with);
        }

        /// <summary>
        /// Performs the modulo of the input value with the `with` value
        /// </summary>
        /// <param name="context">The template context</param>
        /// <param name="span">The source span</param>
        /// <param name="value">The input value</param>
        /// <param name="with">The with value to module `value`</param>
        /// <returns>The results of the modulo: `value` % `with`</returns>
        /// <remarks>
        /// ```scriban-html
        /// {{ 11 | math.modulo 10}}
        /// ```
        /// ```html
        /// 1
        /// ```
        /// </remarks>
        public static object? Modulo(TemplateContext context, SourceSpan span, object? value, object? with)
        {
            return ScriptBinaryExpression.Evaluate(context, span, ScriptBinaryOperator.Modulus, value, with);
        }

        /// <summary>
        /// Performs the addition of the input value with the `with` value
        /// </summary>
        /// <param name="context">The template context</param>
        /// <param name="span">The source span</param>
        /// <param name="value">The input value</param>
        /// <param name="with">The with value to add to`value`</param>
        /// <returns>The results of the addition: `value` + `with`</returns>
        /// <remarks>
        /// ```scriban-html
        /// {{ 1 | math.plus 2}}
        /// ```
        /// ```html
        /// 3
        /// ```
        /// </remarks>
        public static object? Plus(TemplateContext context, SourceSpan span, object? value, object? with)
        {
            return ScriptBinaryExpression.Evaluate(context, span, ScriptBinaryOperator.Add, value, with);
        }

        /// <summary>
        /// Rounds a value to the nearest integer or to the specified number of fractional digits.
        /// </summary>
        /// <param name="value">The input value</param>
        /// <param name="precision">The number of fractional digits in the return value. Default is 0.</param>
        /// <returns>A value rounded to the nearest integer or to the specified number of fractional digits.</returns>
        /// <remarks>
        /// ```scriban-html
        /// {{ 4.6 | math.round }}
        /// {{ 4.3 | math.round }}
        /// {{ 4.5612 | math.round 2 }}
        /// ```
        /// ```html
        /// 5
        /// 4
        /// 4.56
        /// ```
        /// </remarks>
        public static double Round(double value, int precision = 0)
        {
            return Math.Round(value, precision);
        }

        /// <summary>
        /// Rounds a decimal up to an integer without converting it to a double.
        /// </summary>
        /// <param name="value">The decimal value to round.</param>
        /// <returns>The smallest integer greater than or equal to the value, as a decimal.</returns>
        /// <remarks>
        /// ```scriban-html
        /// {{ 12345678901234567.1m | math.ceil_decimal }}
        /// ```
        /// ```html
        /// 12345678901234568
        /// ```
        /// </remarks>
        public static decimal CeilDecimal(decimal value) => Math.Ceiling(value);

        /// <summary>
        /// Rounds a decimal down to an integer without converting it to a double.
        /// </summary>
        /// <param name="value">The decimal value to round.</param>
        /// <returns>The largest integer less than or equal to the value, as a decimal.</returns>
        /// <remarks>
        /// ```scriban-html
        /// {{ 12345678901234567.8m | math.floor_decimal }}
        /// ```
        /// ```html
        /// 12345678901234567
        /// ```
        /// </remarks>
        public static decimal FloorDecimal(decimal value) => Math.Floor(value);

        /// <summary>
        /// Rounds a decimal to the specified number of fractional digits, with ties to even.
        /// Unlike `math.round`, both the calculation and the result use decimal precision.
        /// </summary>
        /// <param name="value">The decimal value to round.</param>
        /// <param name="precision">The number of fractional digits, from 0 to 28. Defaults to 0.</param>
        /// <returns>The rounded decimal.</returns>
        /// <exception cref="ArgumentOutOfRangeException">The precision is outside 0 to 28.</exception>
        /// <remarks>
        /// ```scriban-html
        /// {{ 1.015m | math.round_decimal 2 }}
        /// {{ 1234567890123456.785m | math.round_decimal 2 }}
        /// ```
        /// ```html
        /// 1.02
        /// 1234567890123456.78
        /// ```
        /// </remarks>
        public static decimal RoundDecimal(decimal value, int precision = 0) => Math.Round(value, precision);

        /// <summary>
        /// Performs the multiplication of the input value with the `with` value
        /// </summary>
        /// <param name="context">The template context</param>
        /// <param name="span">The source span</param>
        /// <param name="value">The input value</param>
        /// <param name="with">The with value to multiply to`value`</param>
        /// <returns>The results of the multiplication: `value` * `with`</returns>
        /// <remarks>
        /// ```scriban-html
        /// {{ 2 | math.times 3}}
        /// ```
        /// ```html
        /// 6
        /// ```
        /// </remarks>
        public static object? Times(TemplateContext context, SourceSpan span, object? value, object? with)
        {
            return ScriptBinaryExpression.Evaluate(context, span, ScriptBinaryOperator.Multiply, value, with);
        }

        /// <summary>
        /// Creates a new UUID
        /// </summary>
        /// <returns>The created UUID, ex. 2dc55d50-3f6c-446a-87d0-a5a4eed23269</returns>
        /// <remarks>
        /// ```scriban-html
        /// {{ math.uuid }}
        /// ```
        /// ```html
        /// 1c0a4aa8-680e-4bd6-95e9-cdbec45ef057
        /// ```
        /// </remarks>
        public static string Uuid()
        {
            return Guid.NewGuid().ToString();
        }

        /// <summary>
        /// Creates a random number
        /// </summary>
        /// <param name="context">The template context</param>
        /// <param name="span">The source span</param>
        /// <param name="minValue">The inclusive lower bound of the random number returned</param>
        /// <param name="maxValue">The exclusive upper bound of the random number returned. maxValue must be greater than or equal to minValue.</param>
        /// <returns>A random number greater or equal to minValue and less than maxValue</returns>
        /// <remarks>
        /// ```scriban-html
        /// {{ math.random 1 10 }}
        /// ```
        /// ```html
        /// 7
        /// ```
        /// </remarks>
        public static object Random(TemplateContext context, SourceSpan span, int minValue, int maxValue)
        {
            if (minValue > maxValue)
            {
                throw new ScriptRuntimeException(span, "minValue must be greater than maxValue");
            }

            var currentTags = context.BuiltinState;
            if (!currentTags.TryGetValue(RandomTagKey, out var randomObject))
            {
                randomObject = new Random();
                currentTags.Add(RandomTagKey, randomObject);
            }

            var random = (Random)randomObject;
            return random.Next(minValue, maxValue);
        }
    }
}
