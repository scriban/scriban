// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license. See license.txt file in the project root for full license information.

using System;
using System.Collections;
using System.Collections.Generic;
using System.Data;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using NUnit.Framework;
using Scriban.Parsing;
using Scriban.Runtime;
using Scriban.Syntax;

namespace Scriban.Tests
{
    delegate string Args(object[] args);
    delegate string OptionalTextDelegate(string text = "default");

    [TestFixture]
    public class TestRuntime
    {
        [TestCase("numbers contains 2", "y")]
        [TestCase("numbers contains 4", "n")]
        [TestCase("longs contains 2", "y")]
        [TestCase("names contains 'bob'", "y")]
        [TestCase("names contains 'bo'", "n")]
        [TestCase("numbers contains '2'", "n")]
        [TestCase("mixed contains 2", "y")]
        [TestCase("mixed contains 'b'", "y")]
        [TestCase("mixed contains false", "n")]
        [TestCase("mixed contains nil", "n")]
        [TestCase("mixed contains 3", "n")]
        [TestCase("mixed contains 4", "y")]
        [TestCase("mixed contains 9007199254740993", "n")]
        [TestCase("'abc' contains 'b'", "y")]
        [TestCase("days contains 'Monday'", "y")]
        public void LiquidContainsLooksForAnItemInAList(string condition, string expected)
        {
            var template = Template.ParseLiquid("{% if " + condition + " %}y{% else %}n{% endif %}");

            var result = template.Render(new
            {
                numbers = new[] { 1, 2, 3 },
                longs = new List<long> { 1, 2, 3 },
                names = new[] { "alice", "bob" },
                mixed = new object?[] { "b", null, false, DateTime.MinValue, 2, 4m, 9007199254740992d },
                days = new[] { DayOfWeek.Monday },
            });

            Assert.That(result, Is.EqualTo(expected));
        }

        [Test]
        public void LiquidContainsDoesNotExecuteQueries()
        {
            var template = Template.ParseLiquid("{% if items contains 'a' %}y{% endif %}");
            Assert.AreEqual("", template.Render(new { items = new[] { "a" }.AsQueryable() }));
        }

        [Test]
        public void LiquidContainsStopsAtMatchAndRespectsLoopLimit()
        {
            var context = new LiquidTemplateContext { LoopLimit = 1 };
            context.PushGlobal(new ScriptObject { ["items"] = new[] { 1, 2 } });
            Assert.AreEqual("y", Template.ParseLiquid("{% if items contains 1 %}y{% endif %}").Render(context));
            Assert.Throws<ScriptRuntimeException>(() => Template.ParseLiquid("{% if items contains 2 %}y{% endif %}").Render(context));
        }

        private static ScriptPage GetPage(Template template)
        {
            return template.Page ?? throw new AssertionException("Expected parsed template page to be available.");
        }

        private static IScriptObject GetCurrentGlobal(TemplateContext context)
        {
            return context.CurrentGlobal ?? throw new AssertionException("Expected a current global script object.");
        }

        private static TException AssertThrows<TException>(Action code) where TException : Exception
        {
            return Assert.Throws<TException>(code) ?? throw new AssertionException($"Expected {typeof(TException).Name}.");
        }

        private static string RenderWithObject(string script, object value)
        {
            var context = new TemplateContext();
            context.PushGlobal(new ScriptObject { ["obj"] = value });
            return Template.Parse(script).Render(context);
        }

        [Test]
        public void TestFunctionPointerWithPath()
        {
            var script = """
                         {{ ["", "200",  "400"] | array.any @string.contains '20' }}
                         """;
            var template = Scriban.Template.Parse(script);
            var result = template.Render();
            Assert.AreEqual("true", result);

            script = """
                     {{ ["", "200",  "400"] | array.any @string.contains '50' }}
                     """;
            template = Scriban.Template.Parse(script);
            result = template.Render();
            Assert.AreEqual("false", result);
        }

        [Test]
        public void TestPipeAndNamedArguments()
        {
            var script = """
                         {{func get_values; ret [{name:'A'},{name:'B'},{name:'C'}]; end;}}4) Breaks: {{ get_values '1' two:'2' three: '3' | array.map 'name' }}
                         """;
            var template = Scriban.Template.Parse(script);
            var result = template.Render();

            Assert.AreEqual("4) Breaks: [\"A\", \"B\", \"C\"]", result);
        }

        [Test]
        public void TestNullCoallescingWithStringInterpolation()
        {
            var script = """
                         {{ "hello" ?? $"{" "}world" }}
                         """;

            //var lexer = new Lexer(script);
            //foreach (var token in lexer)
            //{
            //    Console.WriteLine(token);
            //}
            var template = Scriban.Template.Parse(script);
            var result = template.Render();

            GetPage(template).PrintTo(new ScriptPrinter(new TextWriterOutput(Console.Out)));

            Assert.AreEqual("hello", result);
        }

        [Test]
        public void String_And_Null_Concatenated_Should_Not_Null()
        {
            var context = new TemplateContext()
            {
            };
            var tmplExample1 = Template.Parse("{{'my name is ' + null}}");
            var tmplExample2 = Template.Parse("{{$'my name is {null}'}}");

            var result = tmplExample1.Render(context);
            Assert.AreEqual("my name is ", result);

            result = tmplExample2.Render(context);
            Assert.AreEqual("my name is ", result);
        }

        [Test]
        public void LimitToStringShouldApplyToCumulativeRenderOutput()
        {
            var context = new TemplateContext
            {
                LimitToString = 5
            };
            var template = Template.Parse("{{ 'abc' }}{{ 'def' }}");

            var result = template.Render(context);

            Assert.AreEqual("abcde...", result);
        }

        [Test]
        public void OutputLimitShouldFollowLimitToStringUnlessOverridden()
        {
            var context = new TemplateContext { LimitToString = 5 };
            var template = Template.Parse("abcdefgh");

            Assert.IsNull(context.OutputLimit);
            Assert.AreEqual(ScriptLimitBehavior.Truncate, context.OnStringLimit);
            Assert.AreEqual(ScriptLimitBehavior.Truncate, context.OnOutputLimit);
            Assert.AreEqual("abcde...", template.Render(context));
            context.LimitToString = 3;
            Assert.AreEqual("abc...", template.Render(context));
            context.OutputLimit = 6;
            Assert.AreEqual("abcdef...", template.Render(context));
            context.LimitToString = 1;
            Assert.AreEqual("abcdef...", template.Render(context));
            context.OutputLimit = null;
            Assert.AreEqual("a...", template.Render(context));
        }

        [TestCase(-1)]
        [TestCase(0)]
        [TestCase(20)]
        public void OutputLimitShouldAllowIndependentStringTruncation(int outputLimit)
        {
            var context = new TemplateContext { LimitToString = 3, OutputLimit = outputLimit };

            Assert.AreEqual("abc...abc...", Template.Parse("{{ 'abcd' }}{{ 'abcd' }}").Render(context));
        }

        [TestCase(-1)]
        [TestCase(0)]
        [TestCase(20)]
        public void OutputLimitShouldApplyIndependentlyOfStringLimit(int stringLimit)
        {
            var context = new TemplateContext { LimitToString = stringLimit, OutputLimit = 5 };

            Assert.AreEqual("abcde...", Template.Parse("ab{{ 'cdef' }}gh").Render(context));
            Assert.AreEqual("abcde", Template.Parse("abcde").Render(context));
            Assert.AreEqual("abcde...", Template.Parse("abcdefgh").Render(context));
        }

        [Test]
        public void OutputLimitShouldThrowBeforeWritingTheOverflowingChunk()
        {
            var context = new TemplateContext { OutputLimit = 5, OnOutputLimit = ScriptLimitBehavior.Throw };
            var template = Template.Parse("abc{{ 'def' }}");

            var exception = Assert.Throws<ScriptRuntimeException>(() => template.Render(context));

            StringAssert.Contains("OutputLimit `5`", exception!.Message);
            Assert.AreEqual("abc", context.Output.ToString());
            context.Reset();
            Assert.AreEqual("abcde", Template.Parse("abcde").Render(context));
        }

        [Test]
        public void OutputLimitShouldCountUtf16CharactersForCustomOutputs()
        {
            using var writer = new System.IO.StringWriter();
            var context = new TemplateContext { OutputLimit = 4 };
            context.PushOutput(new TextWriterOutput(writer));

            Template.Parse("é😀z!").Render(context);

            Assert.AreEqual("é😀z...", writer.ToString());
        }

        [Test]
        public void OutputLimitShouldIncludeIndentation()
        {
            var context = new TemplateContext { OutputLimit = 5, CurrentIndent = "  " };

            context.Write("ab\ncd");

            Assert.AreEqual("ab\n  ...", context.Output.ToString());
        }

        [TestCase("abcd{{ include 'test' }}", 12)]
        [TestCase("{{ capture x }}abcd{{ end }}ef", 5)]
        public void OutputLimitShouldBeSharedWithNestedOutputs(string text, int outputLimit)
        {
            var context = new TemplateContext
            {
                OutputLimit = outputLimit,
                OnOutputLimit = ScriptLimitBehavior.Throw,
                TemplateLoader = new TestIncludes.DummyLoader()
            };

            Assert.Throws<ScriptRuntimeException>(() => Template.Parse(text).Render(context));
        }

        [Test]
        public void OutputLimitThrowPolicyShouldRespectFallbackAndDisabledLimits()
        {
            var context = new TemplateContext { LimitToString = 3, OnOutputLimit = ScriptLimitBehavior.Throw };
            var template = Template.Parse("abcd");

            Assert.Throws<ScriptRuntimeException>(() => template.Render(context));
            context.OutputLimit = 0;
            Assert.AreEqual("abcd", template.Render(context));
            context.OutputLimit = null;
            context.LimitToString = 0;
            Assert.AreEqual("abcd", template.Render(context));
        }

        [Test]
        public void StringLimitPolicyShouldPreserveTheExistingConversionBoundary()
        {
            var context = new TemplateContext { LimitToString = 3, OutputLimit = 0 };

            Assert.AreEqual("abc...", context.ObjectToString("abc"));
            context.OnStringLimit = ScriptLimitBehavior.Throw;
            Assert.Throws<ScriptRuntimeException>(() => context.ObjectToString("abc"));
        }

        [Test]
        public void StringLimitShouldThrowInsteadOfTruncatingWhenRequested()
        {
            var context = new TemplateContext { LimitToString = 3, OutputLimit = 0, OnStringLimit = ScriptLimitBehavior.Throw };

            var exception = Assert.Throws<ScriptRuntimeException>(() => context.ObjectToString("abcd"));

            StringAssert.Contains("LimitToString `3`", exception!.Message);
            Assert.AreEqual("ab", context.ObjectToString("ab"));
            Assert.Throws<ScriptRuntimeException>(() => context.ObjectToString(new[] { "ab", "cd" }));
            context.LimitToString = 0;
            Assert.AreEqual("abcd", context.ObjectToString("abcd"));
        }

        [Test]
        public void ResetShouldClearCumulativeRenderOutputTracking()
        {
            var context = new TemplateContext
            {
                LimitToString = 5
            };
            var largeTemplate = Template.Parse("{{ 'abc' }}{{ 'def' }}");
            var smallTemplate = Template.Parse("{{ 'xy' }}");

            Assert.AreEqual("abcde...", largeTemplate.Render(context));

            context.Reset();

            Assert.AreEqual("xy", smallTemplate.Render(context));
        }

        [Test]
        public void RenderShouldResetCumulativeOutputTracking()
        {
            var context = new TemplateContext
            {
                LimitToString = 5
            };
            var largeTemplate = Template.Parse("{{ 'abc' }}{{ 'def' }}");
            var smallTemplate = Template.Parse("{{ 'xy' }}");

            Assert.AreEqual("abcde...", largeTemplate.Render(context));
            Assert.AreEqual("xy", smallTemplate.Render(context));
        }

        [Test]
        public void StringMultiplicationShouldRespectLimitToString()
        {
            var context = new TemplateContext
            {
                LimitToString = 5
            };
            var template = Template.Parse("{{ 'ab' * 3 }}");

            var exception = Assert.Throws<ScriptRuntimeException>(() => template.Render(context));

            StringAssert.Contains("LimitToString", exception!.Message);
        }

        [Test]
        public void EmptyStringMultiplicationShouldReturnWithoutRepeating()
        {
            var template = Template.Parse("{{ '' * 2147483647 }}");

            Assert.AreEqual(string.Empty, template.Render());
        }

        [Test]
        public void BigIntegerShiftShouldRejectOversizedAmounts()
        {
            var template = Template.Parse("{{ 1 << 65537 }}");

            var exception = Assert.Throws<ScriptRuntimeException>(() => template.Render());

            StringAssert.Contains("Shift amount", exception!.Message);
        }

        [TestCase("{{ x = 1 << 65000; for i in 1..6; x = x * x; end; 'done' }}")]
        [TestCase("{{ x = 1 << 65536; x << 65536 }}")]
        [TestCase("{{ x = 1 << 65536; x = x << 63; x + x }}")]
        [TestCase("{{ x = 1 << 65536; x = x << 63; -x - x }}")]
        public void BigIntegerOperationsShouldRejectOversizedResults(string script)
        {
            var template = Template.Parse(script);

            var exception = Assert.Throws<ScriptRuntimeException>(() => template.Render());

            StringAssert.Contains("exceeds the maximum supported integer magnitude", exception!.Message);
        }

        [TestCase("3 ^ 2000000")]
        [TestCase("(1 << 1000) ^ 2000")]
        [TestCase("2 ^ (1 << 100)")]
        public void BigIntegerPowerShouldRejectOversizedResults(string script)
        {
            var template = Template.Parse(script, lexerOptions: new LexerOptions { Lang = ScriptLang.Scientific, Mode = ScriptMode.ScriptOnly });

            var exception = Assert.Throws<ScriptRuntimeException>(() => template.Render());

            StringAssert.Contains("exceeds the maximum supported integer magnitude", exception!.Message);
        }

        [TestCase("{{ (1 << 100) * (1 << 100) == 1 << 200 }}", "true")]
        [TestCase("{{ ((1 << 65536) - 1) > 0 }}", "true")]
        public void BigIntegerOperationsShouldWorkWithinLimits(string script, string expected)
        {
            Assert.AreEqual(expected, Template.Parse(script).Render());
        }

        [TestCase("2 ^ 10", "1024")]
        [TestCase("2 ^ 64", "18446744073709551616")]
        [TestCase("(-2) ^ 3", "-8")]
        [TestCase("0 ^ 0", "1")]
        [TestCase("0 ^ 5", "0")]
        [TestCase("(-1) ^ 1000000001", "-1")]
        [TestCase("1 ^ (1 << 100)", "1")]
        public void BigIntegerPowerShouldWorkWithinLimits(string script, string expected)
        {
            var template = Template.Parse(script, lexerOptions: new LexerOptions { Lang = ScriptLang.Scientific, Mode = ScriptMode.ScriptOnly });
            Assert.AreEqual(expected, template.Render());
        }

