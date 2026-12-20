// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

#nullable enable

using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Numerics;
using System.Reflection; // Leave this as it is required by some .NET targets
using System.Text;
using Scriban.Functions;
using Scriban.Helpers;
using Scriban.Parsing;
using Scriban.Runtime;
using Scriban.Syntax;

namespace Scriban
{
#if SCRIBAN_PUBLIC
    public
#else
    internal
#endif
    partial class TemplateContext : IFormatProvider
    {
        public object? GetFormat(Type? formatType)
        {
            return CurrentCulture.GetFormat(formatType);
        }

        /// <summary>
        /// Returns a boolean indicating whether the against object is empty (array/list count = 0, null, or no members for a dictionary/script object)
        /// </summary>
        /// <param name="span"></param>
        /// <param name="against"></param>
        /// <returns></returns>
        public virtual object? IsEmpty(SourceSpan span, object? against)
        {
            if (against is null)
            {
                return null;
            }
            if (against is IList)
            {
                return ((IList)against).Count == 0;
            }
            if (against is IEnumerable)
            {
                return !((IEnumerable)against).GetEnumerator().MoveNext();
            }
            if (against.GetType().IsPrimitiveOrDecimal())
            {
                return false;
            }
            return GetMemberAccessor(against).GetMemberCount(this, span, against) > 0;
        }

        public virtual IList? ToList(SourceSpan span, object? value)
        {
            CheckAbort();
            if (value is null)
            {
                return null;
            }

            if (value is IList list && value is not ScriptRange)
            {
                return list;
            }
            var iterator = value as IEnumerable;
            if (iterator is null)
            {
                throw new ScriptRuntimeException(span, $"Unexpected list value. Expecting an array, list or iterator. Unable to convert to a list.");
            }

            var result = new ScriptArray();
            using var loopScope = EnterLoopScope();
            var loopType = iterator is System.Linq.IQueryable ? LoopType.Queryable : LoopType.Default;
            foreach (var item in iterator)
            {
                StepLoop(span, loopType);
                result.Add(item);
            }
            return result;
        }

        private int _objectToStringLevel;
        private int _currentToStringLength;
        private string? _concatenationOperand;
        private (ScriptObject? Value, string? Format) _scriptObjectFormat;
        private long _currentOutputLength;
        private bool _hasOutputLimitEllipsis;
        private int _renderDepth;
        private int _objectCompareLevel;

        /// <summary>
        /// Called when comparing nested structures (e.g arrays) to guard against deep nesting or reference loops.
        /// </summary>
        internal void EnterObjectCompare(SourceSpan span)
        {
            _objectCompareLevel++;
            if (ObjectRecursionLimit != 0 && _objectCompareLevel > ObjectRecursionLimit)
            {
                _objectCompareLevel--;
                throw ScriptRuntimeException.CreateLimitException(span, "Structure is too deeply nested or contains reference loops.");
            }
        }

        internal const int MaxErrorValueLength = 256;

        internal static string FormatErrorString(string? text)
        {
            if (text is null)
            {
                return string.Empty;
            }
            return text.Length <= MaxErrorValueLength ? text : text.Substring(0, MaxErrorValueLength) + "...";
        }

        /// <summary>
        /// Safely formats an arbitrary template value for inclusion in an error message with a strict length cap
        /// and without throwing secondary formatting or limit exceptions that would mask the original error.
        /// </summary>
        internal string FormatErrorValue(object? value)
        {
            if (value is null)
            {
                return string.Empty;
            }

            if (value is string str)
            {
                return FormatErrorString(str);
            }

            if (value is BigInteger bigInt)
            {
                var bits = ScriptBinaryExpression.GetBitLength(bigInt);
                if (bits > 1024)
                {
                    return $"<integer ({bits} bits)>";
                }
            }

            var previousLimit = LimitToString;
            var previousOnLimit = OnStringLimit;
            var previousLevel = _objectToStringLevel;
            var previousLength = _currentToStringLength;
            var previousFormat = _scriptObjectFormat;
            try
            {
                LimitToString = MaxErrorValueLength;
                OnStringLimit = ScriptLimitBehavior.Truncate;
                _objectToStringLevel = 0;
                _currentToStringLength = 0;
                _scriptObjectFormat = default;
                return ObjectToStringCore(value, nested: false) ?? string.Empty;
            }
            catch (Exception ex) when (ex is not ScriptAbortException && ex is not OperationCanceledException)
            {
                return $"<{GetTypeName(value)}>";
            }
            finally
            {
                LimitToString = previousLimit;
                OnStringLimit = previousOnLimit;
                _objectToStringLevel = previousLevel;
                _currentToStringLength = previousLength;
                _scriptObjectFormat = previousFormat;
            }
        }

