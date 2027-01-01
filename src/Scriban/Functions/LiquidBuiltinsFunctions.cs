// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

#nullable enable

using System;
using System.Collections;
using System.Diagnostics.CodeAnalysis;
using Scriban.Parsing;
using Scriban.Runtime;
using Scriban.Syntax;

namespace Scriban.Functions
{
    /// <summary>
    /// Builtins functions for a Liquid TemplateContext
    /// </summary>
#if SCRIBAN_PUBLIC
    public
#else
    internal
#endif
    class LiquidBuiltinsFunctions : ScriptObject
    {
        /// <summary>
        /// This object is readonly, should not be modified by any other objects internally.
        /// </summary>
        internal static readonly ScriptObject Default = new DefaultBuiltins();

        public LiquidBuiltinsFunctions() : base(50, false)
        {
            // We copy the default scriban objects
            BuiltinFunctions.CopyWritableCloneTo(BuiltinFunctions.Default, this);
            // Converted Liquid filters call the string members on this context's private clone.
            var strings = this["string"] as ScriptObject ?? throw new InvalidOperationException("Missing builtin `string` object.");
            strings.SetValue("remove_first", Default["remove_first"], true);
            strings.SetValue("replace_first", Default["replace_first"], true);

            // And we create the liquid alias
            // Translated filters use the members on the Liquid context's private clones.
            var math = this["math"] as ScriptObject ?? throw new InvalidOperationException("Missing builtin `math` object.");
            var str = this["string"] as ScriptObject ?? throw new InvalidOperationException("Missing builtin `string` object.");
            math.SetValue("round", Default["round"], true);
            str.SetValue("slice1", Default["slice"], true);

            BuiltinFunctions.CopyWritableCloneTo(Default, this);

            // Translated filters (including those in includes) must receive the original typed input.
            var date = this["date"] as DateTimeFunctions ?? throw new InvalidOperationException("Missing builtin `date` object.");
            date.SetValue("parse_to_string", DynamicCustomFunction.Create(
                new Func<TemplateContext, object?, string?, string?, string?, string?, string?>(date.LiquidDate)), true);
        }

        private static double Round(double value, int precision = 0)
        {
            if (precision >= 0) return MathFunctions.Round(value, precision);
            // Beyond the range of a double, every finite input rounds to zero.
            if (double.IsInfinity(value) || double.IsNaN(value)) return value;
            if (precision < -308) return 0;
            var scale = Math.Pow(10, -precision);
            var rounded = Math.Round(value / scale, MidpointRounding.AwayFromZero);
            return rounded == 0 ? 0 : rounded * scale;
        }

        private static string Slice(string? text, int start, int length = 1)
        {
            // Liquid rejects a start before the beginning rather than clipping the slice.
            return text is null || start < -text.Length ? string.Empty : StringFunctions.Slice1(text, start, length);
        }

        public static bool TryLiquidToScriban(string liquidBuiltin, out string? target, out string? member)
        {
            if (liquidBuiltin is null) throw new ArgumentNullException(nameof(liquidBuiltin));

            target = null;
            member = null;

            switch (liquidBuiltin)
            {
                case "abs": target = "math"; member = "abs"; return true;
                case "append": target = "string"; member = "append"; return true;
                case "capitalize": target = "string"; member = "capitalize"; return true;
                case "ceil": target = "math"; member = "ceil"; return true;
                case "compact": target = "array"; member = "compact"; return true;
                case "concat": target = "array"; member = "concat"; return true;
                case "cycle": target = "array"; member = "cycle"; return true;
                case "date": target = "date"; member = "parse_to_string"; return true;
                case "default": target = "object"; member = "default"; return true;
                case "divided_by": target = "math"; member = "divided_by"; return true;
                case "downcase": target = "string"; member = "downcase"; return true;
                case "escape": target = "html"; member = "escape"; return true;
                case "escape_once": target = "html"; member = "escape_once"; return true;
                case "first": target = "array"; member = "first"; return true;
                case "floor": target = "math"; member = "floor"; return true;
                case "join": target = "array"; member = "join"; return true;
                case "last": target = "array"; member = "last"; return true;
                case "lstrip": target = "string"; member = "lstrip"; return true;
                case "map": target = "array"; member = "map"; return true;
                case "minus": target = "math"; member = "minus"; return true;
                case "modulo": target = "math"; member = "modulo"; return true;
                case "newline_to_br": target = "html"; member = "newline_to_br"; return true;
                case "plus": target = "math"; member = "plus"; return true;
                case "prepend": target = "string"; member = "prepend"; return true;
                case "remove": target = "string"; member = "remove"; return true;
                case "remove_first": target = "string"; member = "remove_first"; return true;
                case "replace": target = "string"; member = "replace"; return true;
                case "replace_first": target = "string"; member = "replace_first"; return true;
                case "reverse": target = "array"; member = "reverse"; return true;
                case "round": target = "math"; member = "round"; return true;
                case "rstrip": target = "string"; member = "rstrip"; return true;
                case "size": target = "object"; member = "size"; return true;
                case "slice": target = "string"; member = "slice1"; return true;
                case "sort": target = "array"; member = "sort"; return true;
                case "split": target = "string"; member = "split"; return true;
                case "strip": target = "string"; member = "strip"; return true;
                case "strip_html": target = "html"; member = "strip"; return true;
                case "strip_newlines": target = "string"; member = "strip_newlines"; return true;
                case "times": target = "math"; member = "times"; return true;
                case "truncate": target = "string"; member = "truncate"; return true;
                case "truncatewords": target = "string"; member = "truncatewords"; return true;
                case "uniq": target = "array"; member = "uniq"; return true;
                case "upcase": target = "string"; member = "upcase"; return true;
                case "contains": target = "array"; member = "contains"; return true;
            }

            return false;
        }

