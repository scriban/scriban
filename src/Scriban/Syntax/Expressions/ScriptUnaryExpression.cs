// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

#nullable enable

using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using Scriban.Helpers;
using Scriban.Parsing;
using Scriban.Runtime;

namespace Scriban.Syntax
{
    [ScriptSyntax("unary expression", "<operator> <expression>")]
#if SCRIBAN_PUBLIC
    public
#else
    internal
#endif
    partial class ScriptUnaryExpression : ScriptExpression
    {
        private ScriptToken? _operatorToken;
        private ScriptExpression? _right;
        public ScriptUnaryOperator Operator { get; set; }

        public ScriptToken? OperatorToken
        {
            get => _operatorToken;
            set => ParentToThisNullable(ref _operatorToken, value);
        }

        public string? OperatorAsText => OperatorToken?.Value ?? Operator.ToText();

        public ScriptExpression? Right
        {
            get => _right;
            set => ParentToThisNullable(ref _right, value);
        }

        public override object? Evaluate(TemplateContext context)
        {
            if (Operator == ScriptUnaryOperator.FunctionAlias)
            {
                return context.Evaluate(Right, true);
            }

            if (Right is null)
            {
                return Evaluate(context, Span, Operator, null);
            }

            var value = context.Evaluate(Right);

            return Evaluate(context, Right.Span, Operator, value);
        }

        public override void PrintTo(ScriptPrinter printer)
        {
            if (OperatorToken is not null)
            {
                printer.Write(OperatorToken);
            }
            else
            {
                printer.Write(Operator.ToText());
            }
            // Because --x and ++x are the decrement and increment operators, we need to transform -(-x) to - -x
            if (Operator == ScriptUnaryOperator.Negate)
            {
                printer.ExpectSpaceBefore("-");
            }
            else if (Operator == ScriptUnaryOperator.Plus)
            {
                printer.ExpectSpaceBefore("+");
            }
            printer.Write(Right);
        }

        public static object? Evaluate(TemplateContext context, SourceSpan span, ScriptUnaryOperator op, object? value)
        {
            if (value is IScriptCustomUnaryOperation customUnary)
            {
                if (customUnary.TryEvaluate(context, span, op, value, out var result))
                {
                    return result;
                }
            }
            else
            {
                switch (op)
                {
                    case ScriptUnaryOperator.Not:
                    {
                        if (context.UseScientific)
                        {
                            if (!(value is bool))
                            {
                                throw new ScriptRuntimeException(span, $"Expecting a boolean instead of {context.GetTypeName(value)} value: {context.FormatErrorValue(value)}");
                            }

                            return !(bool)value;
                        }
                        else
                        {
                            return !context.ToBool(span, value);
                        }
                    }
                    case ScriptUnaryOperator.Negate:
                    case ScriptUnaryOperator.Plus:
                    {
                        bool negate = op == ScriptUnaryOperator.Negate;

                        if (value is not null)
                        {
                            if (value is int)
                            {
                                if (!negate) return value;
                                // The negation of int.MinValue only fits in a long
                                return (int)value == int.MinValue ? -(long)(int)value : (object)(-(int)value);
                            }
                            else if (value is double)
                            {
                                return negate ? -((double)value) : value;
                            }
                            else if (value is float)
                            {
                                return negate ? -((float)value) : value;
                            }
                            else if (value is long)
                            {
                                if (!negate) return value;
                                // The negation of long.MinValue only fits in a BigInteger
                                return (long)value == long.MinValue ? -(BigInteger)(long)value : (object)(-(long)value);
                            }
                            else if (value is decimal)
                            {
                                return negate ? -((decimal)value) : value;
                            }
                            else if (value is BigInteger)
                            {
                                return negate ? -((BigInteger)value) : value;
                            }
                            else
                            {
                                throw new ScriptRuntimeException(span, $"Unexpected value `{context.FormatErrorValue(value)} / Type: {context.GetTypeName(value)}`. Cannot negate(-)/positive(+) a non-numeric value");
                            }
                        }
                    }
                    break;

                    case ScriptUnaryOperator.FunctionParametersExpand:
                        return value;
                }
            }

            throw new ScriptRuntimeException(span, $"Operator `{op.ToText()}` is not supported");
        }


        public static ScriptUnaryExpression Wrap(ScriptUnaryOperator unaryOperator, ScriptToken unaryToken, ScriptExpression expression, bool transferTrivia)
        {
            if (expression is null) throw new ArgumentNullException(nameof(expression));
            var unary = new ScriptUnaryExpression()
            {
                Span = expression.Span,
                Operator = unaryOperator,
                OperatorToken = unaryToken,
                Right = expression,
            };

            if (!transferTrivia) return unary;

            var firstTerminal = expression.FindFirstTerminal();
            firstTerminal?.MoveLeadingTriviasTo(unary.OperatorToken);

            return unary;
        }
    }
}
