// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

#nullable enable

using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
#if !SCRIBAN_NO_SYSTEM_TEXT_JSON
using System.Text.Json;
#endif
using Scriban.Helpers;
using Scriban.Parsing;
using Scriban.Runtime;
using Scriban.Runtime.Accessors;
using Scriban.Syntax;

namespace Scriban.Functions
{
    /// <summary>
    /// Object functions available through the builtin object 'object'.
    /// </summary>
#if SCRIBAN_PUBLIC
    public
#else
    internal
#endif
    class ObjectFunctions : ScriptObject
    {
        /// <summary>
        /// The `default` value is returned if the input `value` is null or an empty string "". A string containing whitespace characters will not resolve to the default value.
        /// </summary>
        /// <param name="value">The input value to check if it is null or an empty string.</param>
        /// <param name="default">The default value to return if the input `value` is null or an empty string.</param>
        /// <returns>The `default` value is returned if the input `value` is null or an empty string "", otherwise it returns `value`</returns>
        /// <remarks>
        /// ```scriban-html
        /// {{ undefined_var | object.default "Yo" }}
        /// ```
        /// ```html
        /// Yo
        /// ```
        /// </remarks>
        public static object? Default(object? value, object? @default)
        {
            return value is null || (value is string text && string.IsNullOrEmpty(text)) ? @default : value;
        }

        /// <summary>
        /// The evaluates a string as a scriban expression or evaluate the passed function or return the passed value.
        /// </summary>
        /// <param name="context">The template context</param>
        /// <param name="span">The source span</param>
        /// <param name="value">The input value, either a scriban template in a string, or an alias function or directly a value.</param>
        /// <returns>The evaluation of the input value.</returns>
        /// <remarks>
        /// ```scriban-html
        /// {{ "1 + 2" | object.eval }}
        /// ```
        /// ```html
        /// 3
        /// ```
        /// </remarks>
        public static object? Eval(TemplateContext context, SourceSpan span, object? value)
        {
            if (value is null) return null;

            if (value is ScriptRawString raw)
            {
                value = raw.Text;
            }

            if (value is string templateStr)
            {
                // A string evaluating itself recurses: bound it by RecursiveLimit like include
                var caller = context.CurrentNode;
                context.EnterRecursive(caller);
                try
                {
                    var template = Template.Parse(templateStr, lexerOptions: new LexerOptions() { Lang = context.Language, Mode = ScriptMode.ScriptOnly });
                    if (template.HasErrors)
                    {
                        throw new ScriptRuntimeException(span, template.Messages.ToString());
                    }

                    var page = template.Page;
                    if (page is null)
                    {
                        return null;
                    }
                    if (page.Body is null)
                    {
                        return null;
                    }
                    var result = page.Body.Statements.Count == 1 ? context.Evaluate(page.Body.Statements[0]) : context.Evaluate(page);
                    return result;
                }
                catch (Exception ex) when (ScriptRuntimeException.IsLimitOrAbortException(ex))
                {
                    throw;
                }
                catch (Exception ex)
                {
                    throw new ArgumentException(ex.Message, nameof(value));
                }
                finally
                {
                    context.ExitRecursive(caller);
                }
            }

            if (value is IScriptCustomFunction function)
            {
                return ScriptFunctionCall.Call(context, context.CurrentNode, function, false, null);
            }

            return value;
        }

        /// <summary>
        /// The evaluates a string as a scriban template or evaluate the passed function or return the passed value.
        /// </summary>
        /// <param name="context">The template context</param>
        /// <param name="span">The source span</param>
        /// <param name="value">The input value, either a scriban template in a string, or an alias function or directly a value.</param>
        /// <returns>The evaluation of the input value.</returns>
        /// <remarks>
        /// ```scriban-html
        /// {{ "This is a template text {{ 1 + 2 }}" | object.eval_template }}
        /// ```
        /// ```html
        /// This is a template text 3
        /// ```
        /// </remarks>
        public static object? EvalTemplate(TemplateContext context, SourceSpan span, object? value)
        {
            if (value is null) return null;

            if (value is ScriptRawString raw)
            {
                value = raw.Text;
            }

