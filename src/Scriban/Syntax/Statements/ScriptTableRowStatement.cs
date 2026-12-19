// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using Scriban.Helpers;
using Scriban.Parsing;
using Scriban.Runtime;

namespace Scriban.Syntax
{
    /// <summary>
    /// Statement handling the `tablerow`
    /// </summary>
#if SCRIBAN_PUBLIC
    public
#else
    internal
#endif
    partial class ScriptTableRowStatement : ScriptForStatement
    {
        protected override object? EvaluateImpl(TemplateContext context)
        {
            var previousColumns = context.TableRowColumns;
            context.TableRowColumns = 1;
            try
            {
                return base.EvaluateImpl(context);
            }
            finally
            {
                context.TableRowColumns = previousColumns;
            }
        }

        protected override ScriptVariable GetLoopVariable(TemplateContext context)
        {
            return ScriptVariable.TablerowObject;
        }

        protected override void ProcessArgument(TemplateContext context, ScriptNamedArgument argument)
        {
            if (argument.Name?.Name == "cols")
            {
                if (argument.Value is null)
                {
                    throw new ScriptRuntimeException(argument.Span, "Invalid `cols` argument. Value is required.");
                }
                var columns = context.ToInt(argument.Value.Span, context.Evaluate(argument.Value));
                context.TableRowColumns = Math.Max(1, columns);
                return;
            }
            base.ProcessArgument(context, argument);
        }

        protected override void BeforeLoop(TemplateContext context)
        {
            context.Write("<tr class=\"row1\">");
        }

        protected override void AfterLoop(TemplateContext context)
        {
            context.Write("</tr>").WriteLine();
        }

        protected override object? LoopItem(TemplateContext context, LoopState state)
        {
            var localIndex = state.Index;

            var columnsCount = context.TableRowColumns;
            var columnIndex = localIndex % columnsCount;

            var tableRowLoopState = (TableRowLoopState) state;
            tableRowLoopState.Col = columnIndex;
            tableRowLoopState.ColFirst = columnIndex == 0;
            tableRowLoopState.ColLast = ((localIndex + 1) % columnsCount) == 0;

            if (columnIndex == 0 && localIndex > 0)
            {
                context.Write("</tr>").Write(context.NewLine);
                var rowIndex = (localIndex / columnsCount) + 1;
                context.Write("<tr class=\"row").Write(rowIndex.ToString(CultureInfo.InvariantCulture)).Write("\">");
            }
            context.Write("<td class=\"col").Write((columnIndex + 1).ToString(CultureInfo.InvariantCulture)).Write("\">");

            var result = base.LoopItem(context, state);

            context.Write("</td>");

            return result;
        }

        protected override LoopState CreateLoopState()
        {
            return new TableRowLoopState();
        }

        /// <summary>
        /// State for a tablerow
        /// </summary>
        protected class TableRowLoopState : LoopState
        {
            public int Col { get; set; }

            public bool ColFirst { get; set; }

            public bool ColLast { get; set; }

            public override bool Contains(string member)
            {
                if (!base.Contains(member))
                {
                    switch (member)
                    {
                        case "col":
                        case "col0":
                        case "col_first":
                        case "col_last":
                            return true;
                    }
                    return false;
                }
                return true;
            }


            public override bool TryGetValue(TemplateContext? context, SourceSpan span, string member, out object? value)
            {
                if (!base.TryGetValue(context, span, member, out value))
                {
                    switch (member)
                    {
                        case "col":
                            value = context?.IsLiquid == true ? Col + 1 : Col;
                            return true;
                        case "col0":
                            value = Col;
                            return true;
                        case "col_first":
                            value = ColFirst ? BoxHelper.TrueObject : BoxHelper.FalseObject;
                            return true;
                        case "col_last":
                            value = ColLast ? BoxHelper.TrueObject : BoxHelper.FalseObject;
                            return true;
                    }
                    return false;
                }

                return true;
            }
        }
    }
}