        internal void ExitObjectCompare()
        {
            _objectCompareLevel--;
        }

        /// <summary>
        /// Called whenever an objects is converted to a string. This method can be overriden.
        /// </summary>
        /// <param name="value">The object value to print</param>
        /// <param name="nested">True if value is a string, the string should be escaped</param>
        /// <returns>A string representing the object value</returns>
        /// <exception cref="ScriptRuntimeException">The string conversion limit is reached and <see cref="OnStringLimit"/> is <see cref="ScriptLimitBehavior.Throw"/>.</exception>
        public virtual string? ObjectToString(object? value, bool nested = false)
        {
            if (!nested && value is string text && ReferenceEquals(text, _concatenationOperand))
            {
                return text;
            }
            return ObjectToStringCore(value, nested);
        }

        internal string FormatScriptObject(ScriptObject value, string format, CultureInfo? culture)
        {
            // Keep virtual ObjectToString dispatch, but pass the explicit format only to this object.
            var previous = _scriptObjectFormat;
            if (culture is not null) PushCulture(culture);
            try
            {
                _scriptObjectFormat = (value, format);
                return ObjectToString(value) ?? string.Empty;
            }
            finally
            {
                _scriptObjectFormat = previous;
                if (culture is not null) PopCulture();
            }
        }

        internal string GetConcatenationOperand(object? value)
        {
            if (value is string raw && GetType() == typeof(TemplateContext)) return raw;
            if (value is not string text || LimitToString <= 0 || text.Length != LimitToString)
            {
                return ObjectToString(value) ?? string.Empty;
            }

            // Preserve host overrides. If an override delegates this exact-fit operand to
            // base, leave the boundary check to concatenation instead of truncating it.
            var previous = _concatenationOperand;
            try
            {
                _concatenationOperand = text;
                return ObjectToString(text) ?? string.Empty;
            }
            finally
            {
                _concatenationOperand = previous;
            }
        }

        internal string? ObjectToStringCore(object? value, bool nested, bool formatScriptObject = false)
        {
            if (_objectToStringLevel == 0)
            {
                _currentToStringLength = 0;
            }
            var previousLength = _currentToStringLength;
            try
            {
                _objectToStringLevel++;
                if (ObjectRecursionLimit != 0 && _objectToStringLevel > ObjectRecursionLimit)
                    throw ScriptRuntimeException.MarkAsLimitException(new InvalidOperationException("Structure is too deeply nested or contains reference loops."));
                var result = formatScriptObject && value is ScriptObject scriptObject
                    ? scriptObject.ToStringCore(this)
                    : ObjectToStringImpl(value, nested);
                var remaining = Math.Max(0, LimitToString - previousLength);
                if (LimitToString > 0 && result is not null && result.Length >= remaining)
                {
                    if (OnStringLimit == ScriptLimitBehavior.Throw)
                    {
                        throw ScriptRuntimeException.CreateLimitException(CurrentSpan, $"String conversion reaches LimitToString `{LimitToString}`.");
                    }
                    result = result.Substring(0, remaining);
                    return _objectToStringLevel == 1 ? result + "..." : result;
                }
                return result;
            }
            finally
            {
                _objectToStringLevel--;
                _currentToStringLength = previousLength;
            }
        }

        internal bool IsObjectToStringActive => _objectToStringLevel != 0;