        [TestCase("{{ a = [1]; a[0] = a; b = [1]; b[0] = b; a == b }}")]
        [TestCase("{{ a = []; b = []; for i in 1..450; a = [a]; b = [b]; end; a == b }}")]
        [TestCase("{{ a = []; b = []; for i in 1..450; a = [a]; b = [b]; end; a < b }}")]
        public void ArrayComparisonShouldRejectDeepOrCyclicArrays(string script)
        {
            var template = Template.Parse(script);

            var exception = Assert.Throws<ScriptRuntimeException>(() => template.Render());

            StringAssert.Contains("Structure is too deeply nested or contains reference loops", exception!.Message);
        }

        [Test]
        public void NestedTableRowsRestoreOuterColumns()
        {
            var template = Template.Parse("{{ tablerow i in (1..2) cols:2 }}{{ i }}{{ tablerow j in (1..2) }}inner{{ end }}{{ end }}");
            var result = template.Render();

            StringAssert.Contains("<td class=\"col2\">2", result);
            StringAssert.DoesNotContain("<td class=\"col2\">inner", result);
        }

        [TestCase(false)]
        [TestCase(true)]
        public async Task TableRowColumnsAreLocalToEachRender(bool renderAsync)
        {
            var template = Template.Parse("{{ tablerow i in items cols:n }}{{ i }}{{ end }}");

            IEnumerable<int> Items()
            {
                yield return 1;
                template.Render(new { items = new[] { 1 }, n = 1 });
                yield return 2;
            }

            var expected = template.Render(new { items = new[] { 1, 2 }, n = 2 });
            var model = new { items = Items(), n = 2 };
            var actual = renderAsync ? await template.RenderAsync(model) : template.Render(model);

            Assert.AreEqual(expected, actual);
        }

        [Test]
        public void ArrayComparisonShouldRespectLoopLimit()
        {
            // Arrays sharing structure are cheap to build but exponential to compare
            var template = Template.Parse("{{ a = [1]; b = [1]; for i in 1..18; a = [a, a]; b = [b, b]; end; a == b }}");

            var exception = Assert.Throws<ScriptRuntimeException>(() => template.Render());

            StringAssert.Contains("Exceeding number of iteration limit", exception!.Message);
        }

        [Test]
        public void ArrayComparisonShouldCheckCancellation()
        {
            using var cancellation = new CancellationTokenSource();
            var context = new TemplateContext { CancellationToken = cancellation.Token };
            var globals = new ScriptObject();
            globals.Import("cancel", new Action(cancellation.Cancel));
            context.PushGlobal(globals);

            var template = Template.Parse("{{ (cancel) == null || [1, 2] == [1, 2] }}");

            Assert.Throws<ScriptAbortException>(() => template.Render(context));
        }

        [TestCase("{{ [[1, 2], [3]] == [[1, 2], [3]] }}", "true")]
        [TestCase("{{ [[1, 2], [3]] == [[1, 2], [4]] }}", "false")]
        [TestCase("{{ [1, 2] < [2, 3] }}", "true")]
        [TestCase("{{ [] == [] }}", "true")]
        public void ArrayComparisonShouldWorkWithinLimits(string script, string expected)
        {
            Assert.AreEqual(expected, Template.Parse(script).Render());
        }

        [TestCase("{{ s = 'object.eval s'; object.eval s }}")]
        [TestCase("{{ s = '{{ object.eval_template s }}'; object.eval_template s }}")]
        public void ObjectEvalShouldRespectRecursiveLimit(string script)
        {
            var template = Template.Parse(script);
            Assert.False(template.HasErrors, template.Messages.ToString());

            var exception = Assert.Catch<Exception>(() => template.Render());

            StringAssert.Contains("recursive depth limit", exception!.Message);
        }

        [Test]
        public void RangeExpressionShouldRespectLoopLimit()
        {
            var context = new TemplateContext
            {
                LoopLimit = 5
            };
            var template = Template.Parse("1..6", lexerOptions: new LexerOptions { Mode = ScriptMode.ScriptOnly });

            var exception = Assert.Throws<ScriptRuntimeException>(() => template.Evaluate(context));

            StringAssert.Contains("LoopLimit", exception!.Message);
        }

        [Test]
        public void ArrayJoinShouldRespectLimitToString()
        {
            var context = new TemplateContext
            {
                LimitToString = 3
            };
            var template = Template.Parse("{{ ['ab', 'cd'] | array.join '' }}");

            var exception = Assert.Throws<ScriptRuntimeException>(() => template.Render(context));

            StringAssert.Contains("LimitToString", exception!.Message);
        }

        [TestCase("{{ x = 1.5 | math.format 'F10'; x | string.size }}")]
        [TestCase("{{ x = 15 | math.format 'D10'; x | string.size }}")]
        [TestCase("{{ x = 15 | math.format 'x9'; x | string.size }}")]
        [TestCase("{{ x = 1.5 | object.format 'F10'; x | string.size }}")]
        [TestCase("{{ x = 15 | object.format 'D10'; x | string.size }}")]
        [TestCase("{{ x = {} | object.format 'D10'; x | string.size }}")]
        [TestCase("{{ x = 15 | object.format 'n99999999999'; x | string.size }}")]
        public void NumberFormatPrecisionShouldRespectLimitToString(string script)
        {
            AssertLimitToStringExceeded(script, 8);
        }

        [Test]
        public void NumberFormatWithinLimitToStringShouldWork()
        {
            AssertEvaluateWithLimitToString("1.5 | math.format 'F2'", 4, "1.50");
            AssertEvaluateWithLimitToString("1234 | math.format '#,##0'", 5, "1,234");
            AssertEvaluateWithLimitToString("1.5 | object.format '0.00'", 4, "1.50");
            AssertEvaluateWithLimitToString("255 | object.format 'X8'", 8, "000000FF");
            AssertEvaluateWithLimitToString("1 | math.format 'F10'", 0, "1.0000000000");
        }

        [TestCase("{{ x = regex.replace 'aaa' 'a' 'bb'; x | string.size }}")]
        [TestCase("{{ x = regex.replace 'aaa' 'a+' '$0$0'; x | string.size }}")]
        [TestCase("{{ x = regex.replace 'aaa' '(a+)' '$1$1'; x | string.size }}")]
        public void RegexReplaceShouldRespectLimitToString(string script)
        {
            AssertLimitToStringExceeded(script, 5);
        }

        [Test]
        public void RegexReplaceGrowthLoopShouldRespectLimitToString()
        {
            AssertLimitToStringExceeded("{{ s = 'a'; for i in 1..25; s = s | regex.replace 'a' 'aa'; end; s | string.size }}", 1000);
        }

        [Test]
        public void RegexReplaceWithinLimitToStringShouldWork()
        {
            AssertEvaluateWithLimitToString("'abbbbcccd' | regex.replace 'b+c+' '-Yo-'", 6, "a-Yo-d");
            AssertEvaluateWithLimitToString("'john smith' | regex.replace `(\\w+) (\\w+)` '$2 $1'", 10, "smith john");
            // Growing first, then shrinking: the final result fits in the limit
            AssertEvaluateWithLimitToString("'abbbb' | regex.replace `a|bbbb` 'xx'", 4, "xxxx");
            AssertEvaluateWithLimitToString("regex.replace 'aaa' 'a' 'bbbbbbbb'", 0, "bbbbbbbbbbbbbbbbbbbbbbbb");
        }

        [Test]
        public void StringEscapeShouldRespectLimitToString()
        {
            AssertLimitToStringExceeded("{{ x = '\"\"\"' | string.escape; x | string.size }}", 5);
            AssertLimitToStringExceeded("{{ s = '\"'; for i in 1..20; s = s | string.escape; end; s | string.size }}", 1000);
            // Control characters are escaped as `\xHH` (4 characters)
            AssertLimitToStringExceeded("{{ x = text | string.escape; x | string.size }}", 7, "\u0001\u0002");
            AssertEvaluateWithLimitToString("text | string.escape", 8, "\\x01\\x02", "\u0001\u0002");
            AssertEvaluateWithLimitToString("'\"a\"' | string.escape", 5, "\\\"a\\\"");
        }

        [Test]
        public void RegexEscapeShouldRespectLimitToString()
        {
            AssertLimitToStringExceeded("{{ x = 'a.b.c' | regex.escape; x | string.size }}", 6);
            AssertLimitToStringExceeded("{{ s = '.'; for i in 1..20; s = s | regex.escape; end; s | string.size }}", 1000);
            AssertEvaluateWithLimitToString("'a.b.c' | regex.escape", 7, "a\\.b\\.c");
        }

        [Test]
        public void StringReplaceShouldRespectLimitToString()
        {
            AssertLimitToStringExceeded("{{ x = 'a' * 4 | string.replace 'a' 'aa'; x | string.size }}", 5);
            AssertLimitToStringExceeded("{{ s = 'a'; for i in 1..25; s = s | string.replace 'a' 'aa'; end; s | string.size }}", 1000);
            AssertEvaluateWithLimitToString("'aaaa' | string.replace 'a' 'b'", 4, "bbbb");
            AssertEvaluateWithLimitToString("'abab' | string.replace 'b' 'cc'", 6, "accacc");
            AssertEvaluateWithLimitToString("'abab' | string.replace 'b' 'cc'", 0, "accacc");
        }

        [Test]
        public void DateToStringShouldRespectLimitToString()
        {
            AssertLimitToStringExceeded("{{ x = date.now | date.to_string ('%Y' * 3); x | string.size }}", 10);
            AssertLimitToStringExceeded("{{ x = date.parse_to_string '2016/01/05' ('%Y' * 3); x | string.size }}", 10);
            AssertEvaluateWithLimitToString("date.parse '2016/01/05' | date.to_string '%Y-%m-%d'", 10, "2016-01-05");
            AssertEvaluateWithLimitToString("date.parse_to_string '2016/01/05' '%Y-%m-%d'", 10, "2016-01-05");
            AssertEvaluateWithLimitToString("date.parse '2016/01/05' | date.to_string ('%Y' * 3)", 0, "201620162016");
        }

        [Test]
        public void StringInterpolationDoublingLoopShouldRespectLimitToString()
        {
            const string script = "{{ s = 'x' }}{{ for i in 1..27 }}{{ s = $\"{s}{s}\" }}{{ end }}{{ s.size }}";
            AssertLimitToStringExceeded(script, 1000);
            // Also verify default LimitToString (1,048,576) stops the doubling loop before exhausting memory
            var template = Template.Parse(script);
            Assert.False(template.HasErrors, template.Messages.ToString());
            var exception = Assert.Throws<ScriptRuntimeException>(() => template.Render(new TemplateContext()));
            StringAssert.Contains("LimitToString", exception!.Message);
        }

        [Test]
        public async Task StringInterpolationDoublingLoopShouldRespectLimitToStringAsync()
        {
            const string script = "{{ s = 'x' }}{{ for i in 1..27 }}{{ s = $\"{s}{s}\" }}{{ end }}{{ s.size }}";
            await AssertLimitToStringExceededAsync(script, 1000);
            var template = Template.Parse(script);
            Assert.False(template.HasErrors, template.Messages.ToString());
            var exception = Assert.ThrowsAsync<ScriptRuntimeException>(async () => await template.RenderAsync(new TemplateContext()));
            StringAssert.Contains("LimitToString", exception!.Message);
        }

        [Test]
        public void StringInterpolationShouldRespectLimitToStringBoundaries()
        {
            // Exact boundary (== LimitToString) succeeds; LimitToString + 1 throws
            AssertEvaluateWithLimitToString("$\"{text}\"", 10, "0123456789", "0123456789");
            AssertLimitToStringExceeded("{{ x = $\"{text}\"; x.size }}", 10, "0123456789a");

            // Literal-only interpolated string
            AssertEvaluateWithLimitToString("$\"0123456789\"", 10, "0123456789");
            AssertLimitToStringExceeded("{{ x = $\"0123456789a\"; x.size }}", 10);

            // Multi-part interpolation (literals + expressions + trailing empty/null parts)
            AssertEvaluateWithLimitToString("$\"ab{'cd'}ef{'gh'}\"", 8, "abcdefgh");
            AssertEvaluateWithLimitToString("$\"{'12345'}{'67890'}{null}{''}\"", 10, "1234567890");
            AssertLimitToStringExceeded("{{ x = $\"ab{'cd'}ef{'gh'}\"; x.size }}", 7);
            AssertLimitToStringExceeded("{{ x = $\"{'abc'}{'def'}{'ghi'}\"; x.size }}", 8);

            // Nested interpolation
            AssertEvaluateWithLimitToString("$\"{$\"{'ab'}{'cd'}\"}{$\"{'ef'}{'gh'}\"}\"", 8, "abcdefgh");
            AssertLimitToStringExceeded("{{ x = $\"{$\"{'ab'}{'cd'}\"}{$\"{'ef'}{'gh'}\"}\"; x.size }}", 7);

            // Disabled limits (LimitToString <= 0)
            AssertEvaluateWithLimitToString("$\"{'12345'}{'678901'}\"", 0, "12345678901");
            AssertEvaluateWithLimitToString("$\"{'12345'}{'678901'}\"", -1, "12345678901");
            AssertEvaluateWithLimitToString("s = 'x'; for i in 1..5; s = $\"{s}{s}\"; end; s", 0, new string('x', 32));
            AssertEvaluateWithLimitToString("s = 'x'; for i in 1..5; s = $\"{s}{s}\"; end; s", -1, new string('x', 32));
        }

        [Test]
        public async Task StringInterpolationShouldRespectLimitToStringBoundariesAsync()
        {
            await AssertEvaluateWithLimitToStringAsync("$\"{text}\"", 10, "0123456789", "0123456789");
            await AssertLimitToStringExceededAsync("{{ x = $\"{text}\"; x.size }}", 10, "0123456789a");

            await AssertEvaluateWithLimitToStringAsync("$\"ab{'cd'}ef{'gh'}\"", 8, "abcdefgh");
            await AssertEvaluateWithLimitToStringAsync("$\"{'12345'}{'67890'}{null}{''}\"", 10, "1234567890");
            await AssertLimitToStringExceededAsync("{{ x = $\"ab{'cd'}ef{'gh'}\"; x.size }}", 7);
            await AssertLimitToStringExceededAsync("{{ x = $\"{'abc'}{'def'}{'ghi'}\"; x.size }}", 8);

            await AssertEvaluateWithLimitToStringAsync("$\"{$\"{'ab'}{'cd'}\"}{$\"{'ef'}{'gh'}\"}\"", 8, "abcdefgh");
            await AssertLimitToStringExceededAsync("{{ x = $\"{$\"{'ab'}{'cd'}\"}{$\"{'ef'}{'gh'}\"}\"; x.size }}", 7);

            await AssertEvaluateWithLimitToStringAsync("$\"{'12345'}{'678901'}\"", 0, "12345678901");
            await AssertEvaluateWithLimitToStringAsync("$\"{'12345'}{'678901'}\"", -1, "12345678901");
        }

