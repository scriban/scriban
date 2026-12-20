// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

#nullable enable

using System;
using Scriban.Parsing;
using Scriban.Syntax;

namespace Scriban.Runtime
{
    /// <summary>
    /// A text that is written to the output as-is, like the text of a template, instead of being encoded by
    /// <see cref="TemplateContext.ValueEncoder"/>.
    /// </summary>
    /// <remarks>
    /// While <see cref="TemplateContext.ValueEncoder"/> is set, <c>capture</c>, <c>include</c>, <c>include_join</c> and
    /// <c>object.eval_template</c> give their rendered text as a <see cref="ScriptRawString"/>, and <c>string.raw</c>
    /// creates one from a template. A custom function can return a <see cref="ScriptRawString"/> for a text that must
    /// not be encoded. A <see cref="ScriptRawString"/> is not a string, as the result of a <c>capture</c> never was,
    /// and it exposes no member to a template. A function that expects a string receives its <see cref="Text"/>,
    /// and so does a binary operator with a string, a number or another <see cref="ScriptRawString"/>: the text
    /// they build is a regular value, which is encoded when it is written.
    /// </remarks>
#if SCRIBAN_PUBLIC
    public
#else
    internal
#endif
    sealed class ScriptRawString : IScriptCustomBinaryOperation, IEquatable<ScriptRawString>, IComparable<ScriptRawString>, IComparable
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="ScriptRawString"/> class.
        /// </summary>
        /// <param name="text">The text to write to the output as-is.</param>
        /// <exception cref="ArgumentNullException">If <paramref name="text"/> is null.</exception>
        public ScriptRawString(string text)
        {
            Text = text ?? throw new ArgumentNullException(nameof(text));
        }

        /// <summary>
        /// Gets the text to write to the output as-is.
        /// </summary>
        [ScriptMemberIgnore]
        public string Text { get; }

        /// <summary>
        /// Evaluates a binary operation with the <see cref="Text"/> of this instance in place of this instance.
        /// </summary>
        bool IScriptCustomBinaryOperation.TryEvaluate(TemplateContext context, SourceSpan span, ScriptBinaryOperator op, SourceSpan leftSpan, object? leftValue, SourceSpan rightSpan, object? rightValue, out object? result)
        {
            result = ScriptBinaryExpression.Evaluate(context, span, op, leftSpan, ToText(leftValue), rightSpan, ToText(rightValue));
            return true;
        }

        /// <inheritdoc />
        public bool Equals(ScriptRawString? other) => other is not null && string.Equals(Text, other.Text, StringComparison.Ordinal);

        /// <inheritdoc />
        public override bool Equals(object? obj) => Equals(obj as ScriptRawString);

        /// <inheritdoc />
        public override int GetHashCode() => Text.GetHashCode();

        /// <inheritdoc />
        public int CompareTo(ScriptRawString? other) => other is null ? 1 : string.CompareOrdinal(Text, other.Text);

        /// <inheritdoc />
        int IComparable.CompareTo(object? obj)
        {
            if (obj is null) return 1;
            if (obj is ScriptRawString other) return CompareTo(other);
            throw new ArgumentException($"Object must be of type {nameof(ScriptRawString)}.", nameof(obj));
        }

        /// <inheritdoc />
        public override string ToString() => Text;

        private static object? ToText(object? value) => value is ScriptRawString raw ? raw.Text : value;
    }
}