        // Reserve the parent's already formatted prefix while converting a nested value.
        internal string? ObjectToStringNested(object? value, int prefixLength)
        {
            var previousLength = _currentToStringLength;
            try
            {
                _currentToStringLength += prefixLength;
                return ObjectToString(value, true);
            }
            finally
            {
                _currentToStringLength = previousLength;
            }
        }

        internal bool TryAppendToString(StringBuilder builder, string? text)
        {
            var remaining = (long)LimitToString - _currentToStringLength - builder.Length;
            if (LimitToString > 0 && (text?.Length ?? 0) >= remaining)
            {
                if (OnStringLimit == ScriptLimitBehavior.Throw)
                {
                    throw ScriptRuntimeException.CreateLimitException(CurrentSpan, $"String conversion reaches LimitToString `{LimitToString}`.");
                }
                if (remaining > 0 && text is not null) builder.Append(text, 0, (int)remaining);
                return false;
            }
            builder.Append(text);
            return true;
        }

        [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "Reflecting on KeyValuePair, a well-known BCL type whose members are always preserved.")]
        private string? ObjectToStringImpl(object? value, bool nested)
        {
            if (LimitToString > 0 && _currentToStringLength >= LimitToString) return string.Empty;

            if (value is string str)
            {
                if (LimitToString > 0 && (long)_currentToStringLength + str.Length >= LimitToString)
                {
                    var index = LimitToString - _currentToStringLength;
                    if (index <= 0) return string.Empty;
                    str = str.Substring(0, index);
                    return nested ? $"\"{StringFunctions.Escape(str)}" : str;
                }

                return nested ? $"\"{StringFunctions.Escape(str)}\"" : str;
            }

            if (value is null || value == EmptyScriptObject.Default)
            {
                return nested ? "null" : null;
            }

            if (value is bool b)
            {
                return b ? "true" : "false";
            }

            if (value is DateTime dt)
            {
                // Output DateTime only if we have the date builtin object accessible (that provides the implementation of the ToString method)
                bool isStrict = StrictVariables;
                try
                {
                    StrictVariables = false;
                    if (GetValue(DateTimeFunctions.DateVariable) is DateTimeFunctions dateTimeFunctions)
                    {
                        return dateTimeFunctions.ToString(this, dt, dateTimeFunctions.Format, CurrentCulture);
                    }
                }
                finally
                {
                    StrictVariables = isStrict;
                }
            }

            // If the value is formattable, use the formatter directly
            if (value is IFormattable formattable)
            {
                if (value is BigInteger)
                {
                    CheckAbort();
                }
                var format = ReferenceEquals(value, _scriptObjectFormat.Value) ? _scriptObjectFormat.Format : null;
                return formattable.ToString(format, this);
            }

            if (value is IConvertible convertible)
            {
                return convertible.ToString(this);
            }

            // If we have an enumeration, we dump it
            if (value is IEnumerable enumerable)
            {
                var result = new StringBuilder();
                if (!TryAppendToString(result, "[")) return result.ToString();
                bool isFirst = true;
                foreach (var item in enumerable)
                {
                    CheckAbort();
                    if (!isFirst)
                    {
                        if (!TryAppendToString(result, ", ")) return result.ToString();
                    }

                    var itemStr = ObjectToStringNested(item, result.Length);
                    if (!TryAppendToString(result, itemStr)) return result.ToString();

                    isFirst = false;
                }
                TryAppendToString(result, "]");
                return result.ToString();
            }

            // Special case to display KeyValuePair as key, value
            var type = value.GetType();
            var typeName = type.FullName;
            if (typeName is not null && typeName.StartsWith("System.Collections.Generic.KeyValuePair"))
            {
                var keyValuePair = new ScriptObject(2);
                keyValuePair.Import(value, renamer: this.MemberRenamer);
                return ObjectToString(keyValuePair, true);
            }

            if (value is IScriptCustomFunction && !(value is ScriptFunction))
            {
                return "<function>";
            }

            // Else just end-up trying to emit the ToString
            return value.ToString();
        }