        [Test]
        public void StringInterpolationShouldEnforceThrowPolicyAndNonStringGuards()
        {
            // Allocation guard throws even when OnStringLimit is Truncate (default)
            var truncateContext = new TemplateContext { LimitToString = 8, OutputLimit = 0, OnStringLimit = ScriptLimitBehavior.Truncate };
            var overflowTemplate = Template.Parse("{{ $\"{'12345'}{'6789'}\" }}");
            var ex = Assert.Throws<ScriptRuntimeException>(() => overflowTemplate.Render(truncateContext));
            StringAssert.Contains("LimitToString `8`", ex!.Message);

            // Rendering an exact-limit interpolated string still applies normal ObjectToString rendering truncation
            var exactTemplate = Template.Parse("{{ $\"{'1234'}{'5678'}\" }}");
            Assert.AreEqual("12345678...", exactTemplate.Render(truncateContext));

            // With OnStringLimit = Throw, evaluating exact-limit string interpolation still succeeds
            var throwContext = new TemplateContext { LimitToString = 8, OutputLimit = 0, OnStringLimit = ScriptLimitBehavior.Throw };
            var exactExpr = Template.Parse("$\"{'1234'}{'5678'}\"", lexerOptions: new LexerOptions { Mode = ScriptMode.ScriptOnly });
            Assert.AreEqual("12345678", exactExpr.Evaluate(throwContext));

            // Non-string values (objects, arrays, booleans) go through ObjectToString and enforce LimitToString & ObjectRecursionLimit
            var objContext = new TemplateContext { LimitToString = 16, OutputLimit = 0 };
            objContext.PushGlobal(new ScriptObject
            {
                { "big", new ScriptObject { ["a"] = new string('x', 64) } },
                { "arr", new ScriptArray { 1, 2, 3 } },
                { "flag", true },
            });
            Assert.AreEqual("true:[1, 2, 3]", Template.Parse("$\"{flag}:{arr}\"", lexerOptions: new LexerOptions { Mode = ScriptMode.ScriptOnly }).Evaluate(objContext));
            var bigEx = Assert.Throws<ScriptRuntimeException>(() => Template.Parse("{{ x = $\"{big}\"; x.size }}").Render(objContext));
            StringAssert.Contains("LimitToString", bigEx!.Message);

            // Self-referencing ScriptObject in interpolation must fail cleanly via ObjectRecursionLimit instead of stack overflowing
            var cyclic = new ScriptObject();
            cyclic["self"] = cyclic;
            var cyclicContext = new TemplateContext { LimitToString = 1024, OutputLimit = 0 };
            cyclicContext.PushGlobal(new ScriptObject { { "cyclic", cyclic } });
            var cyclicEx = Assert.Throws<ScriptRuntimeException>(() => Template.Parse("{{ x = $\"{cyclic}\"; x.size }}").Render(cyclicContext));
            StringAssert.Contains("Structure is too deeply nested or contains reference loops", cyclicEx!.Message);
        }

        [TestCase(false)]
        [TestCase(true)]
        public async Task StringConcatenationHonorsHostFormatting(bool useAsync)
        {
            var context = new StringFormattingContext { LimitToString = 6, OnStringLimit = ScriptLimitBehavior.Throw };
            var template = Template.Parse("s = 'secret' + 'ab'; s += 'secret'; s", lexerOptions: new LexerOptions { Mode = ScriptMode.ScriptOnly });
            Assert.False(template.HasErrors, template.Messages.ToString());
            Assert.AreEqual("*ab*", useAsync ? await template.EvaluateAsync(context) : template.Evaluate(context));

            context.PushGlobal(new ScriptObject { ["text"] = "123456" });
            var exact = Template.Parse("text + ''", lexerOptions: new LexerOptions { Mode = ScriptMode.ScriptOnly });
            Assert.AreEqual("123456", useAsync ? await exact.EvaluateAsync(context) : exact.Evaluate(context));
            Assert.Throws<ScriptRuntimeException>(() => context.ObjectToString("123456"));
        }

        private sealed class StringFormattingContext : TemplateContext
        {
            public override string? ObjectToString(object? value, bool nested = false)
            {
                return value switch
                {
                    "secret" => "*",
                    42 or "?" => "answer",
                    _ => base.ObjectToString(value, nested)
                };
            }
        }

        [TestCase("$\"{42}!\"", 0)]
        [TestCase("'!' + 42", 4)]
        [TestCase("'?' + '!'", 4)]
        [TestCase("x = '!'; x += 42", 9)]
        public void StringGuardsCheckHostFormattedLength(string expression, int offset)
        {
            var context = new StringFormattingContext { LimitToString = 6, OutputLimit = 0 };
            var template = Template.Parse(expression, lexerOptions: new LexerOptions { Mode = ScriptMode.ScriptOnly });
            Assert.False(template.HasErrors, template.Messages.ToString());
            var sync = AssertThrows<ScriptRuntimeException>(() => template.Evaluate(context));
            var asyncError = Assert.ThrowsAsync<ScriptRuntimeException>(async () => await template.EvaluateAsync(context));
            StringAssert.Contains("LimitToString `6`", sync.Message);
            Assert.AreEqual(offset, sync.Span.Start.Offset);
            Assert.AreEqual(sync.Message, asyncError?.Message);
        }

        [TestCase(false)]
        [TestCase(true)]
        public async Task InterpolationUsesContextFormatting(bool useAsync)
        {
            var context = new TemplateContext();
            var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
            culture.NumberFormat.NumberDecimalSeparator = ",";
            context.PushCulture(culture);
            var template = Template.Parse("$\"{1.5}:{false}:{empty}:{[1, 2]}\"", lexerOptions: new LexerOptions { Mode = ScriptMode.ScriptOnly });
            Assert.False(template.HasErrors, template.Messages.ToString());
            Assert.AreEqual("1,5:false::[1, 2]", useAsync ? await template.EvaluateAsync(context) : template.Evaluate(context));
        }

        [Test]
        public void StringConcatenationShouldRespectLimitToString()
        {
            AssertLimitToStringExceeded("{{ s = 'x'; for i in 1..25; s = s + s; end; s.size }}", 1000);
            AssertLimitToStringExceeded("{{ s = 'x'; for i in 1..25; s += s; end; s.size }}", 1000);
            AssertLimitToStringExceeded("{{ x = '12345' + '678901'; x.size }}", 10);
            AssertEvaluateWithLimitToString("'12345' + '67890'", 10, "1234567890");
            AssertEvaluateWithLimitToString("'1234567890' + ''", 10, "1234567890");
            AssertEvaluateWithLimitToString("'12345' + '678901'", 0, "12345678901");
            AssertEvaluateWithLimitToString("'12345' + '678901'", -1, "12345678901");
        }

        [Test]
        public async Task StringConcatenationShouldRespectLimitToStringAsync()
        {
            await AssertLimitToStringExceededAsync("{{ s = 'x'; for i in 1..25; s = s + s; end; s.size }}", 1000);
            await AssertLimitToStringExceededAsync("{{ s = 'x'; for i in 1..25; s += s; end; s.size }}", 1000);
            await AssertLimitToStringExceededAsync("{{ x = '12345' + '678901'; x.size }}", 10);
            await AssertEvaluateWithLimitToStringAsync("'12345' + '67890'", 10, "1234567890");
            await AssertEvaluateWithLimitToStringAsync("'12345' + '678901'", 0, "12345678901");
        }

        private static void AssertLimitToStringExceeded(string script, int limitToString, string? text = null)
        {
            var template = Template.Parse(script);
            Assert.False(template.HasErrors, template.Messages.ToString());
            var context = CreateLimitToStringContext(limitToString, text);

            var exception = Assert.Throws<ScriptRuntimeException>(() => template.Render(context));

            StringAssert.Contains("LimitToString", exception!.Message);
        }

        private static async Task AssertLimitToStringExceededAsync(string script, int limitToString, string? text = null)
        {
            var template = Template.Parse(script);
            Assert.False(template.HasErrors, template.Messages.ToString());
            var context = CreateLimitToStringContext(limitToString, text);

            var exception = Assert.ThrowsAsync<ScriptRuntimeException>(async () => await template.RenderAsync(context));

            StringAssert.Contains("LimitToString", exception!.Message);
            await Task.CompletedTask;
        }

        private static void AssertEvaluateWithLimitToString(string expression, int limitToString, string expected, string? text = null)
        {
            // Evaluate instead of Render: rendering a string that reaches LimitToString truncates it with `...`
            var template = Template.Parse(expression, lexerOptions: new LexerOptions { Mode = ScriptMode.ScriptOnly });
            Assert.False(template.HasErrors, template.Messages.ToString());
            var context = CreateLimitToStringContext(limitToString, text);

            Assert.AreEqual(expected, template.Evaluate(context));
        }

        private static async Task AssertEvaluateWithLimitToStringAsync(string expression, int limitToString, string expected, string? text = null)
        {
            var template = Template.Parse(expression, lexerOptions: new LexerOptions { Mode = ScriptMode.ScriptOnly });
            Assert.False(template.HasErrors, template.Messages.ToString());
            var context = CreateLimitToStringContext(limitToString, text);

            Assert.AreEqual(expected, await template.EvaluateAsync(context));
        }

        private static TemplateContext CreateLimitToStringContext(int limitToString, string? text)
        {
            var context = new TemplateContext { LimitToString = limitToString, OutputLimit = 0 };
            if (text is not null)
            {
                context.PushGlobal(new ScriptObject { { "text", text } });
            }
            return context;
        }

        [Test]
        public void ArraySizeShouldRespectLoopLimitForInternalIteration()
        {
            var context = new TemplateContext
            {
                LoopLimit = 5
            };
            context.PushGlobal(new ScriptObject
            {
                { "numbers", Enumerable.Range(0, 10) }
            });

            var template = Template.Parse("{{ numbers | array.size }}");

            var exception = Assert.Throws<ScriptRuntimeException>(() => template.Render(context));

            StringAssert.Contains("iteration limit `5`", exception!.Message);
        }

        [Test]
        public void ArrayAddShouldRespectLoopLimitForInternalIteration()
        {
            var context = new TemplateContext
            {
                LoopLimit = 5
            };
            context.PushGlobal(new ScriptObject
            {
                { "numbers", Enumerable.Range(0, 10).ToList() }
            });

            var template = Template.Parse("{{ numbers | array.add 10 | array.size }}");

            var exception = Assert.Throws<ScriptRuntimeException>(() => template.Render(context));

            StringAssert.Contains("iteration limit `5`", exception!.Message);
        }

        [Test]
        public void ArrayRemoveAtShouldRespectLoopLimitForInternalIteration()
        {
            var context = new TemplateContext
            {
                LoopLimit = 5
            };
            context.PushGlobal(new ScriptObject
            {
                { "numbers", Enumerable.Range(0, 10).ToList() }
            });

            var template = Template.Parse("{{ numbers | array.remove_at 0 | array.size }}");

            var exception = Assert.Throws<ScriptRuntimeException>(() => template.Render(context));

            StringAssert.Contains("iteration limit `5`", exception!.Message);
        }

        [Test]
        public void ObjectSizeShouldRespectLoopLimitForInternalIteration()
        {
            var context = new TemplateContext
            {
                LoopLimit = 5
            };
            context.PushGlobal(new ScriptObject
            {
                { "numbers", Enumerable.Range(0, 10) }
            });

            var template = Template.Parse("{{ numbers | object.size }}");

            var exception = Assert.Throws<ScriptRuntimeException>(() => template.Render(context));

            StringAssert.Contains("iteration limit `5`", exception!.Message);
        }

        [Test]
        public void ObjectKeysShouldRespectLoopLimitForInternalIteration()
        {
            var context = new TemplateContext
            {
                LoopLimit = 5
            };
            context.PushGlobal(new ScriptObject
            {
                { "items", Enumerable.Range(0, 10).ToDictionary(index => index.ToString(CultureInfo.InvariantCulture), index => (object?)index) }
            });

            var template = Template.Parse("{{ items | object.keys | array.size }}");

            var exception = Assert.Throws<ScriptRuntimeException>(() => template.Render(context));

            StringAssert.Contains("iteration limit `5`", exception!.Message);
        }

        [Test]
        public void ObjectValuesShouldRespectLoopLimitForInternalIteration()
        {
            var context = new TemplateContext
            {
                LoopLimit = 5
            };
            context.PushGlobal(new ScriptObject
            {
                { "items", Enumerable.Range(0, 10).ToDictionary(index => index.ToString(CultureInfo.InvariantCulture), index => (object?)index) }
            });

            var template = Template.Parse("{{ items | object.values | array.size }}");

            var exception = Assert.Throws<ScriptRuntimeException>(() => template.Render(context));

            StringAssert.Contains("iteration limit `5`", exception!.Message);
        }

        [Test]
        public void ArrayJoinShouldRespectLoopLimitForInternalIteration()
        {
            var context = new TemplateContext
            {
                LoopLimit = 5
            };
            context.PushGlobal(new ScriptObject
            {
                { "numbers", Enumerable.Range(0, 10) }
            });

            var template = Template.Parse("{{ numbers | array.join '' }}");

            var exception = Assert.Throws<ScriptRuntimeException>(() => template.Render(context));

            StringAssert.Contains("iteration limit `5`", exception!.Message);
        }

        [Test]
        public void ArrayOffsetShouldRespectLoopLimitForInternalIteration()
        {
            var context = new TemplateContext
            {
                LoopLimit = 5
            };
            context.PushGlobal(new ScriptObject
            {
                { "numbers", Enumerable.Range(0, 10) }
            });

            var template = Template.Parse("{{ numbers | array.offset 8 | array.first }}");

            var exception = Assert.Throws<ScriptRuntimeException>(() => template.Render(context));

            StringAssert.Contains("iteration limit `5`", exception!.Message);
        }

        [Test]
        public void ArrayInsertAtShouldRespectLoopLimitForInternalIteration()
        {
            var context = new TemplateContext
            {
                LoopLimit = 10
            };
            var template = Template.Parse("{{ [1] | array.insert_at 200000000 'x' | array.size }}");

            var exception = Assert.Throws<ScriptRuntimeException>(() => template.Render(context));

            StringAssert.Contains("iteration limit `10`", exception!.Message);
        }

        [Test]
        public void ArrayIndexedAssignmentShouldRespectLoopLimitForExpansion()
        {
            var context = new TemplateContext
            {
                LoopLimit = 10
            };
            var template = Template.Parse("{{ values = []; values[11] = 1; values.size }}");

            var exception = Assert.Throws<ScriptRuntimeException>(() => template.Render(context));

            StringAssert.Contains("iteration limit `10`", exception!.Message);
        }