            if (value is string templateStr)
            {
                // A template evaluating itself recurses: bound it by RecursiveLimit like include
                var caller = context.CurrentNode;
                context.EnterRecursive(caller);
                try
                {
                    var template = Template.Parse(templateStr, lexerOptions: new LexerOptions() { Lang = context.Language, Mode = ScriptMode.Default });
                    var output = new StringBuilderOutput();
                    context.PushOutput(output);
                    try
                    {
                        if (template.Page is not null)
                        {
                            context.Evaluate(template.Page);
                        }
                    }
                    finally
                    {
                        context.PopOutput();
                    }
                    return context.ToRawText(output.ToString());
                }
                catch (Exception ex) when (ScriptRuntimeException.IsLimitOrAbortException(ex))
                {
                    throw;
                }
                catch (Exception ex)
                {
                    throw new ArgumentException(ex.Message, nameof(value));
                }
                finally
                {
                    context.ExitRecursive(caller);
                }
            }

            if (value is IScriptCustomFunction function)
            {
                return ScriptFunctionCall.Call(context, context.CurrentNode, function, false, null);
            }

            return value;
        }

        /// <summary>
        /// Formats an object using specified format.
        /// </summary>
        /// <param name="context">The template context</param>
        /// <param name="span">The source span</param>
        /// <param name="value">The input value</param>
        /// <param name="format">The format string.</param>
        /// <param name="culture">The culture as a string (e.g `en-US`). By default the culture from <see cref="TemplateContext.CurrentCulture"/> is used</param>
        /// <remarks>
        /// ```scriban-html
        /// {{ 255 | object.format "X4" }}
        /// {{ 1523 | object.format "N2" "en-US" }}
        /// ```
        /// ```html
        /// 00FF
        /// 1,523.00
        /// ```
        /// </remarks>
        public static string Format(TemplateContext context, SourceSpan span, object? value, string? format, string? culture = null)
        {
            if (value is null)
            {
                return string.Empty;
            }
            format = format ?? string.Empty;
            if (!(value is IFormattable formattable))
            {
                throw new ScriptRuntimeException(span, $"Unexpected `{context.FormatErrorValue(value)}`. Must be a formattable object");
            }

            context.CheckAbort();
            StringFunctions.VerifyFormatPrecision(context, format);
            var formatCulture = culture is not null ? MathFunctions.GetFormatCulture(culture) : null;
            return value is ScriptObject scriptObject
                ? context.FormatScriptObject(scriptObject, format, formatCulture)
                : formattable.ToString(format, formatCulture ?? context.CurrentCulture);
        }

        /// <summary>
        /// Checks if the specified object as the member `key`
        /// </summary>
        /// <param name="value">The input object.</param>
        /// <param name="key">The member name to check its existence.</param>
        /// <returns>**true** if the input object contains the member `key`; otherwise **false**</returns>
        /// <remarks>
        /// ```scriban-html
        /// {{ product | object.has_key "title" }}
        /// ```
        /// ```html
        /// true
        /// ```
        /// </remarks>
        public static bool HasKey(IDictionary<string, object?>? value, string? key)
        {
            if (value is null || key is null)
            {
                return false;
            }

            return value.ContainsKey(key);
        }

        /// <summary>
        /// Checks if the specified object as a value for the member `key`
        /// </summary>
        /// <param name="value">The input object.</param>
        /// <param name="key">The member name to check the existence of its value.</param>
        /// <returns>**true** if the input object contains the member `key` and has a value; otherwise **false**</returns>
        /// <remarks>
        /// ```scriban-html
        /// {{ product | object.has_value "title" }}
        /// ```
        /// ```html
        /// true
        /// ```
        /// </remarks>
        public static bool HasValue(IDictionary<string, object?>? value, string? key)
        {
            if (value is null || key is null)
            {
                return false;
            }
            return value.ContainsKey(key) && value[key] is not null;
        }