        /// <summary>
        /// Called when evaluating a value to a boolean. Can be overriden for specific object scenarios.
        /// </summary>
        /// <param name="span">The span requiring this conversion</param>
        /// <param name="value">An object value</param>
        /// <returns>The boolean representation of the object</returns>
        public virtual bool ToBool(SourceSpan span, object? value)
        {
            // null -> false
            if (value is null || value == EmptyScriptObject.Default)
            {
                return false;
            }

            if (value is bool)
            {
                return (bool) value;
            }

            if (UseScientific)
            {
                var type = value.GetType();
                if (type.IsPrimitive || type == typeof(decimal))
                {
                    return Convert.ToBoolean(value);
                }
                if (value is BigInteger bigInt)
                {
                    return bigInt != BigInteger.Zero;
                }
            }

            return true;
        }

        /// <summary>
        /// Called when evaluating a value to an integer. Can be overriden.
        /// </summary>
        /// <param name="span">The span requiring this conversion</param>
        /// <param name="value">The value of the object to convert</param>
        /// <returns>The integer value</returns>
        public virtual int ToInt(SourceSpan span, object? value)
        {
            if (value is null) return 0;
            if (value is int intValue) return intValue;
            try
            {
                if (value is BigInteger bigInt)
                {
                    return (int) bigInt;
                }

                if (value is IScriptConvertibleTo convertible && convertible.TryConvertTo(this, span, typeof(int), out var intObj))
                {
                    return (int) intObj;
                }

                if (value is uint uintValue)
                {
                    return checked((int)uintValue);
                }

                if (value is ulong ulongValue)
                {
                    return checked((int)ulongValue);
                }

                return Convert.ToInt32(value, CurrentCulture);
            }
            catch (Exception ex)
            {
                throw new ScriptRuntimeException(span, $"Unable to convert type `{GetTypeName(value)}` to int", ex);
            }
        }

        public virtual string GetTypeName(object? value)
        {
            if (value is null) return "null";

            if (value is Type type)
            {
                return type.ScriptPrettyName();
            }

            if (value is IScriptCustomTypeInfo customTypeInfo) return customTypeInfo.TypeName;

            return value.GetType().ScriptPrettyName();
        }

        [return: MaybeNull]
        public T ToObject<T>(SourceSpan span, object? value)
        {
            var convertedValue = ToObject(span, value, typeof(T));
            if (convertedValue is T typedValue)
            {
                return typedValue;
            }

            if (convertedValue is null && default(T) is null)
            {
                return default;
            }

            throw new ScriptRuntimeException(span, $"Unable to convert type `{GetTypeName(value)}` to `{GetTypeName(typeof(T))}`");
        }