        [Test]
        public void ArrayMultiplyShouldRespectLoopLimitForInternalIteration()
        {
            var context = new TemplateContext
            {
                LoopLimit = 10
            };
            var template = Template.Parse("{{ ([1, 2, 3, 4, 5] * 50000000) | array.size }}");

            var exception = Assert.Throws<ScriptRuntimeException>(() => template.Render(context));

            StringAssert.Contains("iteration limit `10`", exception!.Message);
        }

        [Test]
        public void LazyArrayMultiplyShouldRespectLoopLimitForEmptySequence()
        {
            var context = new TemplateContext
            {
                LoopLimit = 10
            };
            var template = Template.Parse("{{ (([] | array.reverse) * 11) | array.size }}");

            var exception = Assert.Throws<ScriptRuntimeException>(() => template.Render(context));

            StringAssert.Contains("iteration limit `10`", exception!.Message);
        }

        [Test]
        public void LazyArrayMultiplyShouldAllowWorkWithinLoopLimit()
        {
            var context = new TemplateContext
            {
                LoopLimit = 10
            };
            var template = Template.Parse("{{ (([1] | array.reverse) * 3) | array.size }}");

            Assert.AreEqual("3", template.Render(context));
        }

        [Test]
        public void NestedInternalIterationShouldShareLoopLimit()
        {
            var context = new TemplateContext
            {
                LoopLimit = 10
            };
            var template = Template.Parse("{{ (([1, 2, 3, 4, 5] | array.filter @(do; ret false; end)) * 2) | array.size }}");

            var exception = Assert.Throws<ScriptRuntimeException>(() => template.Render(context));

            StringAssert.Contains("iteration limit `10`", exception!.Message);
        }

        [Test]
        public void InternalIterationShouldShareContainingLoopLimit()
        {
            var context = new TemplateContext
            {
                LoopLimit = 10
            };
            var template = Template.Parse("{{ for i in 1..2; [1, 2, 3, 4, 5] | array.reverse | array.size; end }}");

            var exception = Assert.Throws<ScriptRuntimeException>(() => template.Render(context));

            StringAssert.Contains("iteration limit `10`", exception!.Message);
        }

        [Test]
        public void BatchedInternalIterationShouldShareContainingLoopLimit()
        {
            var context = new TemplateContext
            {
                LoopLimit = 10
            };
            var template = Template.Parse("{{ values = [1, 2, 3, 4, 5]; for i in 1..2; values * 1 | array.size; end }}");

            var exception = Assert.Throws<ScriptRuntimeException>(() => template.Render(context));

            StringAssert.Contains("iteration limit `10`", exception!.Message);
        }

        [Test]
        public void SequentialInternalIterationShouldUseSeparateLoopLimits()
        {
            var context = new TemplateContext
            {
                LoopLimit = 5
            };
            var template = Template.Parse("{{ [1, 2, 3, 4, 5] | array.reverse | array.size; [1, 2, 3, 4, 5] | array.reverse | array.size }}");

            Assert.AreEqual("55", template.Render(context));
        }

        [Test]
        public void DisposedLazyIterationShouldReleaseLoopLimitScope()
        {
            var context = new TemplateContext
            {
                LoopLimit = 5
            };
            var template = Template.Parse("{{ [1, 2, 3, 4, 5] | array.reverse | array.first; [1, 2, 3, 4, 5] | array.reverse | array.size }}");

            Assert.AreEqual("55", template.Render(context));
        }

        [Test]
        public void FailedInternalIterationShouldReleaseLoopLimitScope()
        {
            var context = new TemplateContext
            {
                LoopLimit = 5
            };
            var failingTemplate = Template.Parse("{{ [1, 2, 3, 4, 5, 6] | array.reverse | array.size }}");
            var validTemplate = Template.Parse("{{ [1] | array.reverse | array.size }}");

            Assert.Throws<ScriptRuntimeException>(() => failingTemplate.Render(context));

            Assert.AreEqual("1", validTemplate.Render(context));
        }

        [Test]
        public void ZeroLoopLimitShouldDisableInternalIterationLimit()
        {
            var context = new TemplateContext
            {
                LoopLimit = 0
            };
            var template = Template.Parse("{{ 1..1100 | array.reverse | array.size }}");

            Assert.AreEqual("1100", template.Render(context));
        }

        [Test]
        public void ArrayMultiplyShouldRejectOverflowingResultLength()
        {
            var context = new TemplateContext
            {
                LoopLimit = 0
            };
            var template = Template.Parse("{{ [1, 2, 3, 4, 5] * 429496730 }}");

            var exception = Assert.Throws<ScriptRuntimeException>(() => template.Render(context));

            StringAssert.Contains("maximum supported array length", exception!.Message);
        }

        [Test]
        public void InternalArrayEnumerationShouldCheckCancellation()
        {
            using var cancellation = new CancellationTokenSource();
            cancellation.Cancel();

            var context = new TemplateContext
            {
                CancellationToken = cancellation.Token
            };
            context.PushGlobal(new ScriptObject
            {
                { "numbers", Enumerable.Range(0, 10) }
            });

            var template = Template.Parse("{{ numbers | array.size }}");

            Assert.Throws<ScriptAbortException>(() => template.Render(context));
        }

        [Test]
        public void TestAssignValToDictionary()
        {
            var dict = new Dictionary<string, string>();
            dict["name"] = "bob";
            var model = new ScriptObject();
            model.Add("dict", dict);
            var context = new TemplateContext();
            context.PushGlobal(model);

            var input = "{{dict.location = \"home\"}}";
            var template = Template.Parse(input);
            var results = template.Render(context);

            input = "{{dict[\"location\"] = \"home\"}}";
            template = Template.Parse(input);
            results = template.Render(context);
            // Assert.AreEqual("", results);
        }

        [Test]
        public void TestScriptObjectAsDictionary()
        {
            var model = (IDictionary)(new ScriptObject());
            model.Add("name", "John");
            model.Add("age", 20);
            Assert.AreEqual("John", model["name"]);
            Assert.AreEqual(20, model["age"]);
        }

        [Test]
        public void TestLazy()
        {
            var input = @"{{ value }}";
            var template = Template.Parse(input);
            var result = template.Render(new { value = new ScriptLazy<int>(() => 1)});
            Assert.AreEqual("1", result);
        }

        [Test]
        public void TestEval()
        {
            var input = @"{{ x = object.eval '1 + 1' }}";
            var template = Template.Parse(input);
            var context = new TemplateContext();
            var result = template.Render(context);
            Assert.AreEqual("", result);
            Assert.AreEqual(2, ((ScriptObject)GetCurrentGlobal(context))["x"]);

            input = @"{{ x = object.eval '+' }}";
            template = Template.Parse(input);
            context = new TemplateContext();
            Assert.Throws<ScriptRuntimeException>( () => template.Render(context));
        }

        [Test]
        public void TestEnumerator()
        {
            var input = @"{{
  queue.add 'a'
  for x in queue.flush
    x
    if x == 'a'; queue.add 'b'; end
  end
}}";
            var template = Template.Parse(input);