        /// <summary>
        /// Gets the members/keys of the specified value object.
        /// </summary>
        /// <param name="context">The template context</param>
        /// <param name="value">The input object.</param>
        /// <returns>A list with the member names/key of the input object</returns>
        /// <remarks>
        /// ```scriban-html
        /// {{ product | object.keys | array.sort }}
        /// ```
        /// ```html
        /// ["title", "type"]
        /// ```
        /// </remarks>
#pragma warning disable CS0108
        public static ScriptArray Keys(TemplateContext context, object? value)
#pragma warning restore CS0108
        {
            if (value is null) return new ScriptArray();
            if (value is IDictionary dict) return ToScriptArray(context, context.CurrentSpan, dict.Keys);
            if (value is IDictionary<string, object?> dictStringObject) return ToScriptArray(context, context.CurrentSpan, dictStringObject.Keys);
            if (value is IScriptObject scriptObj) return ToScriptArray(context, context.CurrentSpan, scriptObj.GetMembers());
            // Don't try to return members of a custom function
            if (value is IScriptCustomFunction) return new ScriptArray();

            var accessor = context.GetMemberAccessor(value);
            return ToScriptArray(context, context.CurrentSpan, accessor.GetMembers(context, context.CurrentSpan, value));
        }

        [ScriptMemberIgnore]
        public static int Size(object? value)
        {
            if (value is null)
            {
                return 0;
            }

            if (value is string)
            {
                return StringFunctions.Size((string) value);
            }

            if (value is IEnumerable)
            {
                return ArrayFunctions.Size((IEnumerable) value);
            }

            // Should we throw an exception?
            return 0;
        }

        /// <summary>
        /// Returns the size of the input object.
        /// - If the input object is a string, it will return the length
        /// - If the input is a list, it will return the number of elements
        /// - If the input is an object, it will return the number of members
        /// </summary>
        /// <param name="context">The template context</param>
        /// <param name="span">The source span</param>
        /// <param name="value">The input object.</param>
        /// <returns>The size of the input object.</returns>
        /// <remarks>
        /// ```scriban-html
        /// {{ [1, 2, 3] | object.size }}
        /// ```
        /// ```html
        /// 3
        /// ```
        /// </remarks>
        public static int Size(TemplateContext context, SourceSpan span, object? value)
        {
            if (value is null)
            {
                return 0;
            }

            if (value is string)
            {
                return StringFunctions.Size((string) value);
            }

            if (value is IEnumerable)
            {
                return ArrayFunctions.Size(context, span, (IEnumerable) value);
            }

            // Should we throw an exception?
            return 0;
        }

        /// <summary>
        /// Returns string representing the type of the input object. The type can be `string`, `boolean`, `number`, `array`, `iterator` and `object`
        /// </summary>
        /// <param name="value">The input object.</param>
        /// <remarks>
        /// ```scriban-html
        /// {{ null | object.typeof }}
        /// {{ true | object.typeof }}
        /// {{ 1 | object.typeof }}
        /// {{ 1.0 | object.typeof }}
        /// {{ "text" | object.typeof }}
        /// {{ 1..5 | object.typeof }}
        /// {{ [1,2,3,4,5] | object.typeof }}
        /// {{ {} | object.typeof }}
        /// {{ object | object.typeof }}
        /// ```
        /// ```html
        ///
        /// boolean
        /// number
        /// number
        /// string
        /// iterator
        /// array
        /// object
        /// object
        /// ```
        /// </remarks>
        public static string? Typeof(object? value)
        {
            // TODO: rewrite this in a major version with TemplateContext.GetTypeName
            if (value is null)
            {
                return null;
            }
            var type = value.GetType();
            var typeInfo = type;
            if (type == typeof(string))
            {
                return "string";
            }

            if (type == typeof(bool))
            {
                return "boolean";
            }

            // We assume that we are only using int/double/long for integers and shortcut to IsPrimitive
            if (type.IsPrimitiveOrDecimal())
            {
                return "number";
            }

            if (typeof(ScriptRange).IsAssignableFrom(typeInfo))
            {
                return "iterator";
            }

            // Test first IList, then IEnumerable
            if (typeof(IList).IsAssignableFrom(typeInfo))
            {
                return "array";
            }

            if ((!typeof(ScriptObject).IsAssignableFrom(typeInfo) && !typeof(IDictionary).IsAssignableFrom(typeInfo)) &&
                typeof(IEnumerable).IsAssignableFrom(typeInfo))
            {
                return "iterator";
            }

            return "object";
        }

