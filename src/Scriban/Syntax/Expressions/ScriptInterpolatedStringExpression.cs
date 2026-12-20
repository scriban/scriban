// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

#nullable enable
using System.Text;
using Scriban.Parsing;

namespace Scriban.Syntax
{
    [ScriptSyntax("interpolated expression", "{<expression>}")]
#if SCRIBAN_PUBLIC
    public
#else
    internal
#endif
    partial class ScriptInterpolatedStringExpression : ScriptExpression
    {
        private ScriptList<ScriptExpression> _stringParts;

        public ScriptInterpolatedStringExpression()
        {
            _stringParts = new ScriptList<ScriptExpression>();
            _stringParts.Parent = this;
        }

        public ScriptList<ScriptExpression> Parts
        {
            get => _stringParts;
            set => ParentToThis(ref _stringParts, value);
        }

        public override object? Evaluate(TemplateContext context)
        {
            // A nested expression will reset the pipe arguments for the group
            context.PushPipeArguments();
            try
            {
                string? first = null;
                StringBuilder? builder = null;
                foreach (var scriptExpression in Parts)
                {
                    var value = context.Evaluate(scriptExpression);
                    AppendPart(context, ref first, ref builder, Span, value);
                }
                return builder is not null ? builder.ToString() : first ?? string.Empty;
            }
            finally
            {
                if (context.CurrentPipeArguments is not null)
                {
                    context.PopPipeArguments();
                }
            }
        }

        private static void AppendPart(TemplateContext context, ref string? first, ref StringBuilder? builder, SourceSpan span, object? value)
        {
            if (value is null)
            {
                return;
            }

            var text = value as string ?? context.ObjectToString(value);
            if (text is null || text.Length == 0)
            {
                return;
            }

            var currentLength = builder is not null ? builder.Length : (first?.Length ?? 0);
            if (context.LimitToString > 0 && (long)currentLength + text.Length > context.LimitToString)
            {
                throw ScriptRuntimeException.CreateLimitException(span, $"Interpolated string exceeds LimitToString `{context.LimitToString}`.");
            }

            if (builder is not null)
            {
                builder.Append(text);
            }
            else if (first is null)
            {
                first = text;
            }
            else
            {
                var combinedLength = (long)first.Length + text.Length;
                builder = combinedLength <= int.MaxValue ? new StringBuilder((int)combinedLength) : new StringBuilder();
                builder.Append(first);
                builder.Append(text);
            }
        }

        public override void PrintTo(ScriptPrinter printer)
        {
            foreach (var scriptExpression in Parts)
            {
                printer.Write(scriptExpression);
            }
        }
    }
}