        /// <summary>
        /// Called when trying to convert an object to a destination type. Can be overriden.
        /// </summary>
        /// <param name="span">The span requiring this conversion</param>
        /// <param name="value">The value of the object to convert</param>
        /// <param name="destinationType">The destination type to try to convert to</param>
        /// <returns>The object value of possibly the destination type</returns>
        [UnconditionalSuppressMessage("Trimming", "IL2067", Justification = "IScriptConvertibleFrom implementations are required to have a public parameterless constructor.")]
        public virtual object? ToObject(SourceSpan span, object? value, Type destinationType)
        {
            if (destinationType is null) throw new ArgumentNullException(nameof(destinationType));

            // Make sure that we are using the underlying type of a a Nullable type
            bool isNullable;
            (isNullable, destinationType) = GetNullableInfo(destinationType);

            if (isNullable && value is null)
            {
                return null;
            }

            var type = value?.GetType();

            // Early exit if types are already equal
            if (destinationType == type)
            {
                return value;
            }

            if (destinationType == typeof(string))
            {
                return ObjectToString(value);
            }

            if (destinationType == typeof(int))
            {
                return ToInt(span, value);
            }

            if (destinationType == typeof(bool))
            {
                return ToBool(span, value);
            }

            // Handle null case
            if (value is null)
            {
                if (destinationType == typeof(double))
                {
                    return (double)0.0;
                }

                if (destinationType == typeof(float))
                {
                    return (float)0.0f;
                }

                if (destinationType == typeof(long))
                {
                    return (long)0L;
                }

                if (destinationType == typeof(decimal))
                {
                    return (decimal)0;
                }

                if (destinationType == typeof(BigInteger))
                {
                    return new BigInteger(0);
                }
                return null;
            }

            if (destinationType.IsEnum)
            {
                try
                {
                    if (value is string str)
                    {
                        return Enum.Parse(destinationType, str);
                    }
                    return Enum.ToObject(destinationType, value);
                }
                catch (Exception ex)
                {
                    throw new ScriptRuntimeException(span, $"Unable to convert type `{GetTypeName(value)}` to `{GetTypeName(destinationType)}`", ex);
                }
            }

            if (value is IScriptConvertibleTo convertible && convertible.TryConvertTo(this, span, destinationType, out var result))
            {
                return result;
            }

            if (typeof(IScriptConvertibleFrom).IsAssignableFrom(destinationType))
            {
                var dest = Activator.CreateInstance(destinationType) as IScriptConvertibleFrom;
                if (dest is null)
                {
                    throw new ScriptRuntimeException(span, $"Unable to create an instance of `{GetTypeName(destinationType)}`");
                }

                if (dest.TryConvertFrom(this, span, value))
                {
                    return dest;
                }
            }

            // Check for inheritance
            var typeInfo = type;

            if (type is not null && type.IsPrimitiveOrDecimal() && destinationType.IsPrimitiveOrDecimal())
            {
                try
                {
                    if (destinationType == typeof(BigInteger))
                    {
                        if (type == typeof(char))
                        {
                            return new BigInteger((char)value);
                        }
                        if (type == typeof(bool))
                        {
                            return new BigInteger((bool)value ? 1 : 0);
                        }
                        if (type == typeof(float))
                        {
                            return new BigInteger((float)value);
                        }
                        if (type == typeof(double))
                        {
                            return new BigInteger((double)value);
                        }
                        if (type == typeof(int))
                        {
                            return new BigInteger((int)value);
                        }
                        if (type == typeof(uint))
                        {
                            return new BigInteger((uint)value);
                        }
                        if (type == typeof(long))
                        {
                            return new BigInteger((long)value);
                        }
                        if (type == typeof(ulong))
                        {
                            return new BigInteger((ulong)value);
                        }
                    }
                    else if (type == typeof(BigInteger))
                    {
                        if (destinationType == typeof(char))
                        {
                            return (char)(int)(BigInteger) value;
                        }
                        if (destinationType == typeof(float))
                        {
                            return (float)(BigInteger)value;
                        }
                        if (destinationType == typeof(double))
                        {
                            return (double)(BigInteger)value;
                        }
                        if (destinationType == typeof(uint))
                        {
                            return (uint)(BigInteger)value;
                        }
                        if (destinationType == typeof(long))
                        {
                            return (long)(BigInteger)value;
                        }
                        if (destinationType == typeof(ulong))
                        {
                            return (ulong) (BigInteger) value;
                        }
                    }
                    return Convert.ChangeType(value, destinationType, CurrentCulture);
                }
                catch (Exception ex)
                {
                    throw new ScriptRuntimeException(span, $"Unable to convert type `{GetTypeName(value)}` to `{GetTypeName(destinationType)}`", ex);
                }
            }

            if (destinationType == typeof(IList))
            {
                return ToList(span, value);
            }

            if (destinationType.IsAssignableFrom(typeInfo))
            {
                return value;
            }

            throw new ScriptRuntimeException(span, $"Unable to convert type `{GetTypeName(value)}` to `{GetTypeName(destinationType)}`");

            static (bool isNullable, Type DestinationType) GetNullableInfo(Type destinationType)
            {
                destinationType = destinationType ?? throw new ArgumentNullException(nameof(destinationType));
                var underlyingType = Nullable.GetUnderlyingType(destinationType);
                return underlyingType is null ? (false, destinationType) : (true, underlyingType);
            }
        }
    }
}