        /// <summary>
        /// Returns string representing the type of the input object. The type can be `string`, `bool`, `byte`, `sbyte`, `ushort`, `short`, `uint`, `int`,
        /// `ulong`, `long`, `float`, `double`, `decimal`, `bigint`, `enum`, `range`, `array`, `function` and `object`
        /// </summary>
        /// <param name="value">The input object.</param>
        /// <remarks>
        /// This function is newer than object.typeof and returns more detailed results about the types (e.g instead of `number`, returns `int` or `double`)
        ///
        /// ```scriban-html
        /// {{ null | object.kind }}
        /// {{ true | object.kind }}
        /// {{ 1 | object.kind }}
        /// {{ 1.0 | object.kind }}
        /// {{ "text" | object.kind }}
        /// {{ 1..5 | object.kind }}
        /// {{ [1,2,3,4,5] | object.kind }}
        /// {{ {} | object.kind }}
        /// {{ object | object.kind }}
        /// ```
        /// ```html
        ///
        /// bool
        /// int
        /// double
        /// string
        /// range
        /// array
        /// object
        /// object
        /// ```
        /// </remarks>
#pragma warning disable 1573
        public static string? Kind(TemplateContext context, object? value)
#pragma warning restore 1573
        {
            if (value is null)
            {
                return null;
            }
            return context.GetTypeName(value);
        }

        /// <summary>
        /// Gets the member's values of the specified value object.
        /// </summary>
        /// <param name="context">The template context</param>
        /// <param name="value">The input object.</param>
        /// <returns>A list with the member values of the input object</returns>
        /// <remarks>
        /// ```scriban-html
        /// {{ product | object.values | array.sort }}
        /// ```
        /// ```html
        /// ["fruit", "Orange"]
        /// ```
        /// </remarks>
#pragma warning disable CS0108
        public static ScriptArray Values(TemplateContext context, object? value)
#pragma warning restore CS0108
        {
            if (value is null) return new ScriptArray();
            using var loopScope = context.EnterLoopScope();
            if (value is IDictionary<string, object?> dictStringObject)
            {
                var values = new ScriptArray();
                foreach (var memberValue in dictStringObject.Values)
                {
                    context.StepLoop(context.CurrentSpan);
                    values.Add(memberValue);
                }
                return values;
            }
            // Don't try to return values of a custom function
            if (value is IScriptCustomFunction) return new ScriptArray();

            var accessor = context.GetMemberAccessor(value);
            var scriptArray = new ScriptArray();
            foreach(var member in accessor.GetMembers(context, context.CurrentSpan, value))
            {
                context.StepLoop(context.CurrentSpan);
                _ = accessor.TryGetValue(context, context.CurrentSpan, value, member, out var memberValue);
                scriptArray.Add(memberValue);
            }
            return scriptArray;
        }

        private static ScriptArray ToScriptArray(TemplateContext context, SourceSpan span, IEnumerable values)
        {
            var result = new ScriptArray();
            using var loopScope = context.EnterLoopScope();
            var loopType = GetLoopType(values);
            foreach (var value in values)
            {
                context.StepLoop(span, loopType);
                result.Add(value);
            }

            return result;
        }

        private static TemplateContext.LoopType GetLoopType(IEnumerable values)
        {
            return values is IQueryable ? TemplateContext.LoopType.Queryable : TemplateContext.LoopType.Default;
        }

        /// <summary>
        /// Converts the json to a scriban value. Object, Array, string, etc.
        /// </summary>
        /// <param name="context">The template context, or null for host conversion without runtime budgets.</param>
        /// <param name="json">The json to deserialize.</param>
        /// <returns>Returns the scriban value</returns>
        /// <exception cref="ScriptRuntimeException">The shared iteration limit is exceeded.</exception>
        /// <exception cref="ScriptAbortException">The context's cancellation token is cancelled.</exception>
        /// <remarks>
        /// Array elements and object properties, including nested values, share the context's iteration budget.
        ///
        /// ```scriban-html
        /// {{
        ///    obj = `{ "foo": 123 }` | object.from_json
        ///    obj.foo
        /// }}
        /// ```
        /// ```html
        /// 123
        /// ```
        /// </remarks>
        public static object? FromJson(TemplateContext? context, string json)
        {
#if SCRIBAN_NO_SYSTEM_TEXT_JSON
            throw new ScriptRuntimeException(context?.CurrentSpan ?? new SourceSpan(), "object.from_json is unavailable when System.Text.Json support is disabled.");
#else
            context?.CheckAbort();
            using var doc = JsonDocument.Parse(json);
            return doc.RootElement.ToScriban(context);
#endif
        }