        /// <summary>
        /// Use an internal object to create all default builtins just once to avoid allocations of delegates/IScriptCustomFunction
        /// </summary>
        private sealed class DefaultBuiltins : ScriptObject
        {
            private static string NewlineToBr(TemplateContext context, string? text)
            {
                if (text is null || text.Length == 0) return string.Empty;

                // Liquid normalizes CRLF but preserves a bare CR, unlike html.newline_to_br.
                long length = text.Length;
                for (var i = 0; i < text.Length; i++)
                {
                    if (text[i] == '\n') length += i > 0 && text[i - 1] == '\r' ? 5 : 6;
                }
                StringFunctions.VerifyResultStringLength(context, length);
                return text.Replace("\r\n", "\n").Replace("\n", "<br />\n");
            }

            [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "Importing static members from the known LiquidBuiltinsFunctions type.")]
            public DefaultBuiltins() : base(50, false)
            {
                // ReSharper disable CollectionNeverUpdated.Local
                var math = BuiltinFunctions.Default["math"] as ScriptObject ?? throw new InvalidOperationException("Missing builtin `math` object.");
                var str = BuiltinFunctions.Default["string"] as ScriptObject ?? throw new InvalidOperationException("Missing builtin `string` object.");
                var array = BuiltinFunctions.Default["array"] as ScriptObject ?? throw new InvalidOperationException("Missing builtin `array` object.");
                var html = BuiltinFunctions.Default["html"] as ScriptObject ?? throw new InvalidOperationException("Missing builtin `html` object.");
                var objs = BuiltinFunctions.Default["object"] as ScriptObject ?? throw new InvalidOperationException("Missing builtin `object` object.");

                // NOTE: must be in sync with TryLiquidToScriban

                // ReSharper restore CollectionNeverUpdated.Local
                SetValue("abs", math["abs"], true);
                SetValue("append", str["append"], true);
                SetValue("capitalize", str["capitalize"], true);
                SetValue("ceil", math["ceil"], true);
                SetValue("compact", array["compact"], true);
                SetValue("concat", array["concat"], true);
                SetValue("cycle", array["cycle"], true);
                // "date" is already provided as a per-context deep clone by BuiltinFunctions.Default
                SetValue("default", objs["default"], true);
                SetValue("divided_by", math["divided_by"], true);
                SetValue("downcase", str["downcase"], true);
                SetValue("escape", html["escape"], true);
                //SetValue("escape_once", html["escape_once"], true);
                SetValue("first", array["first"], true);
                SetValue("floor", math["floor"], true);
                SetValue("join", array["join"], true);
                SetValue("last", array["last"], true);
                SetValue("lstrip", str["lstrip"], true);
                SetValue("map", array["map"], true);
                SetValue("minus", math["minus"], true);
                SetValue("modulo", math["modulo"], true);
                // Keep the new alias writable for existing assignments and application-provided filters.
                SetValue("newline_to_br", DynamicCustomFunction.Create(new Func<TemplateContext, string?, string>(NewlineToBr)), false);
                SetValue("plus", math["plus"], true);
                SetValue("prepend", str["prepend"], true);
                SetValue("remove", str["remove"], true);
                SetValue("remove_first", DynamicCustomFunction.Create(new Func<TemplateContext, string?, string?, string>(
                    (context, text, remove) => StringFunctions.LiquidReplaceFirst(context, text, remove))), true);
                SetValue("remove_last", DynamicCustomFunction.Create(new Func<TemplateContext, string?, string?, string>(
                    (context, text, remove) => StringFunctions.LiquidReplaceFirst(context, text, remove, fromEnd: true))), false);
                SetValue("replace", str["replace"], true);
                SetValue("replace_first", DynamicCustomFunction.Create(new Func<TemplateContext, string?, string?, string?, bool, string>(StringFunctions.LiquidReplaceFirst)), true);
                SetValue("replace_last", DynamicCustomFunction.Create(new Func<TemplateContext, string?, string?, string?, string>(
                    ReplaceLast)), false);

                static string ReplaceLast(TemplateContext context, string? text, string? match, string? replace = null)
                    => StringFunctions.LiquidReplaceFirst(context, text, match, replace, true);

                SetValue("reverse", array["reverse"], true);
                SetValue("round", DynamicCustomFunction.Create(new Func<double, int, double>(Round)), true);
                SetValue("rstrip", str["rstrip"], true);
                SetValue("size", objs["size"], true);
                SetValue("slice", DynamicCustomFunction.Create(new Func<string?, int, int, string>(Slice)), true);
                SetValue("sort", array["sort"], true);
                // sort_natural: not supported
                SetValue("split", str["split"], true);
                SetValue("strip", str["strip"], true);
                SetValue("strip_html", html["strip"], true);
                SetValue("strip_newlines", str["strip_newlines"], true);
                SetValue("times", math["times"], true);
                SetValue("truncate", str["truncate"], true);
                SetValue("truncatewords", str["truncatewords"], true);
                SetValue("uniq", array["uniq"], true);
                SetValue("upcase", str["upcase"], true);
                SetValue("contains", array["contains"], true);

                this.Import(typeof(LiquidBuiltinsFunctions), ScriptMemberImportFlags.All);
                IsReadOnly = true;
            }
        }
    }
}