            var test = template.Render(new { queue = new QueueBuiltin() });
            Assert.AreEqual("ab", test);
        }

        class QueueBuiltin : ScriptObject
        {
            static Queue<string> queue = new();

            public static void Add(string x) => queue.Enqueue(x);

            public static IEnumerable<string> Flush()
            {
                while (queue.TryDequeue(out var x))
                    yield return x;
            }
        }


        [Test]
        public void TestDateParse()
        {
            Template template = Template.Parse(
                @"{{date.format='%FT%T.%N%Z'}}{{ date.parse '2018~06~17~13~59~+08:00' '%Y~%m~%d~%H~%M~%Z' }}");
            var result = template.Render();
            Console.WriteLine(result);
        }


        [Test]
        public void TestLoop()
        {

            var template = Template.Parse(@"{{
my_function(x) = x * i
result = 0
for i in [1,2,3,4]
    result = result + (my_function 10)
end
}}Result: {{ result }}
");
            var result = template.Render();




        }





        [Test]
        public void TestPars()
        {
            string Dump(params object[] args)
            {
                return "hello";
            }

            ScriptObject model = new ScriptObject();
            ScriptObject debug = new ScriptObject();
            Args dump = Dump;

            debug.Import("dump", dump);
            model["debug"] = debug;

            var input = "{{debug.dump(10, \"hello\", [0, 1, 2])}}";
            var template = Template.Parse(input);
            var result = template.Render(model);

            Assert.AreEqual("hello", result);
        }

        [Test]
        public void TestUlong()
        {
            var input = @"{{if value > 0; 1; else; 2; end;}}";

            var template = Template.Parse(input);
            var result = template.Render(new { value = (ulong)1 });
            Assert.AreEqual("1", result);
        }

        [Test]
        public void TestUint()
        {
            var input = @"{{ 1 + value }}";

            var template = Template.Parse(input);
            var result = template.Render(new { value = uint.MaxValue });
            Assert.AreEqual("4294967296", result);
        }

        [Test]
        public void TestDictionaryInt()
        {
            int MyInt = 1;
            Dictionary<int, string> MyDict = new();
            MyDict.Add(MyInt, "hello");

            string templateTxt = "{{ MyDict[MyInt] }}";

            Template template = Template.Parse(templateTxt);
            var result = template.Render(new { MyDict, MyInt }, member => member.Name);

            Assert.AreEqual("hello", result);
        }

        [Test]
        public void TesterFilterEvaluation()
        {
            var result = Template.Parse("{{['', '200', '','400'] | array.filter @string.empty}}").Evaluate(new TemplateContext());
            Assert.IsInstanceOf<ScriptRange>(result);
            var array = (ScriptRange)(result ?? throw new AssertionException("Expected a ScriptRange."));
            Assert.AreEqual(2, array.Count);
            Assert.AreEqual("", array[0]);
            Assert.AreEqual("", array[1]);
        }

        [Test]
        public void TestGetTypeName()
        {
            var context = new TemplateContext();

            Assert.AreEqual("bool", context.GetTypeName(true));
            Assert.AreEqual("bool", context.GetTypeName(false));
            Assert.AreEqual("byte", context.GetTypeName((byte)1));
            Assert.AreEqual("sbyte", context.GetTypeName((sbyte)1));
            Assert.AreEqual("ushort", context.GetTypeName((ushort)1));
            Assert.AreEqual("short", context.GetTypeName((short)1));
            Assert.AreEqual("uint", context.GetTypeName((uint)1));
            Assert.AreEqual("int", context.GetTypeName((int)1));
            Assert.AreEqual("ulong", context.GetTypeName((ulong)1));
            Assert.AreEqual("long", context.GetTypeName((long)1));
            Assert.AreEqual("float", context.GetTypeName((float)1.5f));
            Assert.AreEqual("double", context.GetTypeName((double)1.5));
            Assert.AreEqual("decimal", context.GetTypeName((decimal)1.5m));
            Assert.AreEqual("bigint", context.GetTypeName(new BigInteger(1)));
            Assert.AreEqual("string", context.GetTypeName("test"));
            Assert.AreEqual("range", context.GetTypeName(new ScriptRange()));
            Assert.AreEqual("array", context.GetTypeName(new ScriptArray()));
            Assert.AreEqual("array", context.GetTypeName(new ScriptArray<float>()));
            Assert.AreEqual("object", context.GetTypeName(new ScriptObject()));
            Assert.AreEqual("function", context.GetTypeName(DelegateCustomAction.Create(() => { })));
            Assert.AreEqual("enum", context.GetTypeName(ScriptLang.Default));
        }

        [Test]
        public void TestLocalVariableReturned()
        {
            var text = @"{{
func hello1
 $hello = 'hello1'
 ret $hello
end

func hello2
 $hello = 'hello2'
 ret [ $hello ]
end

func hello3
 $hello = 'hello3'
 ret { hello: $hello }
end

func hello4
 ret { hello: 'hello4' }
end
~}}
hello1: {{ hello1 }}
hello2: {{ hello2 }}
hello3: {{ hello3 }}
hello4: {{ hello4 }}";

            var template = Template.Parse(text);
            var result = template.Render().Replace("\r\n", "\n");
            TextAssert.AreEqual(@"hello1: hello1
hello2: [""hello2""]
hello3: {hello: ""hello3""}
hello4: {hello: ""hello4""}".Replace("\r\n", "\n"), result);
        }

        [Test]
        public void TestForEach()
        {
            var template = Template.Parse(@"{{ [1,2,3] | array.each do
ret $0 + 4
end
}}");
            var result = template.Render();
            Assert.AreEqual("[5, 6, 7]", result);
        }

        [Test]
        public void TestRecursiveLocal()
        {
            var template = Template.Parse("{{ x = {}; with x; func $tester; if $0 == 0; ret; end; $0; $0 - 1 | $tester; end; export = @$tester; end; x.export 5; }}");
            var result = template.Render();
            Assert.AreEqual("54321", result);
        }

        [Test]
        public void TestReflectionArguments()
        {
            var context = new TemplateContext();

            // Allocating a zero length object[] should return the same instance
            {
                var arg0_0 = context.GetOrCreateReflectionArguments(0);
                var arg0_1 = context.GetOrCreateReflectionArguments(0);
                Assert.AreSame(arg0_0, arg0_1);
                context.ReleaseReflectionArguments(arg0_0);
                context.ReleaseReflectionArguments(arg0_1);

                arg0_0 = context.GetOrCreateReflectionArguments(0);
                Assert.AreSame(arg0_0, arg0_1);
            }

            // Allocating a non-zero length object[] should return the != instance
            const int maxArgument = ScriptFunctionCall.MaximumParameterCount;
            {
                for (int length = 1; length <= maxArgument; length++)
                {
                    var arg0_0 = context.GetOrCreateReflectionArguments(length);
                    AssertAllNulls(arg0_0);
                    var arg0_1 = context.GetOrCreateReflectionArguments(length);
                    AssertAllNulls(arg0_1);

                    Assert.AreNotSame(arg0_0, arg0_1);

                    Array.Fill(arg0_0, (object)1);
                    Array.Fill(arg0_1, (object)1);

                    context.ReleaseReflectionArguments(arg0_0);
                    context.ReleaseReflectionArguments(arg0_1);

                    var arg1_0 = context.GetOrCreateReflectionArguments(length);
                    AssertAllNulls(arg1_0);
                    var arg1_1 = context.GetOrCreateReflectionArguments(length);
                    AssertAllNulls(arg1_1);

                    Assert.AreNotSame(arg1_0, arg1_1);

                    Assert.AreSame(arg0_0, arg1_1);
                    Assert.AreSame(arg0_1, arg1_0);

                    context.ReleaseReflectionArguments(arg1_0);
                    context.ReleaseReflectionArguments(arg1_1);
                }
            }

            {
                var arg0_0 = context.GetOrCreateReflectionArguments(maxArgument + 1);
                AssertAllNulls(arg0_0);
                Array.Fill(arg0_0, (object)1);
                context.ReleaseReflectionArguments(arg0_0);

                var arg0_1 = context.GetOrCreateReflectionArguments(maxArgument + 1);
                AssertAllNulls(arg0_1);
                Assert.AreNotSame(arg0_0, arg0_1);

                context.ReleaseReflectionArguments(arg0_1);
            }
        }

        private static void AssertAllNulls(object?[] array)
        {
            for (int i = 0; i < array.Length; i++)
            {
                Assert.Null(array[i], $"Array element {i} is not null. {array[i]}");
            }
        }

        public static class MyPipeFunctions
        {
            public static string A(TemplateContext context, object input, string? currencyCode = null)
            {
                return input.ToString() + "A";
            }
            public static string B(object input)
            {
                return input.ToString() + "B";
            }
            public static string T(TemplateContext context, object input, params object[] variables)
            {
                return input + (variables.Length > 0 ? string.Join(",", variables.Select(s => s.ToString()).ToArray()) : string.Empty);
            }
        }

        public static class ImportedPipeOrderFunctions
        {
            public static string Format(DateTime input, string formatString)
            {
                return input.ToString(formatString, CultureInfo.InvariantCulture);
            }
        }

        [Test]
        public void TestFunctionArrayEachAndFunctionCall()
        {
            var template = Template.Parse(@"{{
func f; ret $0 + 1; end
[1, 2, 3] | array.each @f
}} EOL");

            var result = template.Render();

            TextAssert.AreEqual("[2, 3, 4] EOL", result);
        }

        [Test]

        public void TestLoopVariable()
        {
            var template = Template.Parse(@"
{{- for x in [1,2,3,4,5]
y = x
end -}}
x and y = {{ x }} and {{ y }}
{{~ for y in [6,7,8,9,0]
z = y
end ~}}
y and z = {{ y }} and {{ z -}}
");
            var expected = @"x and y =  and 5
y and z = 5 and 0";

            var tc = new TemplateContext();
            var result = template.Render(tc);
            TextAssert.AreEqual(expected, result);
        }


        [Test]
        public void ReturnInTemplate()
        {

            var template = Template.Parse(@"{{ if x }}return{{ ret; end }}not return");

            var tc = new TemplateContext();
            GetCurrentGlobal(tc).SetValue("x", true, false);
            var result = template.Render(tc);
            Assert.AreEqual("return", result);
            GetCurrentGlobal(tc).SetValue("x", false, false);
            result = template.Render(tc);
            Assert.AreEqual("not return", result);
        }


        [Test]
        public void TestFunctionCallWithNoReturn()
        {
            {
                var template = Template.Parse(@"
{{-
func g(x); x ; end;
1 + g(2)
-}}
");
                var tc = new TemplateContext() { ErrorForStatementFunctionAsExpression = true };
                Assert.Throws<ScriptRuntimeException>(() => template.Render(tc));
            }
            {
                var template = Template.Parse(@"
{{-
g(x) = x * 5;
1 + g(2)
-}}
");
                var tc = new TemplateContext() { ErrorForStatementFunctionAsExpression = true };
                var result = template.Render(tc);
                Assert.AreEqual("11", result);
            }
            {
                var template = Template.Parse(@"
{{-
func g(x); if x < 0; ret x + 1; else; ret x + 2; end; end;
1 + g(2) + g(-1)
-}}
");
                var tc = new TemplateContext() { ErrorForStatementFunctionAsExpression = true };
                var result = template.Render(tc);
                Assert.AreEqual("5", result);
            }
        }

        [Test]
        public void TestExplicitFunctionCall()
        {
            {
                var template = Template.Parse(@"
{{-
g(x,y,z) = x + y * 2 + z * 10
1 + g(1,2,3) }} {{ g(5,6,7) * g(1,2,3) + 1
}}");
                var tc = new TemplateContext() { ErrorForStatementFunctionAsExpression = true };
                var result = template.Render(tc);
                Assert.AreEqual($"{1 + g(1, 2, 3)} {g(5, 6, 7) * g(1, 2, 3) + 1}", result);
            }

            int g(int x, int y, int z) => x + y * 2 + z * 10;
        }


        [Test]
        public void TestStackOverflow()
        {
            {
                var template = Template.Parse(@"
{{-
f(x) = f(x - 1)
f(1)
-}}
");
                var tc = new TemplateContext();
                Assert.Throws<ScriptRuntimeException>(() => template.Render(tc));
            }
        }

        [Test]
        public void TestFunctionWithTemplateContextAndObjectParams()
        {
            {
                var parsedTemplate = Template.ParseLiquid("{{ 'yoyo' | t }}");
                Assert.False(parsedTemplate.HasErrors);

                var scriptObject = new ScriptObject();
                scriptObject.Import(typeof(MyPipeFunctions));
                var context = new TemplateContext();
                context.PushGlobal(scriptObject);

                var result = parsedTemplate.Render(context);
                TextAssert.AreEqual("yoyo", result);
            }
            {
                var parsedTemplate = Template.ParseLiquid("{{ 'yoyo' | t 1 2 3}}");
                Assert.False(parsedTemplate.HasErrors);

                var scriptObject = new ScriptObject();
                scriptObject.Import(typeof(MyPipeFunctions));
                var context = new TemplateContext();
                context.PushGlobal(scriptObject);

                var result = parsedTemplate.Render(context);
                TextAssert.AreEqual("yoyo1,2,3", result);
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void TestLiquidNewlineToBr(bool liquidFunctionsToScriban)
        {
            var parserOptions = new ParserOptions { LiquidFunctionsToScriban = liquidFunctionsToScriban };
            var template = Template.ParseLiquid("{{ text | newline_to_br }}|{{ '' | newline_to_br }}|{{ text | escape | newline_to_br }}", parserOptions: parserOptions);
            Assert.False(template.HasErrors, template.Messages.ToString());

            var result = template.Render(new { text = "<a>\nb\r\nc\rd" });

            Assert.AreEqual("<a><br />\nb<br />\nc\rd||&lt;a&gt;<br />\nb<br />\nc\rd", result);
        }

        [Test]
        public void TestLiquidNewlineToBrAssignmentAndImport()
        {
            var assignment = Template.ParseLiquid("{% assign newline_to_br = 'x' %}{{ newline_to_br }}");
            Assert.AreEqual("x", assignment.Render(new LiquidTemplateContext()));

            var context = new LiquidTemplateContext();
            context.BuiltinObject.Import("newline_to_br", new Func<string, string>(text => $"custom {text}"));
            Assert.AreEqual("custom a", Template.ParseLiquid("{{ 'a' | newline_to_br }}").Render(context));
        }

        [Test]
        public void TestLiquidNewlineToBrLimitAndNativeBehavior()
        {
            var context = new LiquidTemplateContext { LimitToString = 7 };
            var filter = Template.ParseLiquid("{{ '\r\n' | newline_to_br }}");
            Assert.AreEqual("<br />\n", filter.Evaluate(context));
            context.LimitToString = 6;
            Assert.Throws<ScriptRuntimeException>(() => filter.Evaluate(context));
            Assert.AreEqual("<br />\r\n<br />\r", Template.Parse("{{ '\\r\\n\\r' | html.newline_to_br }}").Render());
        }

        [Test]
        public void TestLiquidNewlineToBrCanBeOverridden()
        {
            var template = Template.ParseLiquid("{{ 'a' | newline_to_br }}");
            var scriptObject = new ScriptObject();
            scriptObject.Import("newline_to_br", new Func<string, string>(text => $"custom {text}"));

            // A filter registered by the application still wins over the built-in one
            var context = new LiquidTemplateContext();
            context.PushGlobal(scriptObject);
            Assert.AreEqual("custom a", template.Render(context));
        }

        [Test]
        public void TestImportedFunctionPipeValueUsesFirstArgument()
        {
            var template = Template.Parse(@"{{ date | format ""dd.MM"" }}");
            Assert.False(template.HasErrors);

            var context = new TemplateContext();
            var scriptObject = new ScriptObject();
            scriptObject.Import(typeof(ImportedPipeOrderFunctions));
            context.PushGlobal(scriptObject);
            context.PushGlobal(new ScriptObject
            {
                ["date"] = new DateTime(2024, 2, 3),
            });

            var result = template.Render(context);

            Assert.AreEqual("03.02", result);
        }

        [Test]
        public void TestInvalidConvertToInt()
        {
            var template = Template.ParseLiquid("{{html>0}}");
            var ex = Assert.Catch<ScriptRuntimeException>(() => template.Render(new { x = 0 })) ?? throw new AssertionException("Expected a ScriptRuntimeException.");
            Assert.AreEqual("<input>(1,7) : error : Unable to convert type `object` to int", ex.Message);
        }

        [Test]
        public void TestPipeAndFunction()
        {
            var template = Template.Parse(@"
{{- func format_number
    ret $0 | math.format '0.00' | string.replace '.' ''
end -}}
{{ 123 | format_number -}}
");
            var result = template.Render();
            TextAssert.AreEqual("12300", result);
        }

        [Test]
        public void TestParametricFunctionCanMutateGlobalVariableScope()
        {
            var template = Template.Parse(@"
{{-
my_global_var = 1

func mutate_global(x)
    my_global_var += 1
end

mutate_global 0
my_global_var
-}}
");

            var result = template.Render();
            TextAssert.AreEqual("2", result);
        }

        [Test]
        public void TestParametricFunctionVariablesDoNotLeakToGlobalScope()
        {
            var template = Template.Parse(@"
{{-
func set_function_variable(x)
    function_variable = x
end

set_function_variable 42
function_variable
-}}
");

            var result = template.Render();
            TextAssert.AreEqual(string.Empty, result);
        }

        [Test]
        public void TestParametricFunctionDoesNotExposeCallerFunctionScope()
        {
            var template = Template.Parse(@"
{{-
func read_x(y)
    ret x
end

func caller(x)
    ret read_x 0
end

caller 42
-}}
");

            var result = template.Render();
            TextAssert.AreEqual(string.Empty, result);
        }

        [Test]
        public void TestParameterlessFunctionDoesNotExposeCallerFunctionScope()
        {
            var template = Template.Parse(@"
{{-
func read_x
    ret x
end

func caller(x)
    ret read_x
end

caller 42
-}}
");

            var result = template.Render();
            TextAssert.AreEqual(string.Empty, result);
        }

        [Test]
        public void TestWithStatementWritesToCurrentGlobalScope()
        {
            var template = Template.Parse(@"
{{-
my_global_var = 1
target = {}

with target
    my_global_var = 2
end

my_global_var; '|'; target.my_global_var
-}}
");

            var result = template.Render();
            TextAssert.AreEqual("1|2", result);
        }

        [Test]
        public void TestParametricFunctionWritesToWithScope()
        {
            var template = Template.Parse(@"
{{-
my_global_var = 1
target = {}

with target
    func mutate_global(x)
        my_global_var += 1
    end

    mutate_global 0
end

my_global_var; '|'; target.my_global_var
-}}
");

            var result = template.Render();
            TextAssert.AreEqual("1|2", result);
        }


        [Test]
        public void TestPipeAndFunctionAndLoop()
        {
            var template = Template.Parse(@"
{{- func format_number
    ret $0 | math.format '0.00' | string.replace '.' ''
end -}}
{{
for $i in 1..3
    temp_variable = $i | format_number
end
-}}
{{ temp_variable -}}
");
            var result = template.Render();
            TextAssert.AreEqual("300", result);
        }

        [Test]
        public void InvalidPipe()
        {
            var parsedTemplate = Template.ParseLiquid("{{ 22.00 | a | b | string.upcase }}");
            Assert.False(parsedTemplate.HasErrors);

            var scriptObject = new ScriptObject();
            scriptObject.Import(typeof(MyPipeFunctions));
            var context = new TemplateContext();
            context.PushGlobal(scriptObject);

            var result = parsedTemplate.Render(context);
            TextAssert.AreEqual("22AB", result);
        }

        [Test]
        public async Task TestAsyncAwait()
        {
            var text = @"{{ wait_and_see }}";
            // Tax1: {{ 1 | match_tax }}
            var template = Template.Parse(text);
            var context = new TemplateContext();
            const int MinDelay = 100;
            GetCurrentGlobal(context).Import("wait_and_see", new Func<Task<string>>(async () =>
            {
                await Task.Delay(MinDelay + 10);
                return "yes";
            }));
            var clock = Stopwatch.StartNew();
            var result = await template.RenderAsync(context);
            clock.Stop();
            Console.WriteLine(clock.ElapsedMilliseconds);

            Assert.GreaterOrEqual(clock.ElapsedMilliseconds, MinDelay);

            Assert.AreEqual("yes", result);
        }

        [Test]
        public void CheckReturnInsideLoop()
        {
            var text = @"
{{-
func match_tax
    taxes = [5,6,7,8,9]
    for s in taxes
        if s == $0
            ret true
        end
    end
    ret false
end
-}}
Tax: {{ 7 | match_tax }}";
            // Tax1: {{ 1 | match_tax }}
            var template = Template.Parse(text);
            var context = new TemplateContext();
            var result = template.Render(context);

            //Task<string> x = Task.FromResult("yo");

            Assert.AreEqual("Tax: true", result);
        }

        [Test]
        public void TestOperatorPrecedenceNegate()
        {
            var template = Template.Parse("{{ if -5.32 < 0 }}yo{{ end }}");
            Assert.False(template.HasErrors);
            var text = template.Render();
            Assert.AreEqual("yo", text);
        }


        [Test]
        public void TestNullDateTime()
        {
            var template = Template.Parse("{{ null | date.to_string '%g' }}");
            var context = new TemplateContext();
            var result = template.Render(context);

            Assert.AreEqual(string.Empty, result);
        }

        [Test]
        public void TestDecimal()
        {
            var template = Template.Parse("{{ if value > 0 }}yes{{end}}");
            decimal x = 5;
            var result = template.Render(new { value = x });
            Assert.AreEqual("yes", result);
        }

        [Test]
        public void TestGuidDifferent()
        {
            var template = Template.Parse("{{ if guid1 != guid2 }}OK{{end}}");
            var result = template.Render(new { guid1 = Guid.NewGuid(), guid2 = Guid.NewGuid() });

            Assert.AreEqual("OK", result);
        }

        [Test]
        public void TestCulture()
        {
            var number = 11232.123;
            var customCulture = new CultureInfo(CultureInfo.CurrentCulture.Name)
            {
                NumberFormat =
                {
                    NumberDecimalSeparator = ",",
                    NumberGroupSeparator = "."
                }
            };

            var numberAsStr = number.ToString(customCulture);

            var template = Template.Parse("{{ 11232.123 }}");
            var context = new TemplateContext();
            context.PushCulture(customCulture);
            var result = template.Render(context);
            context.PopCulture();

            Assert.AreEqual(numberAsStr, result);
        }


        [Test]
        public void TestEvaluateScriptOnly()
        {
            {
                var lexerOptions = new LexerOptions() { Mode = ScriptMode.ScriptOnly };
                var template = Template.Parse("y = x + 1; y;", lexerOptions: lexerOptions);
                var result = template.Evaluate(new { x = 10 });
                Assert.AreEqual(11, result);
            }
            {
                var result = Template.Evaluate("y = x + 1; y;", new { x = 10 });
                Assert.AreEqual(11, result);
            }
        }

        [Test]
        public void TestEvaluateDefault()
        {
            {
                var template = Template.Parse("{{y = x + 1; y;}} yoyo");
                var result = template.Evaluate(new { x = 10 });
                Assert.AreEqual(" yoyo", result);
            }
            {
                var template = Template.Parse("{{y = x + 1; y;}} yoyo {{y}}");
                var result = template.Evaluate(new { x = 10 });
                Assert.AreEqual(11, result);
            }
        }

        [Test]
        public void TestReadOnly()
        {
            var template = Template.Parse("Test {{ a.b.c = 1 }}");

            var a = new ScriptObject()
            {
                {"b", new ScriptObject() {IsReadOnly = true}}
            };

            var context = new TemplateContext();
            context.PushGlobal(new ScriptObject()
            {
                {"a", a}
            });
            var exception = AssertThrows<ScriptRuntimeException>(() => context.Evaluate(GetPage(template)));
            var result = exception.ToString();
            Assert.True(result.Contains("The object is readonly"), $"The exception string `{result}` does not contain \"The object is readonly\"");
        }

        [TestCase("{{ items[0] = 2 }}")]
        [TestCase("{{ items[2] = 2 }}")]
        public void TestReadOnlyScriptArrayRejectsIndexAssignment(string script)
        {
            var items = new ScriptArray { 1 };
            items.IsReadOnly = true;
            var context = new TemplateContext();
            context.PushGlobal(new ScriptObject { ["items"] = items });

            var exception = AssertThrows<ScriptRuntimeException>(() => Template.Parse(script).Render(context));
            StringAssert.Contains("The object is readonly", exception.Message);
            Assert.That(items.ToArray(), Is.EqualTo(new object[] { 1 }));
        }

        [Test]
        public void TestReadOnlyScriptArrayRejectsListMutations()
        {
            IList items = new ScriptArray<int> { 1 };
            ((IScriptObject)items).IsReadOnly = true;

            Assert.Throws<InvalidOperationException>(() => items[0] = 2);
            Assert.Throws<InvalidOperationException>(() => items.Add(2));
            Assert.Throws<InvalidOperationException>(() => items.Insert(0, 2));
            Assert.Throws<InvalidOperationException>(() => items.Remove(1));
            Assert.That(items, Is.EqualTo(new[] { 1 }));
        }

        [Test]
        public void TestReadOnlyScriptObjectRejectsRemovalAndImports()
        {
            var target = new ScriptObject { ["original"] = 1, IsReadOnly = true };
            Assert.Throws<InvalidOperationException>(() => ((IDictionary)target).Remove("original"));
            Assert.Throws<InvalidOperationException>(() => target.Import(new ScriptObject { ["added"] = 2 }));
            Assert.Throws<InvalidOperationException>(() => target.Import(new { Added = 2 }));
            Assert.That(target.Count, Is.EqualTo(1));
            Assert.That(target["original"], Is.EqualTo(1));
        }

        [Test]
        public void TestDynamicVariable()
        {
            var context = new TemplateContext
            {
                TryGetVariable = (TemplateContext templateContext, SourceSpan span, ScriptVariable variable, out object? value) =>
                {
                    value = null;
                    if (variable.Name == "myvar")
                    {
                        value = "yes";
                        return true;
                    }
                    return false;
                }
            };

            {
                var template = Template.Parse("Test with a dynamic {{ myvar }}");
                context.Evaluate(GetPage(template));
                var result = context.Output.ToString();

                TextAssert.AreEqual("Test with a dynamic yes", result);
            }

            {
                // Test StrictVariables
                var template = Template.Parse("Test with a dynamic {{ myvar2 }}");
                context.StrictVariables = true;
                var exception = AssertThrows<ScriptRuntimeException>(() => context.Evaluate(GetPage(template)));
                var result = exception.ToString();
                var check = "The variable or function `myvar2` was not found";
                Assert.True(result.Contains(check), $"The exception string `{result}` does not contain the expected value");
            }
        }

        [Test]
        public void TestDynamicMember()
        {
            var template = Template.Parse("Test with a dynamic {{ a.myvar }}");

            var globalObject = new ScriptObject();
            globalObject.SetValue("a", new ScriptObject(), true);

            var context = new TemplateContext
            {
                TryGetMember = (TemplateContext localContext, SourceSpan span, object target, string member, out object? value) =>
                {
                    value = null;
                    if (member == "myvar")
                    {
                        value = "yes";
                        return true;
                    }
                    return false;
                }
            };

            context.PushGlobal(globalObject);
            context.Evaluate(GetPage(template));
            var result = context.Output.ToString();

            TextAssert.AreEqual("Test with a dynamic yes", result);
        }

        [Test]
        public void TestJson()
        {
            // issue: https://github.com/lunet-io/scriban/issues/11
            // fixed: https://github.com/lunet-io/scriban/issues/15

            DataTable dataTable = new DataTable();
            dataTable.Columns.Add("Column1");
            dataTable.Columns.Add("Column2");

            DataRow dataRow = dataTable.NewRow();
            dataRow["Column1"] = "Hello";
            dataRow["Column2"] = "World";
            dataTable.Rows.Add(dataRow);

            dataRow = dataTable.NewRow();
            dataRow["Column1"] = "Bonjour";
            dataRow["Column2"] = "le monde";
            dataTable.Rows.Add(dataRow);

            string json = JsonConvert.SerializeObject(dataTable);
            Console.WriteLine("Json: " + json);

            var parsed = JsonConvert.DeserializeObject(json);
            Console.WriteLine("Parsed: " + parsed);

            string myTemplate = @"
[
  { {{~ for tbr in tb }}
    ""N"": {{tbr.Column1}},
    ""M"": {{tbr.Column2}}
    {{~ end ~}}
  },
]
{{tb}}
";

            // Parse the template
            var template = Template.Parse(myTemplate);

            // Render
            var context = new TemplateContext { MemberRenamer = member => member.Name };
            var scriptObject = new ScriptObject();
            scriptObject.Import(new { tb = parsed });
            context.PushGlobal(scriptObject);
            var result = template.Render(context);
            context.PopGlobal();

            var expected =
                @"
[
  {
    ""N"": Hello,
    ""M"": World

    ""N"": Bonjour,
    ""M"": le monde
  },
]
[[[Hello], [World]], [[Bonjour], [le monde]]]
";

            TextAssert.AreEqual(expected, result);
        }

        [Test]
        public void TestScriptObjectImport()
        {
            {
                var obj = new ScriptObject();
                obj.Import(typeof(MyStaticObject));

                Assert.That(obj, Does.ContainKey("static_field_a"));
                Assert.AreEqual("ValueStaticFieldA", obj["static_field_a"]);
                Assert.True(obj.ContainsKey("static_field_b"));
                Assert.AreEqual("ValueStaticFieldB", obj["static_field_b"]);
                Assert.True(obj.ContainsKey("static_property_a"));
                Assert.AreEqual("ValueStaticPropertyA", obj["static_property_a"]);
                Assert.True(obj.ContainsKey("static_property_b"));
                Assert.AreEqual("ValueStaticPropertyB", obj["static_property_b"]);
                Assert.True(obj.ContainsKey("static_yoyo"));
                Assert.False(obj.ContainsKey("invalid"));
            }

            // Check new overrides
            {
                var obj = new ScriptObject();
                obj.Import(typeof(MyStaticObject2));

                Assert.True(obj.ContainsKey("static_yoyo"));
                var function = (IScriptCustomFunction)(obj["static_yoyo"] ?? throw new AssertionException("Expected static_yoyo function."));
                var context = new TemplateContext();
                var result = function.Invoke(context, new ScriptFunctionCall(), new ScriptArray() { "a" }, null);
                Assert.AreEqual("yoyo2 a", result);
            }

            // Test MemberFilterDelegate
            {
                var obj = new ScriptObject();
                obj.Import(typeof(MyStaticObject), filter: member => member.Name.Contains("Property"));

                Assert.That(obj, Does.Not.ContainKey("static_field_a"));
                Assert.That(obj, Does.Not.ContainKey("static_field_b"));
                Assert.That(obj, Does.ContainKey("static_property_a"));
                Assert.AreEqual("ValueStaticPropertyA", obj["static_property_a"]);
                Assert.That(obj, Does.ContainKey("static_property_b"));
                Assert.AreEqual("ValueStaticPropertyB", obj["static_property_b"]);
                Assert.That(obj, Does.Not.ContainKey("static_yoyo"));
                Assert.That(obj, Does.Not.ContainKey("invalid"));
            }

            // Test MemberRenamerDelegate
            {
                var obj = new ScriptObject();
                obj.Import(typeof(MyStaticObject), renamer: member => member.Name);

                Assert.That(obj, Does.ContainKey(nameof(MyStaticObject.StaticFieldA)));
                Assert.That(obj, Does.ContainKey(nameof(MyStaticObject.StaticFieldB)));
                Assert.That(obj, Does.ContainKey(nameof(MyStaticObject.StaticPropertyA)));
                Assert.AreEqual("ValueStaticPropertyA", obj[nameof(MyStaticObject.StaticPropertyA)]);
                Assert.That(obj, Does.ContainKey(nameof(MyStaticObject.StaticPropertyB)));
                Assert.AreEqual("ValueStaticPropertyB", obj[nameof(MyStaticObject.StaticPropertyB)]);
                Assert.That(obj, Does.ContainKey(nameof(MyStaticObject.StaticYoyo)));
                Assert.That(obj, Does.Not.ContainKey(nameof(MyStaticObject.Invalid)));
            }

            {
                var obj = new ScriptObject();
                obj.Import(new MyObject2(), renamer: member => member.Name);

                Assert.AreEqual(9, obj.Count);
                Assert.That(obj, Does.ContainKey(nameof(MyStaticObject.StaticFieldA)));
                Assert.That(obj, Does.ContainKey(nameof(MyObject.PropertyA)));
                Assert.That(obj, Does.ContainKey(nameof(MyObject2.PropertyC)));
            }
        }

        [Test]
        public void TestContextlessScriptObjectAccessDoesNotCreateContext()
        {
            var scriptObject = new ContextTrackingScriptObject();
            scriptObject.SetValue("value", 1, false);

            Assert.That(scriptObject["value"], Is.EqualTo(1));
            Assert.That(scriptObject.LastContext, Is.Null);

            scriptObject["value"] = 2;
            Assert.That(scriptObject.LastContext, Is.Null);

            var dictionary = (IDictionary<string, object?>)scriptObject;
            Assert.That(dictionary.TryGetValue("value", out var value), Is.True);
            Assert.That(value, Is.EqualTo(2));
            Assert.That(scriptObject.LastContext, Is.Null);
        }

        [Test]
        public void TestContextlessCustomScriptObjectAccessUsesNullContext()
        {
            IScriptObject scriptObject = new ContextTrackingScriptObject();

            scriptObject.SetValue("value", 1, false);
            Assert.That(((ContextTrackingScriptObject)scriptObject).LastSetContext, Is.Null);

            Assert.That(scriptObject.TryGetValue("value", out var value), Is.True);
            Assert.That(value, Is.EqualTo(1));
            Assert.That(((ContextTrackingScriptObject)scriptObject).LastGetContext, Is.Null);
        }

        [Test]
        public void TestContextlessCustomScriptObjectImportUsesNullContext()
        {
            var scriptObject = new ContextlessScriptObject();
            scriptObject.Import(new ContextlessImportModel());
            scriptObject.Import(typeof(ContextlessImportModel));
            scriptObject.Import("function", new Func<string>(() => "delegate"));

            Assert.That(scriptObject.TryGetValue("field", out var value), Is.True);
            Assert.That(value, Is.EqualTo("field value"));
            Assert.That(scriptObject.TryGetValue("property", out value), Is.True);
            Assert.That(value, Is.EqualTo("property value"));
            Assert.That(scriptObject.TryGetValue("method", out value), Is.True);
            Assert.That(value, Is.InstanceOf<IScriptCustomFunction>());
            Assert.That(scriptObject.TryGetValue("function", out value), Is.True);
            Assert.That(value, Is.InstanceOf<IScriptCustomFunction>());
        }

        [Test]
        public void TestCustomGlobalVariableUsesGlobalScope()
        {
            var context = new TemplateContext { StrictVariables = true };
            var variable = new CustomGlobalVariable("value");
            context.SetValue(variable, "expected");
            context.PushGlobal(new ScriptObject());

            Assert.That(context.GetValue(variable), Is.EqualTo("expected"));
            Assert.That(context.GetValue(new ScriptVariableGlobal("value")), Is.EqualTo("expected"));

            context.TryGetVariable = (TemplateContext ctx, SourceSpan span, ScriptVariable requested, out object? value) =>
            {
                Assert.That(requested, Is.SameAs(variable));
                value = "fallback";
                return true;
            };
            context.PopGlobal();
            context.DeleteValue(variable);
            Assert.That(context.GetValue(variable), Is.EqualTo("fallback"));
        }

        [Test]
        public void TestInterfaceHelpersDoNotAllocateContexts()
        {
            foreach (IScriptObject scriptObject in new IScriptObject[] { new ScriptObject(), new ScriptArray(), new ScriptArray<int>(), new ContextTrackingScriptObject(), new ContextlessScriptObject() })
            {
                const string expected = "expected";
                scriptObject.SetValue("value", expected, false);
                // Warm up before measuring; use a reference value to avoid boxing in the loop.
                for (int i = 0; i < 100; i++)
                {
                    scriptObject.SetValue("value", expected, false);
                    scriptObject.TryGetValue("value", out _);
                }

                var before = GC.GetAllocatedBytesForCurrentThread();
                for (int i = 0; i < 100; i++)
                {
                    scriptObject.SetValue("value", expected, false);
                    scriptObject.TryGetValue("value", out _);
                }
                var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

                Assert.That(allocated, Is.Zero, scriptObject.GetType().Name);
                Assert.That(scriptObject.TryGetValue("value", out var value), Is.True);
                Assert.That(value, Is.EqualTo(expected));
                scriptObject.SetValue("value", expected, true);
                scriptObject.SetValue("value", "ignored", false);
                Assert.That(scriptObject.TryGetValue("value", out value), Is.True);
                Assert.That(value, Is.EqualTo(expected));
                Assert.That(scriptObject.TryGetValue("missing", out _), Is.False);
            }
        }

        [TestCase("{{ obj.value = 'updated'; obj.value }}")]
        [TestCase("{{ obj['value'] = 'updated'; obj['value'] }}")]
        public void TestScriptObjectEvaluationUsesActiveContext(string text)
        {
            var scriptObject = new ContextTrackingScriptObject();
            var context = new TemplateContext();
            context.PushGlobal(new ScriptObject { ["obj"] = scriptObject });

            Assert.That(Template.Parse(text).Render(context), Is.EqualTo("updated"));
            Assert.That(scriptObject.LastGetContext, Is.SameAs(context));
            Assert.That(scriptObject.LastContext, Is.SameAs(context));
            Assert.That(scriptObject.LastSetContext, Is.SameAs(context));
        }

        [Test]
        public void TestScriptObjectImportDelegateOptionalParameter()
        {
            var obj = new ScriptObject();
            OptionalTextDelegate formatter = text => text.ToUpperInvariant();
            obj.Import("formatter", formatter);

            var function = (IScriptCustomFunction)(obj["formatter"] ?? throw new AssertionException("Expected formatter function."));
            Assert.AreEqual(0, function.RequiredParameterCount);
            Assert.AreEqual(1, function.ParameterCount);

            var parameterInfo = function.GetParameterInfo(0);
            Assert.That(parameterInfo.HasDefaultValue, Is.True);
            Assert.AreEqual("default", parameterInfo.DefaultValue);

            var context = new TemplateContext();
            context.PushGlobal(obj);

            var result = Template.Parse("{{ formatter() }}").Render(context);

            Assert.AreEqual("DEFAULT", result);
        }


        [Test]
        public void TestScriptObjectAccessor()
        {
            {
                var context = new TemplateContext();
                var obj = new MyObject();
                var accessor = context.GetMemberAccessor(obj);

                Assert.True(accessor.HasMember(context, new SourceSpan(), obj, "field_a"));
                Assert.True(accessor.HasMember(context, new SourceSpan(), obj, "field_b"));
                Assert.True(accessor.HasMember(context, new SourceSpan(), obj, "property_a"));
                Assert.True(accessor.HasMember(context, new SourceSpan(), obj, "property_b"));

                Assert.False(accessor.HasMember(context, new SourceSpan(), obj, "static_field_a"));
                Assert.False(accessor.HasMember(context, new SourceSpan(), obj, "static_field_b"));
                Assert.False(accessor.HasMember(context, new SourceSpan(), obj, "static_property_a"));
                Assert.False(accessor.HasMember(context, new SourceSpan(), obj, "static_property_b"));
            }

            // Test Filter
            {
                var context = new TemplateContext { MemberFilter = member => member is PropertyInfo };
                var obj = new MyObject();
                var accessor = context.GetMemberAccessor(obj);

                Assert.False(accessor.HasMember(context, new SourceSpan(), obj, "field_a"));
                Assert.False(accessor.HasMember(context, new SourceSpan(), obj, "field_b"));
                Assert.True(accessor.HasMember(context, new SourceSpan(), obj, "property_a"));
                Assert.True(accessor.HasMember(context, new SourceSpan(), obj, "property_b"));

                Assert.False(accessor.HasMember(context, new SourceSpan(), obj, "static_field_a"));
                Assert.False(accessor.HasMember(context, new SourceSpan(), obj, "static_field_b"));
                Assert.False(accessor.HasMember(context, new SourceSpan(), obj, "static_property_a"));
                Assert.False(accessor.HasMember(context, new SourceSpan(), obj, "static_property_b"));
            }


            // Test Renamer
            {
                var context = new TemplateContext { MemberRenamer = member => member.Name };
                var obj = new MyObject();
                var accessor = context.GetMemberAccessor(obj);

                Assert.True(accessor.HasMember(context, new SourceSpan(), obj, nameof(MyObject.FieldA)));
                Assert.True(accessor.HasMember(context, new SourceSpan(), obj, nameof(MyObject.FieldB)));
                Assert.True(accessor.HasMember(context, new SourceSpan(), obj, nameof(MyObject.PropertyA)));
                Assert.True(accessor.HasMember(context, new SourceSpan(), obj, nameof(MyObject.PropertyB)));

                Assert.False(accessor.HasMember(context, new SourceSpan(), obj, nameof(MyStaticObject.StaticFieldA)));
                Assert.False(accessor.HasMember(context, new SourceSpan(), obj, nameof(MyStaticObject.StaticFieldB)));
                Assert.False(accessor.HasMember(context, new SourceSpan(), obj, nameof(MyStaticObject.StaticPropertyA)));
                Assert.False(accessor.HasMember(context, new SourceSpan(), obj, nameof(MyStaticObject.StaticPropertyB)));
            }

            // Test Reset clears cached typed accessors that captured the previous MemberFilter
            {
                var context = new TemplateContext
                {
                    EnableRelaxedMemberAccess = false,
                    MemberFilter = _ => true
                };
                var obj = new MyObject { PropertyA = "allowed", PropertyB = "blocked" };
                var template = Template.Parse("{{ model.property_b }}");
                var accessor = context.GetMemberAccessor(obj);
                var globals = new ScriptObject();
                globals["model"] = obj;
                context.PushGlobal(globals);

                Assert.True(accessor.HasMember(context, new SourceSpan(), obj, "property_b"));
                Assert.AreEqual("blocked", template.Render(context));

                context.Reset();
                context.MemberFilter = member => member.Name == nameof(MyObject.PropertyA);

                accessor = context.GetMemberAccessor(obj);
                Assert.False(accessor.HasMember(context, new SourceSpan(), obj, "property_b"));

                globals = new ScriptObject();
                globals["model"] = obj;
                context.PushGlobal(globals);

                var exception = Assert.Throws<ScriptRuntimeException>(() => template.Render(context));
                StringAssert.Contains("Cannot get member", exception!.Message);
            }
        }

        [Test]
        public void TestTypedObjectAccessorSetterVisibility()
        {
            var obj = new ObjectWithRestrictedSetters { InitOnlyValue = "init" };

            RenderWithObject("{{ obj.public_value = 'changed' }}", obj);
            Assert.AreEqual("changed", obj.PublicValue);

            RenderWithObject("{{ obj.public_field = 'changed' }}", obj);
            Assert.AreEqual("changed", obj.PublicField);

            AssertReadonly("{{ obj.private_set_value = 'changed' }}");
            Assert.AreEqual("private", obj.PrivateSetValue);

            AssertReadonly("{{ obj.internal_set_value = 'changed' }}");
            Assert.AreEqual("internal", obj.InternalSetValue);

            AssertReadonly("{{ obj.init_only_value = 'changed' }}");
            Assert.AreEqual("init", obj.InitOnlyValue);

            AssertReadonly("{{ obj.read_only_field = 'changed' }}");
            Assert.AreEqual("readonly", obj.ReadOnlyField);

            AssertReadonly("{{ obj['key'] = 'changed' }}");
            Assert.AreEqual("indexer", obj["key"]);

            void AssertReadonly(string script)
            {
                var exception = Assert.Throws<ScriptRuntimeException>(() => RenderWithObject(script, obj));
                StringAssert.Contains("readonly", exception!.Message);
            }
        }

        [Test]
        public void TestFunctionValuesDoNotExposeMembers()
        {
            var service = new ServiceWithSecret();
            var apiKey = "closure-secret";
            var globals = new ScriptObject();
            globals.Import("greet", new Func<string, string>(service.Greet));
            globals.Import("sign", new Func<string, string>(s => s + ":" + apiKey.Length));
            globals["obj"] = new ObjectWithDelegate { Callback = service.Greet };

            var context = new TemplateContext();
            context.PushGlobal(globals);

            // Delegate targets (instance method target or lambda closure) must not be reachable
            Assert.AreEqual("0", Render("{{ [@greet] | array.map 'target' | array.size }}"));
            Assert.AreEqual("0", Render("{{ [@sign] | array.map 'target' | array.size }}"));
            Assert.AreEqual("0", Render("{{ [@greet] | array.map 'method' | array.size }}"));

            // Builtins must not expose reflection objects
            Assert.AreEqual("0", Render("{{ [@string.upcase] | array.map 'return_type' | array.size }}"));
            Assert.AreEqual("0", Render("{{ [@string.upcase] | array.map 'method' | array.size }}"));
            Assert.AreEqual("0", Render("{{ [@date.now] | array.map 'return_type' | array.size }}"));

            // Script functions must not expose their AST
            Assert.AreEqual("0", Render("{{ func f; ret 1; end; [@f] | array.map 'body' | array.size }}"));

            // Raw delegates reachable from host objects must not expose their target
            Assert.AreEqual("0", Render("{{ [obj.callback] | array.map 'target' | array.size }}"));
            Assert.Throws<ScriptRuntimeException>(() => Render("{{ obj.callback.target.secret = 'changed' }}"));

            // Script objects that are also functions (e.g. `date`) keep their members
            Assert.AreEqual("true", Render("{{ ([@date] | array.map 'now' | array.size) == 1 }}"));
            Assert.AreEqual("Hello bob", Render("{{ greet 'bob' }}"));
            Assert.AreEqual("a:14", Render("{{ sign 'a' }}"));

            Assert.AreEqual("secret", service.Secret);
            Assert.AreEqual("closure-secret", apiKey);

            string Render(string script) => Template.Parse(script).Render(context);
        }

        private class ServiceWithSecret
        {
            public string Secret { get; set; } = "secret";

            public string Greet(string name) => "Hello " + name;
        }

        private class ObjectWithDelegate
        {
            public Func<string, string>? Callback { get; set; }
        }

        [Test]
        public void TestNullableArgument()
        {
            var template = Template.Parse("{{ tester 'input1' 1 }}");
            var context = new TemplateContext();
            var testerObj = new ScriptObjectWithNullable();
            context.PushGlobal(testerObj);
            var result = template.Render(context);
            TextAssert.AreEqual("input1 Value: 1", result);
        }

        [Test]
        public void TestPropertyInheritance()
        {
            var scriptObject = new ScriptObject
            {
                {"a", new MyObject {PropertyA = "ClassA"}},
                {"b", new MyObject2 {PropertyA = "ClassB", PropertyC = "ClassB-PropC"}}
            };

            var context = new TemplateContext();
            context.PushGlobal(scriptObject);

            var result = Template.Parse("{{a.property_a}}-{{b.property_a}}-{{b.property_c}}").Render(context);
            TextAssert.AreEqual("ClassA-ClassB-ClassB-PropC", result);
        }

        [Test]
        public void TestRenderRuntimeException()
        {
            var template = Template.Parse("Test {{ 'error' | unknown }} behind");
            var context = new TemplateContext();
            context.RenderRuntimeException = TemplateContext.RenderRuntimeExceptionDefault;
            context.Evaluate(GetPage(template));
            var result = context.Output.ToString();
            Assert.True(System.Text.RegularExpressions.Regex.IsMatch(result ?? string.Empty, @"^Test \[.+\] behind$"));
        }

        [Test]
        public void TestRenderRuntimeExceptionWithCustomFormat()
        {
            var template = Template.Parse("Test {{ 'error' | unknown }} behind");
            var context = new TemplateContext();
            context.RenderRuntimeException = ex => string.Format("#Scriban-Exception:{0}#", ex.OriginalMessage);
            context.Evaluate(GetPage(template));
            var result = context.Output.ToString();
            Assert.True(System.Text.RegularExpressions.Regex.IsMatch(result ?? string.Empty, @"^Test #Scriban-Exception:.+# behind$"));
        }

        [Test]
        public void TestWithCharProperty()
        {
            var test = new ClassWithChar()
            {
                Char = 'a'
            };

            var template = Template.Parse("{{ model.char }}");
            var context = new TemplateContext();
            var result = template.Render(new { model = test });
            Assert.AreEqual("a", result);
        }

        private class ClassWithChar
        {
            public char Char { get; set; }
        }

        [Test]
        public void TestRelaxedMemberAccess()
        {
            var scriptObject = new ScriptObject
            {
                {"a", new MyObject {PropertyA = "A"}}
            };

            // Test unrelaxed member access.
            {
                var context = new TemplateContext()
                {
                    EnableRelaxedTargetAccess = false,
                    EnableRelaxedMemberAccess = false,
                };
                context.PushGlobal(scriptObject);

                var result = Template.Parse("{{a.property_a").Render(context);
                Assert.AreEqual("A", result);

                result = Template.Parse("{{null_ref?.property_a").Render(context);
                Assert.AreEqual(string.Empty, result);

                Assert.Catch<ScriptRuntimeException>(() =>
                   Template.Parse("{{a.property_a.null_ref}}").Render(context));

                Assert.Catch<ScriptRuntimeException>(() =>
                   Template.Parse("{{null_ref.null_ref}}").Render(context));
            }

            // Test relaxed member access.
            {
                var context = new TemplateContext
                {
                    EnableRelaxedTargetAccess = true,
                    EnableRelaxedMemberAccess = true
                };
                context.PushGlobal(scriptObject);

                var result = Template.Parse("{{a.property_a").Render(context);
                Assert.AreEqual("A", result);

                result = Template.Parse("{{a.property_a.null_ref}}").Render(context);
                Assert.AreEqual(string.Empty, result);

                result = Template.Parse("{{null_ref.null_ref}}").Render(context);
                Assert.AreEqual(string.Empty, result);
            }
        }

        [Test]
        public void TestRelaxedListIndexerAccess()
        {
            var scriptObject = new ScriptObject
            {
                {"list", new List<string> {"value" } }
            };

            // Test unrelaxed indexer access.
            {
                var context = new TemplateContext()
                {
                    EnableRelaxedMemberAccess = false,
                };
                context.PushGlobal(scriptObject);

                var result = Template.Parse("{{list[0]").Render(context);
                Assert.AreEqual("value", result);

                Assert.Catch<ScriptRuntimeException>(() =>
                   Template.Parse("{{list[0].null_ref.null_ref}}").Render(context));

                Assert.Catch<ScriptRuntimeException>(() =>
                   Template.Parse("{{list[-1].null_ref}}").Render(context));

                Assert.Catch<ScriptRuntimeException>(() =>
                   Template.Parse("{{null_ref[-1].null_ref}}").Render(context));
            }

            // Test relaxed member access.
            {
                var context = new TemplateContext
                {
                    EnableNullIndexer = false,
                    EnableRelaxedTargetAccess = true,
                    EnableRelaxedMemberAccess = true
                };
                context.PushGlobal(scriptObject);

                var result = Template.Parse("{{list[0]").Render(context);
                Assert.AreEqual("value", result);

                result = Template.Parse("{{list[0].null_ref.null_ref}}").Render(context);
                Assert.AreEqual(string.Empty, result);

                result = Template.Parse("{{list[-1].null_ref}}").Render(context);
                Assert.AreEqual(string.Empty, result);

                result = Template.Parse("{{null_ref[-1].null_ref}}").Render(context);
                Assert.AreEqual(string.Empty, result);
            }
        }

        [Test]
        public void TestRelaxedDictionaryIndexerAccess()
        {
            var scriptObject = new ScriptObject
            {
                {"dictionary", new Dictionary<string, string> { { "key", "value" } } }
            };

            // Test unrelaxed indexer access.
            {
                var context = new TemplateContext();
                context.PushGlobal(scriptObject);

                var result = Template.Parse("{{dictionary['key']").Render(context);
                Assert.AreEqual("value", result);

                Assert.Catch<ScriptRuntimeException>(() =>
                   Template.Parse("{{dictionary['key'].null_ref.null_ref}}").Render(context));

                Assert.Catch<ScriptRuntimeException>(() =>
                   Template.Parse("{{dictionary['null_ref'].null_ref}}").Render(context));

                Assert.Catch<ScriptRuntimeException>(() =>
                   Template.Parse("{{null_ref['null_ref'].null_ref}}").Render(context));
            }

            // Test relaxed member access.
            {
                var context = new TemplateContext
                {
                    EnableRelaxedTargetAccess = true,
                    EnableRelaxedMemberAccess = true
                };
                context.PushGlobal(scriptObject);

                var result = Template.Parse("{{dictionary['key']").Render(context);
                Assert.AreEqual("value", result);

                result = Template.Parse("{{dictionary['key'].null_ref.null_ref}}").Render(context);
                Assert.AreEqual(string.Empty, result);

                result = Template.Parse("{{dictionary['null_ref'].null_ref}}").Render(context);
                Assert.AreEqual(string.Empty, result);

                result = Template.Parse("{{null_ref['null_ref'].null_ref}}").Render(context);
                Assert.AreEqual(string.Empty, result);
            }
        }

        [Test]
        public void TestIndexerOnNET()
        {
            var myobject = new MyObject() { FieldA = "yo" };
            var result = Template.Parse("{{obj['field_a']}}").Render(new ScriptObject() { { "obj", myobject } });
            Assert.AreEqual("yo", result);
        }

        [Test]
        public void TestItemIndexerOnNET_String_Getter()
        {
            var expected = "One";
            var key = "alpha";
            var myobject = new ClassWithItemIndexerString
            {
                [key] = expected
            };
            var result = Template.Parse($"{{{{obj['{key}']}}}}").Render(new ScriptObject() { { "obj", myobject } });
            Assert.AreEqual(expected, result);
        }
        [Test]
        public void TestItemIndexerOnNET_String_Setter()
        {
            var expected = "One";
            var key = "alpha";
            var myobject = new ClassWithItemIndexerString
            {
                [key] = "Initial"
            };
            _ = Template.Parse($"{{{{obj['{key}'] = '{expected}'}}}}").Render(new ScriptObject() { { "obj", myobject } });
            Assert.AreEqual(expected, myobject[key]);
        }
        [Test]
        public void TestItemIndexerOnNET_Integer_Getter()
        {
            var expected = "One";
            var key = 5;
            var myobject = new ClassWithItemIndexerInteger()
            {
                [key] = expected
            };
            var result = Template.Parse($"{{{{obj[{key}]}}}}").Render(new ScriptObject() { { "obj", myobject } });
            Assert.AreEqual(expected, result);
        }
        [Test]
        public void TestItemIndexerOnNET_Integer_Setter()
        {
            var expected = "One";
            var key = 5;
            var myobject = new ClassWithItemIndexerInteger
            {
                [key] = "Initial"
            };
            _ = Template.Parse($"{{{{obj[{key}] = '{expected}'}}}}").Render(new ScriptObject() { { "obj", myobject } });
            Assert.AreEqual(expected, myobject[key]);
        }

        [Test]
        public void TestCaseInsensitiveLookupOnScriptObject()
        {
            var obj = new ScriptObject(StringComparer.OrdinalIgnoreCase);
            obj["Name"] = "world";
            var context = new TemplateContext();
            context.PushGlobal(obj);
            var template = Template.Parse("Hello {{ name }}!");
            var result = template.Render(context);
            Assert.AreEqual("Hello world!", result);
        }

        [Test]
        public void TestCaseInsensitiveLookupOnHierarchy()
        {
            var obj = new ScriptObject(StringComparer.OrdinalIgnoreCase);
            obj.Import(new { UPPERCASED = new { lowercased = 42 } }, renamer: mi => mi.Name);

            var context = new TemplateContext(StringComparer.OrdinalIgnoreCase);
            context.PushGlobal(obj);

            var result = Template.Parse("{{UPPERCASED.lowercased}}-{{uppercased.LOWERCASED}}-{{UPPERCASED.LOWERCASED}}-{{uppercased.lowercased}}").Render(context);
            TextAssert.AreEqual("42-42-42-42", result);
        }
        [Test]
        public void NestedLoopsShouldUseCumulativeLoopLimit()
        {
            var context = new TemplateContext
            {
                LoopLimit = 2
            };

            var template = Template.Parse(@"{{
for i in 1..2
  for j in 1..3
    i + j
  end
end
}}");

            var exception = AssertThrows<ScriptRuntimeException>(() => template.Render(context));
            Assert.That(exception.Message, Does.Contain("LoopLimit `2`"));
        }

        [Test]
        public void NestedLoopWorkShouldCountTowardOuterLimit()
        {
            var context = new TemplateContext
            {
                LoopLimit = 3
            };

            var template = Template.Parse(@"{{
for i in 1..4
  for j in 1..2
    i + j
  end
end
}}");

            var exception = AssertThrows<ScriptRuntimeException>(() => template.Render(context));
            Assert.That(exception.Message, Does.Contain("LoopLimit `3`"));
        }

        [Test]
        public void NestedLoopAggregateShouldExceedLimit()
        {
            var context = new TemplateContext
            {
                LoopLimit = 8
            };

            var template = Template.Parse(@"{{
for i in 1..2
  for j in 1..6
    i + j
  end
end
}}");

            var exception = AssertThrows<ScriptRuntimeException>(() => template.Render(context));
            Assert.That(exception.Message, Does.Contain("Exceeding number of iteration limit `8` for loop statement"));
        }

        [Test]
        public void NestedLoopAggregateWithinLimitShouldRender()
        {
            var context = new TemplateContext
            {
                LoopLimit = 14
            };

            var template = Template.Parse(@"{{
for i in 1..2
  for j in 1..6
    i + j
  end
end
}}");

            var result = template.Render(context);
            Assert.That(result, Does.Contain("2")); // Should contain some output
        }

        [Test]
        public void TripleNestedLoopsShouldUseCumulativeLoopLimit()
        {
            var context = new TemplateContext
            {
                LoopLimit = 8
            };

            var template = Template.Parse(@"{{
for i in 1..2
  for j in 1..2
    for k in 1..3
      i + j + k
    end
  end
end
}}");

            var exception = AssertThrows<ScriptRuntimeException>(() => template.Render(context));
            Assert.That(exception.Message, Does.Contain("Exceeding number of iteration limit `8` for loop statement"));
        }

        [Test]
        public void NestedLoopsShouldNotUseIndependentCounters()
        {
            var context = new TemplateContext
            {
                LoopLimit = 3
            };

            var template = Template.Parse(@"{{
for i in 1..2
  for j in 1..5
    i + j
  end
end
}}");

            var exception = AssertThrows<ScriptRuntimeException>(() => template.Render(context));
            Assert.That(exception.Message, Does.Contain("LoopLimit `3`"));
        }

        [Test]
        public void TestObjectToStringEscapesCorrectlyWithLazyEvaluation()
        {
            var context = new TemplateContext();
            var template = Template.Parse("""{{ [["a", "b"]] | array.each @(do; ret $0 | array.join("#"); end) }}""");
            var result = template.Render(context);
            TextAssert.AreEqual("""["a#b"]""", context.ObjectToString(result));
        }

        [Test]
        public void RecursiveLimitShouldThrowAtConfiguredDepth()
        {
            // Recursive function that counts down - should be stopped by RecursiveLimit
            var template = Template.Parse("{{ func f(n); if n > 0; f(n - 1); end; end; f(10) }}");
            var context = new TemplateContext { RecursiveLimit = 5 };

            var exception = Assert.Throws<ScriptRuntimeException>(() => template.Render(context));
            Assert.That(exception!.Message, Does.Contain("recursive"));
        }

        [Test]
        public void WhileLoopShouldRespectLoopLimit()
        {
            var template = Template.Parse("{{ x = 0; while x < 100; x = x + 1; end }}");
            var context = new TemplateContext { LoopLimit = 10 };

            var exception = Assert.Throws<ScriptRuntimeException>(() => template.Render(context));
            Assert.That(exception!.Message, Does.Contain("iteration limit"));
        }

        [Test]
        public void CircularIncludeShouldHitRecursiveLimit()
        {
            // Template that includes itself - caught by RecursiveLimit
            var template = Template.Parse("{{ include 'self' }}");
            var context = new TemplateContext
            {
                RecursiveLimit = 5,
                TemplateLoader = new CircularIncludeLoader()
            };

            var exception = Assert.Throws<ScriptRuntimeException>(() => template.Render(context));
            Assert.That(exception!.Message, Does.Contain("recursive"));
        }

        [Test]
        public void ObjectEvalShouldRespectLoopLimit()
        {
            // Eval creates a template that loops - should inherit the existing LoopLimit
            var template = Template.Parse(@"{{ ""for i in 1..100; i; end"" | object.eval }}");
            var context = new TemplateContext { LoopLimit = 5 };

            var exception = Assert.Throws<ScriptRuntimeException>(() => template.Render(context));
            Assert.That(exception!.Message, Does.Contain("LoopLimit"));
        }

        [Test]
        public void NullConditionalShouldShortCircuitFollowingIndexers()
        {
            var template = Template.Parse("{{ a?.b[0][1] }}");

            var nullResult = template.Render(new { a = (object?)null });
            Assert.AreEqual(string.Empty, nullResult);

            var valueResult = template.Render(new { a = new { b = new[] { new[] { "skip", "ok" } } } });
            Assert.AreEqual("ok", valueResult);
        }

        private class CircularIncludeLoader : ITemplateLoader
        {
            public string? GetPath(TemplateContext context, SourceSpan callerSpan, string templateName)
            {
                return templateName;
            }

            public string? Load(TemplateContext context, SourceSpan callerSpan, string templatePath)
            {
                return "{{ include 'self' }}";
            }

            public ValueTask<string?> LoadAsync(TemplateContext context, SourceSpan callerSpan, string templatePath)
            {
                return ValueTask.FromResult(Load(context, callerSpan, templatePath));
            }
        }

        private class MyObject : MyStaticObject
        {
            public string? FieldA;

#pragma warning disable 649
            public string? FieldB;
#pragma warning restore 649

            public string? PropertyA { get; set; }

            public string? PropertyB { get; set; }

        }

        private class MyObject2 : MyObject
        {
            public string? PropertyC { get; set; }
        }

        private class ObjectWithRestrictedSetters
        {
            public string PublicField = "public";

            public readonly string ReadOnlyField = "readonly";

            public string PublicValue { get; set; } = "public";

            public string PrivateSetValue { get; private set; } = "private";

            public string InternalSetValue { get; internal set; } = "internal";

            public string InitOnlyValue { get; init; } = "init";

            public string this[string key]
            {
                get => "indexer";
                private set { }
            }
        }

        private class MyStaticObject
        {
            static MyStaticObject()
            {
                StaticPropertyA = "ValueStaticPropertyA";
                StaticPropertyB = "ValueStaticPropertyB";
            }

            public static string StaticFieldA = "ValueStaticFieldA";

            public static string StaticFieldB = "ValueStaticFieldB";

            public static string StaticPropertyA { get; set; }

            public static string StaticPropertyB { get; set; }

            public string? Invalid()
            {
                return null;
            }

            public static string StaticYoyo(string text)
            {
                return "yoyo " + text;
            }
        }

        private class MyStaticObject2 : MyStaticObject
        {
            public static new string StaticYoyo(string text)
            {
                return "yoyo2 " + text;
            }
        }

        private sealed class ContextTrackingScriptObject : ScriptObject
        {
            public TemplateContext? LastContext { get; private set; }
            public TemplateContext? LastGetContext { get; private set; }
            public TemplateContext? LastSetContext { get; private set; }

            public override bool TryGetValue(TemplateContext? context, SourceSpan span, string member, out object? value)
            {
                LastContext = context;
                LastGetContext = context;
                return base.TryGetValue(context, span, member, out value);
            }

            public override bool TrySetValue(TemplateContext? context, SourceSpan span, string member, object? value, bool readOnly)
            {
                LastContext = context;
                LastSetContext = context;
                return base.TrySetValue(context, span, member, value, readOnly);
            }
        }

        private sealed class CustomGlobalVariable : ScriptVariable
        {
            public CustomGlobalVariable(string name) : base(name, ScriptVariableScope.Global)
            {
            }
        }

        private sealed class ContextlessScriptObject : IScriptObject
        {
            private readonly ScriptObject _store = new ScriptObject();

            public int Count => _store.Count;
            public bool IsReadOnly { get => _store.IsReadOnly; set => _store.IsReadOnly = value; }
            public IEnumerable<string> GetMembers() => _store.GetMembers();
            public bool Contains(string member) => _store.Contains(member);
            public bool CanWrite(string member) => _store.CanWrite(member);
            public bool Remove(string member) => _store.Remove(member);
            public void SetReadOnly(string member, bool readOnly) => _store.SetReadOnly(member, readOnly);
            public IScriptObject Clone(bool deep) => _store.Clone(deep);

            public bool TryGetValue(TemplateContext? context, SourceSpan span, string member, out object? value)
            {
                if (context is not null) throw new InvalidOperationException("Expected contextless access.");
                return _store.TryGetValue(context, span, member, out value);
            }

            public bool TrySetValue(TemplateContext? context, SourceSpan span, string member, object? value, bool readOnly)
            {
                if (context is not null) throw new InvalidOperationException("Expected contextless access.");
                return _store.TrySetValue(context, span, member, value, readOnly);
            }
        }

        private sealed class ContextlessImportModel
        {
            public string Field = "field value";
            public string Property => "property value";
            public static string Method() => "method value";
        }

        public class ScriptObjectWithNullable : ScriptObject
        {
            public static string Tester(string text, int? value = null)
            {
                return value.HasValue ? text + " Value: " + value.Value : text;
            }
        }

        public class ClassWithItemIndexerString
        {
            private readonly Dictionary<string, string> _dictionary = new Dictionary<string, string>();
            public string this[string key]
            {
                get => _dictionary.GetValueOrDefault(key) ?? string.Empty;
                set
                {
                    if (this._dictionary.ContainsKey(key))
                    {
                        this._dictionary[key] = value;
                    }
                    else
                    {
                        this._dictionary.Add(key, value);
                    }
                }
            }
        }
        public class ClassWithItemIndexerInteger
        {
            private readonly Dictionary<int, string> _dictionary = new Dictionary<int, string>();
            public string this[int key]
            {
                get => _dictionary.GetValueOrDefault(key) ?? string.Empty;
                set
                {
                    if (this._dictionary.ContainsKey(key))
                    {
                        this._dictionary[key] = value;
                    }
                    else
                    {
                        this._dictionary.Add(key, value);
                    }
                }
            }
        }
    }
}