        /// <summary>
        /// Converts the scriban value to JSON.
        /// </summary>
        /// <param name="context">The template context</param>
        /// <param name="value">The input object.</param>
        /// <returns>A JSON representation of the value</returns>
        /// <exception cref="InvalidOperationException">The JSON output exceeds LimitToString or the object graph is recursive or too deep.</exception>
        /// <remarks>
        /// ```scriban-html
        /// {{ { foo: "bar", baz: [1, 2, 3] } | object.to_json }}
        /// {{ true | object.to_json }}
        /// {{ null | object.to_json }}
        /// ```
        /// ```html
        /// {"foo":"bar","baz":[1,2,3]}
        /// true
        /// null
        /// ```
        /// `object.to_json` writes a `BigInteger` as an exact JSON number rather than an object containing its .NET properties. Consumers that parse numbers as floating point may lose precision. Other primitive/scalar values and values implementing `IFormattable` are serialized directly with System.Text.Json. For these values, serialization does not use `TemplateContext.MemberFilter` or `TemplateContext.MemberRenamer`. Do not expose objects containing data that templates must not access; prefer explicit `ScriptObject` / `ScriptArray` models for untrusted templates.
        /// </remarks>
        [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "Serializing known primitive types, strings, and IFormattable values.")]
        [UnconditionalSuppressMessage("AOT", "IL3050", Justification = "Serializing known primitive types, strings, and IFormattable values.")]
        public static string ToJson(TemplateContext context, object? value)
        {
#if SCRIBAN_NO_SYSTEM_TEXT_JSON
            throw new ScriptRuntimeException(context?.CurrentSpan ?? new SourceSpan(), "object.to_json is unavailable when System.Text.Json support is disabled.");
#else
            if (value is IScriptCustomFunction) {
                throw new ArgumentOutOfRangeException(nameof(value), "Can not serialize functions to JSON.");
            }

            var writerOptions = new JsonWriterOptions { Indented = false };

            using var stream = new JsonLimitStream(context);
            // Dispose would flush pending tokens on failure and could mask the original
            // cancellation/iteration exception with a second string-limit exception.
            // This stream-backed writer only owns managed buffers.
            var writer = new Utf8JsonWriter(stream, writerOptions);
            var path = new HashSet<object>(ReferenceEqualityComparer.Default);
            using var loopScope = context.EnterLoopScope();

            WriteValue(value, 0);
            writer.Flush();

            var json = Encoding.UTF8.GetString(stream.GetBuffer(), 0, checked((int)stream.Length));
            return json;

            void WriteValue(object? value, int depth, bool needsComma = false)
            {
                context.CheckAbort();
                try
                {
                    RuntimeHelpers.EnsureSufficientExecutionStack();
                }
                catch (InsufficientExecutionStackException)
                {
                    throw ScriptRuntimeException.MarkAsLimitException(new InvalidOperationException("Structure is too deeply nested or contains reference loops."));
                }

                depth++;
                if (context.ObjectRecursionLimit != 0 && depth > context.ObjectRecursionLimit)
                {
                    throw ScriptRuntimeException.MarkAsLimitException(new InvalidOperationException("Structure is too deeply nested or contains reference loops."));
                }

                var type = value?.GetType() ?? typeof(object);
                var shouldTrackPath = value is not null && !type.IsValueType && !(value is string);
                var addedToPath = false;

                if (shouldTrackPath && value is not null)
                {
                    addedToPath = path.Add(value);
                    if (!addedToPath)
                    {
                        throw ScriptRuntimeException.MarkAsLimitException(new InvalidOperationException("Structure is too deeply nested or contains reference loops."));
                    }
                }

                try
                {
                    // Bound a single string token before Utf8JsonWriter reserves its escape buffer.
                    if (value is string text)
                    {
                        StringFunctions.VerifyResultStringLength(context, text.Length);
                    }

                    // System.Text.Json has no BigInteger converter and writes its public properties instead.
                    if (value is BigInteger bigInteger)
                    {
                        if (context.LimitToString > 0)
                        {
                            writer.Flush();
                            // Include pending array separators and closing brackets/braces in the budget.
                            stream.CheckIntegerLength(bigInteger, depth - 1 + (needsComma ? 1 : 0));
                        }
                        writer.WriteRawValue(bigInteger.ToString(CultureInfo.InvariantCulture));
                    }
                    else if (
                        value is null ||
                        value is string ||
                        value is bool ||
                        type.IsPrimitiveOrDecimal() ||
                        value is IFormattable && !(value is IScriptObject) // handles types like System.DateTime
                    )
                    {
                        JsonSerializer.Serialize(writer, value, type);
                    }
                    else if (value is IList || type.IsArray)
                    {
                        writer.WriteStartArray();
                        var list = context.ToList(context.CurrentSpan, value);
                        if (list is not null)
                        {
                            var first = true;
                            foreach (var x in list)
                            {
                                context.StepLoop(context.CurrentSpan);
                                WriteValue(x, depth, !first);
                                first = false;
                            }
                        }
                        writer.WriteEndArray();
                    }
                    else
                    {
                        writer.WriteStartObject();
                        var accessor = context.GetMemberAccessor(value);
                        foreach (var member in accessor.GetMembers(context, context.CurrentSpan, value))
                        {
                            context.StepLoop(context.CurrentSpan);
                            if (accessor.TryGetValue(context, context.CurrentSpan, value, member, out var memberValue))
                            {
                                StringFunctions.VerifyResultStringLength(context, member.Length);
                                writer.WritePropertyName(member);
                                writer.Flush();
                                WriteValue(memberValue, depth);
                            }
                        }
                        writer.WriteEndObject();
                    }
                    // Flush each token/container so the writer cannot accumulate an unbounded document.
                    writer.Flush();
                }
                finally
                {
                    if (addedToPath)
                    {
                        if (value is not null)
                        {
                            path.Remove(value);
                        }
                    }
                }
            }
#endif
        }

#if !SCRIBAN_NO_SYSTEM_TEXT_JSON
        private sealed class JsonLimitStream : MemoryStream
        {
            private readonly TemplateContext _context;
            private long _characterCount;

            public JsonLimitStream(TemplateContext context)
            {
                _context = context;
            }

            public void CheckIntegerLength(BigInteger value, int punctuation)
            {
                var limit = _context.LimitToString;
                var available = limit - _characterCount - punctuation - (value.Sign < 0 ? 1 : 0);

                // 2^3 < 10 < 2^4. Only compare with 10^available when the bit count is inconclusive.
                var bits = ScriptBinaryExpression.GetBitLength(value);
                if (available < 1 || bits > 4 * available ||
                    (bits > 3 * available && BigInteger.Abs(value) >= BigInteger.Pow(10, (int)available)))
                {
                    StringFunctions.VerifyResultStringLength(limit, (long)limit + 1);
                }
            }

            public override void Write(byte[] buffer, int offset, int count)
            {
                // Utf8JsonWriter emits valid UTF-8. Count UTF-16 code units by leading bytes,
                // including writes split in the middle of a multi-byte sequence.
                long characters = 0;
                for (var i = offset; i < offset + count; i++)
                {
                    var b = buffer[i];
                    if (b < 0x80 || b >= 0xc0) characters++;
                    if (b >= 0xf0) characters++;
                }
                StringFunctions.VerifyResultStringLength(_context, _characterCount + characters);
                base.Write(buffer, offset, count);
                _characterCount += characters;
            }

        }
#endif

        private sealed class ReferenceEqualityComparer : IEqualityComparer<object>
        {
            internal static readonly ReferenceEqualityComparer Default = new ReferenceEqualityComparer();

            public new bool Equals(object? x, object? y)
            {
                return ReferenceEquals(x, y);
            }

            public int GetHashCode(object obj)
            {
                return RuntimeHelpers.GetHashCode(obj);
            }
        }

    }
}
