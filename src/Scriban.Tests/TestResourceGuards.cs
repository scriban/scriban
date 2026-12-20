// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license. See license.txt file in the project root for full license information.

using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using Scriban.Functions;
using Scriban.Parsing;
using Scriban.Runtime;
using Scriban.Syntax;

namespace Scriban.Tests;

[TestFixture]
public class TestResourceGuards
{
    [Test]
    public void ResetClearsCycleStateAndPreservesHostTags()
    {
        var context = new TemplateContext();
        var hostValue = new object();
        context.Tags["host"] = hostValue;
        var template = Template.Parse("{{ array.cycle ['one', 'two', 'three'] }}");

        for (var i = 0; i < 3; i++)
        {
            Assert.AreEqual("one", template.Render(context));
            Assert.AreEqual("two", template.Render(context));
            context.Reset();
            Assert.AreEqual(1, context.Tags.Count);
            Assert.AreSame(hostValue, context.Tags["host"]);
        }
    }

    [Test]
    public void BuiltinStateDoesNotUseHostTags()
    {
        var context = new TemplateContext();
        context.Tags["random"] = "host-owned";
        var template = Template.Parse("{{ array.cycle ['a', 'b'] 'group'; math.random 1 2 }}");

        Assert.AreEqual("a1", template.Render(context));
        context.Reset();
        Assert.AreEqual("a1", template.Render(context));
        Assert.AreEqual(1, context.Tags.Count);
        Assert.AreEqual("host-owned", context.Tags["random"]);
    }

    [TestCase("[1,2,3]")]
    [TestCase("{\"a\":1,\"b\":2,\"c\":3}")]
    [TestCase("[[1],[2]]")]
    [TestCase("{\"a\":{\"b\":1},\"c\":2}")]
    public void FromJsonSharesLoopBudgetAcrossNestedValues(string json)
    {
        var context = new TemplateContext { LoopLimit = 2 };
        var exception = Assert.Throws<ScriptRuntimeException>(() => ObjectFunctions.FromJson(context, json));
        StringAssert.Contains("iteration limit `2`", exception!.Message);
        Assert.AreEqual(1m, ObjectFunctions.FromJson(context, "[1]") is ScriptArray array ? array[0] : null);
    }

    [Test]
    public void FromJsonChecksCancellationAndSupportsDisabledLimit()
    {
        var context = new TemplateContext { LoopLimit = 0 };
        Assert.AreEqual(3, ((ScriptArray)ObjectFunctions.FromJson(context, "[1,2,3]")!).Count);
        context.CancellationToken = new CancellationToken(true);
        Assert.Throws<ScriptAbortException>(() => ObjectFunctions.FromJson(context, "1"));
    }

    [Test]
    public void FromJsonRetainsContextlessHostCompatibility()
    {
        Assert.AreEqual(2, ((ScriptArray)ObjectFunctions.FromJson(null, "[1,2]")!).Count);
    }

    [TestCase("'\\\\\\\\' | string.literal", 5)]
    [TestCase("'abcd' | string.base64_encode", 7)]
    [TestCase("'&&' | html.escape", 9)]
    [TestCase("'\\n\\r\\n' | html.newline_to_br", 14)]
    [TestCase("'a b' | html.url_encode", 4)]
    [TestCase("'a b' | html.url_escape", 4)]
    [TestCase("'😀' | html.url_encode", 11)]
    public void ExpandingBuiltinsRejectOversizedResults(string expression, int limit)
    {
        var context = new TemplateContext { LimitToString = limit, OutputLimit = 0 };
        var exception = Assert.Throws<ScriptRuntimeException>(() => Template.Parse("{{ " + expression + " }}").Evaluate(context));
        StringAssert.Contains("LimitToString", exception!.Message);
    }

    [TestCase("'\\\\\\\\' | string.literal", 6, "\"\\\\\\\\\"")]
    [TestCase("'abcd' | string.base64_encode", 8, "YWJjZA==")]
    [TestCase("'&&' | html.escape", 10, "&amp;&amp;")]
    [TestCase("'\\n\\r\\n' | html.newline_to_br", 15, "<br />\n<br />\r\n")]
    [TestCase("'a b' | html.url_encode", 5, "a%20b")]
    [TestCase("'a b' | html.url_escape", 5, "a%20b")]
    [TestCase("'😀' | html.url_encode", 12, "%F0%9F%98%80")]
    [TestCase("'a&b' | html.url_escape", 3, "a&b")]
    [TestCase("'&&' | html.escape", 0, "&amp;&amp;")]
    public void ExpandingBuiltinsAllowExactAndDisabledLimits(string expression, int limit, string expected)
    {
        var context = new TemplateContext { LimitToString = limit, OutputLimit = 0 };
        Assert.AreEqual(expected, Template.Parse("{{ " + expression + " }}").Evaluate(context));
    }

    [TestCase("{{ s = '\\\\'; for i in 1..20; s = s | string.literal; end }}")]
    [TestCase("{{ s = 'abc'; for i in 1..20; s = s | string.base64_encode; end }}")]
    [TestCase("{{ s = '&'; for i in 1..20; s = s | html.escape; end }}")]
    public void RepeatedBuiltinExpansionStopsAtStringLimit(string script)
    {
        var context = new TemplateContext { LimitToString = 64, OutputLimit = 0 };
        var exception = Assert.Throws<ScriptRuntimeException>(() => Template.Parse(script).Evaluate(context));
        StringAssert.Contains("LimitToString", exception!.Message);
    }

    [TestCase("abcdefghijklmnop")]
    [TestCase("\u0001\u0001\u0001")]
    public void ToJsonEnforcesStringLimit(string value)
    {
        var context = new TemplateContext { LimitToString = 16 };
        Assert.Throws<InvalidOperationException>(() => ObjectFunctions.ToJson(context, value));
    }

    [Test]
    public void ToJsonEnforcesCumulativeStringLimit()
    {
        var context = new TemplateContext { LimitToString = 16 };
        var value = new ScriptArray { "abcd", "efgh", "ijkl" };
        Assert.Throws<InvalidOperationException>(() => ObjectFunctions.ToJson(context, value));
        Assert.AreEqual("\"ab\"", ObjectFunctions.ToJson(context, "ab"));
        context.LimitToString = 0;
        Assert.AreEqual("[\"abcd\",\"efgh\",\"ijkl\"]", ObjectFunctions.ToJson(context, value));
    }

    [Test]
    public void ToJsonAllowsExactLimit()
    {
        var context = new TemplateContext { LimitToString = 6 };
        Assert.AreEqual("\"abcd\"", ObjectFunctions.ToJson(context, "abcd"));
    }

    [Test]
    public void ToJsonBoundsEscapedValuesAndPropertyNames()
    {
        var context = new TemplateContext { LimitToString = 16 };
        Assert.Throws<InvalidOperationException>(() => ObjectFunctions.ToJson(context, new ScriptObject { [new string('k', 32)] = 1 }));
        Assert.Throws<InvalidOperationException>(() => ObjectFunctions.ToJson(context, new ScriptObject { ["a"] = "\u0001\u0001\u0001" }));
        Assert.AreEqual("{\"a\":1}", ObjectFunctions.ToJson(context, new ScriptObject { ["a"] = 1 }));
        context.LoopLimit = 1;
        Assert.Throws<ScriptRuntimeException>(() => ObjectFunctions.ToJson(context, new ScriptObject { ["a"] = new ScriptArray { 1 } }));
    }

    [Test]
    public void ToJsonDoesNotReplaceLoopLimitErrorsWhileCleaningUp()
    {
        var context = new TemplateContext { LimitToString = 8, LoopLimit = 2 };
        var value = new ScriptArray { "abcd", new ScriptArray { 1 } };
        var exception = Assert.Throws<ScriptRuntimeException>(() => ObjectFunctions.ToJson(context, value));
        StringAssert.Contains("iteration limit `2`", exception!.Message);
    }

    [Test]
    public void ToJsonDoesNotReplaceCancellationWhileCleaningUp()
    {
        using var cancellation = new CancellationTokenSource();
        var context = new TemplateContext { LimitToString = 8, CancellationToken = cancellation.Token };
        var value = new ScriptArray { "abcd", new CancellingList(cancellation) { 1 } };
        Assert.Throws<ScriptAbortException>(() => ObjectFunctions.ToJson(context, value));
    }

    [Test]
    public void ContextAwareEncodersMatchLegacyOverloads()
    {
        var context = new TemplateContext { LimitToString = 0 };
        foreach (var text in new[] { null, "", "\"\u0001\\", "éÿ😀\ud800", "a\r\nb\nc\rd", "https://a/b?c='d e'&f=1" })
        {
            Assert.AreEqual(StringFunctions.Literal(text), StringFunctions.Literal(context, text));
            Assert.AreEqual(StringFunctions.Base64Encode(text), StringFunctions.Base64Encode(context, text));
            Assert.AreEqual(HtmlFunctions.Escape(text), HtmlFunctions.Escape(context, text));
            Assert.AreEqual(HtmlFunctions.NewlineToBr(text), HtmlFunctions.NewlineToBr(context, text));
            Assert.AreEqual(HtmlFunctions.UrlEncode(text), HtmlFunctions.UrlEncode(context, text));
            Assert.AreEqual(HtmlFunctions.UrlEscape(text), HtmlFunctions.UrlEscape(context, text));
        }
    }

    [Test]
    public void UrlAndHtmlLimitsCountUnicodeAndInvalidSurrogatesExactly()
    {
        foreach (var text in new[] { "é", "ÿ", "😀", "\ud800", "\udc00", "\ud800a", "&'\"" })
        {
            var url = HtmlFunctions.UrlEncode(text)!;
            Assert.AreEqual(url, HtmlFunctions.UrlEncode(new TemplateContext { LimitToString = url.Length }, text));
            Assert.Throws<InvalidOperationException>(() => HtmlFunctions.UrlEncode(new TemplateContext { LimitToString = url.Length - 1 }, text));
            var html = HtmlFunctions.Escape(text)!;
            Assert.AreEqual(html, HtmlFunctions.Escape(new TemplateContext { LimitToString = html.Length }, text));
            if (html.Length > 1)
            {
                Assert.Throws<InvalidOperationException>(() => HtmlFunctions.Escape(new TemplateContext { LimitToString = html.Length - 1 }, text));
            }
        }
    }

    [Test]
    public async Task AsyncRenderingUsesTheSameGuards()
    {
        var context = new TemplateContext { LimitToString = 8, OutputLimit = 0 };
        Assert.ThrowsAsync<ScriptRuntimeException>(async () =>
            await Template.Parse("{{ '&&' | html.escape }}").RenderAsync(context));
        Assert.AreEqual("YWJjZA==...", await Template.Parse("{{ 'abcd' | string.base64_encode }}").RenderAsync(context));
        context.LoopLimit = 1;
        Assert.ThrowsAsync<ScriptRuntimeException>(async () =>
            await Template.Parse("{{ '[1,2]' | object.from_json }}").RenderAsync(context));
    }

    [TestCase(ScriptLimitBehavior.Truncate)]
    [TestCase(ScriptLimitBehavior.Throw)]
    public void ObjectFormattingStopsBeforeReadingFurtherMembers(ScriptLimitBehavior behavior)
    {
        var context = new TemplateContext { LimitToString = 16, OnStringLimit = behavior };
        var value = new ScriptObject { ["a"] = new string('x', 64), ["b"] = new UnexpectedFormat() };
        if (behavior == ScriptLimitBehavior.Throw)
        {
            Assert.Throws<ScriptRuntimeException>(() => context.ObjectToString(value));
        }
        else
        {
            var text = context.ObjectToString(value)!;
            Assert.AreEqual(19, text.Length);
            StringAssert.EndsWith("...", text);
        }
        Assert.AreEqual("ok", context.ObjectToString("ok"));
    }

    [Test]
    public void NestedObjectsAndEscapedStringsRespectStringLimit()
    {
        var context = new TemplateContext { LimitToString = 16 };
        var value = new ScriptObject { ["a"] = new ScriptObject { ["b"] = new string('\\', 64) } };
        Assert.AreEqual(19, context.ObjectToString(value)!.Length);
        Assert.AreEqual(context.ObjectToString(value), value.ToString(null, context));
        Assert.AreEqual(19, context.ObjectToString(new string('\\', 64), true)!.Length);
    }

    [Test]
    public void EnumerablesStopBeforeReadingFurtherItems()
    {
        var context = new TemplateContext { LimitToString = 16 };
        Assert.AreEqual(19, context.ObjectToString(new object[] { new string('\\', 64), new UnexpectedFormat() })!.Length);
        context.LimitToString = 0;
        Assert.AreEqual("{a: \"ok\"}", context.ObjectToString(new ScriptObject { ["a"] = "ok" }));
    }

    [Test]
    public void FormattingDoesNotConsumeTheEnclosingLoopBudget()
    {
        var context = new TemplateContext { LoopLimit = 2, LimitToString = 0 };
        Assert.AreEqual("{a: [1, 2]}", context.ObjectToString(new ScriptObject { ["a"] = new[] { 1, 2 } }));
        Assert.AreEqual("{a: 1}", context.ObjectToString(new ScriptObject { ["a"] = 1 }));
    }

    [TestCase("{{ for i in 1..400 }}{{ [1,2] }}{{ end }}", 2400)]
    [TestCase("{{ o = {a:1,b:2,c:3}; for i in 1..300 }}{{ o }}{{ end }}", 5400)]
    [TestCase("{{ a = [1,2,3,4]; for i in 1..300; x = 'v' + a; end }}", 0)]
    public void FormattingInsideLoopsPreservesExistingIterationLimits(string script, int length)
    {
        Assert.AreEqual(length, Template.Parse(script).Render(new TemplateContext()).Length);
    }

    [Test]
    public void FormattingHostCollectionsLargerThanLoopLimitStillWorks()
    {
        var context = new TemplateContext();
        var items = Enumerable.Range(0, 1500).ToList();
        Assert.AreEqual("[" + string.Join(", ", items) + "]", context.ObjectToString(items));
        var dictionary = Enumerable.Range(0, 400).ToDictionary(i => "k" + i, i => i);
        Assert.DoesNotThrow(() => context.ObjectToString(dictionary));
    }

    [Test]
    public void FormattingStillChecksCancellation()
    {
        var context = new TemplateContext { CancellationToken = new CancellationToken(true) };
        Assert.Throws<ScriptAbortException>(() => context.ObjectToString(new[] { 1 }));
        Assert.Throws<ScriptAbortException>(() => context.ObjectToString(new ScriptObject { ["a"] = 1 }));
    }

    [Test]
    public void HostObjectFormattingOverrideCanCallScriptObjectToString()
    {
        var context = new HostFormattingContext { LimitToString = 16 };
        var value = new ScriptObject { ["a"] = new string('x', 64) };
        var globals = new ScriptObject { ["o"] = value };
        context.PushGlobal(globals);
        var expected = new TemplateContext { LimitToString = 16 }.ObjectToString(value);
        Assert.AreEqual(expected, context.ObjectToString(value));
        Assert.AreEqual(expected, value.ToString(null, context));
        context.OutputLimit = 0;
        Assert.AreEqual(expected, Template.Parse("{{ o }}").Render(context));
    }

    [Test]
    public void DirectObjectFormattingDoesNotInvokeDerivedFormatterTwice()
    {
        var context = new TemplateContext();
        var value = new DecoratedScriptObject { ["a"] = 1 };
        Assert.AreEqual("<{a: 1}>", value.ToString(null, context));
        Assert.AreEqual("<{a: 1}>", context.ObjectToString(value));
    }

    [Test]
    public void RegexReplaceRejectsCatastrophicExpansionBeforeAllocating()
    {
        var text = new string('a', 500_000);
        var replace = string.Concat(Enumerable.Repeat("$0", 500_000));
        var context = new TemplateContext { LimitToString = 1_048_576, OutputLimit = 0 };

        // Would try to allocate 250 billion chars (~500 GB) if match.Result ran before validation.
        var ex = Assert.Throws<InvalidOperationException>(() => RegexFunctions.Replace(context, text, ".+", replace));
        StringAssert.Contains("LimitToString", ex!.Message);

        // Same via template evaluation
        var globals = new ScriptObject { ["s"] = text, ["r"] = replace };
        context.PushGlobal(globals);
        var templateEx = Assert.Throws<ScriptRuntimeException>(() => Template.Parse("{{ s | regex.replace '.+' r }}").Evaluate(context));
        StringAssert.Contains("LimitToString", templateEx!.Message);

        // Other expansion tokens with catastrophic expansion
        foreach (var token in new[] { "$&", "$1", "${g}", "$_", "$+" })
        {
            var hugeReplace = string.Concat(Enumerable.Repeat(token, 500_000));
            var tokenEx = Assert.Throws<InvalidOperationException>(() => RegexFunctions.Replace(context, text, "(?<g>.+)", hugeReplace));
            StringAssert.Contains("LimitToString", tokenEx!.Message);
        }

        // Prefix ($`) and suffix ($') catastrophic expansion
        var midText = new string('a', 250_000) + "X" + new string('b', 250_000);
        Assert.Throws<InvalidOperationException>(() =>
            RegexFunctions.Replace(context, midText, "X", string.Concat(Enumerable.Repeat("$`", 500_000))));
        Assert.Throws<InvalidOperationException>(() =>
            RegexFunctions.Replace(context, midText, "X", string.Concat(Enumerable.Repeat("$'", 500_000))));
    }

    [TestCase("abcde", "(c)", "$&", "abcde")]
    [TestCase("abcde", "(c)", "$0$0", "abccde")]
    [TestCase("abcde", "(b)(c)", "$1-$2-$01-${1}-${02}", "ab-c-b-b-cde")]
    [TestCase("abcde", "(?<mid>bcd)", "[${mid}|$1|$+]", "a[bcd|bcd|bcd]e")]
    [TestCase("abcde", "c", "[$`|$'|$_|$$|$|$x|${missing}|${foo$0}|${unclosed]", "ab[ab|de|abcde|$|$|$x|${missing}|${fooc}|${unclosed]de")]
    [TestCase("xaby", "(?<5>a)(b)", "$5|$1|$2|$+", "xa|b|$2|ay")]
    [TestCase("ab", "(a)(b)", "$12|${12}|$00|$0001", "$12|${12}|ab|a")]
    [TestCase("abc", "b", "$$$$", "a$$c")]
    [TestCase("abc", "b", "$", "a$c")]
    [TestCase("abcdef", "(.+)", "${1\0}", "${1\0}")]
    [TestCase("ab", "", "[$&]", "[]a[]b[]")]
    [TestCase("ab", "(a)(b)?", "$$2147483648", "$2147483648")]
    public void RegexReplaceSubstitutionLimitsAndParity(string text, string pattern, string replace, string expected)
    {
        var dotNetResult = Regex.Replace(text, pattern, replace);
        Assert.AreEqual(expected, dotNetResult);

        // Exact boundary succeeds
        var exactContext = new TemplateContext { LimitToString = expected.Length };
        Assert.AreEqual(expected, RegexFunctions.Replace(exactContext, text, pattern, replace));

        // LimitToString - 1 throws
        if (expected.Length > 1)
        {
            var smallContext = new TemplateContext { LimitToString = expected.Length - 1 };
            var ex = Assert.Throws<InvalidOperationException>(() => RegexFunctions.Replace(smallContext, text, pattern, replace));
            StringAssert.Contains("LimitToString", ex!.Message);
        }

        // Disabled limits (0 and negative) succeed
        Assert.AreEqual(expected, RegexFunctions.Replace(new TemplateContext { LimitToString = 0 }, text, pattern, replace));
        Assert.AreEqual(expected, RegexFunctions.Replace(new TemplateContext { LimitToString = -1 }, text, pattern, replace));
    }

    [Test]
    public void RegexReplaceChecksTrailingTextAndNullArguments()
    {
        var context = new TemplateContext { LimitToString = 10 };
        Assert.Throws<InvalidOperationException>(() => RegexFunctions.Replace(context, "a" + new string('b', 15), "a", "x"));
        Assert.AreEqual("x" + new string('b', 9), RegexFunctions.Replace(context, "a" + new string('b', 9), "a", "x"));

        Assert.Throws<ArgumentNullException>(() => RegexFunctions.Replace(null!, "a", "a", "b"));
        Assert.Throws<ArgumentNullException>(() => RegexFunctions.Replace(context, null!, "a", "b"));
        Assert.Throws<ArgumentNullException>(() => RegexFunctions.Replace(context, "a", null!, "b"));
        Assert.Throws<ArgumentNullException>(() => RegexFunctions.Replace(context, "a", "a", null!));
    }

    [TestCase("z", "$2147483648")]
    [TestCase("z", "${2147483648}")]
    [TestCase("b", "${2147483648x")]
    [TestCase("b", "long literal $2147483648")]
    public void RegexReplaceValidatesReplacementBeforeMatching(string pattern, string replacement)
    {
        var expected = Assert.Throws<RegexParseException>(() => Regex.Replace("abc", pattern, replacement));
        var context = new TemplateContext { LimitToString = 1 };
        var actual = Assert.Throws<RegexParseException>(() => RegexFunctions.Replace(context, "abc", pattern, replacement));
        Assert.AreEqual(expected!.Error, actual!.Error);
        Assert.AreEqual(expected.Offset, actual.Offset);
    }

    [TestCase(0)]
    [TestCase(10)]
    public void RegexOperationsObserveCancellationEvenWithoutMatches(int limit)
    {
        var context = new TemplateContext { LimitToString = limit, CancellationToken = new CancellationToken(true) };
        Assert.Throws<ScriptAbortException>(() => RegexFunctions.Matches(context, "abc", "z"));
        Assert.Throws<ScriptAbortException>(() => RegexFunctions.Replace(context, "abc", "z", "x"));
        Assert.Throws<ScriptAbortException>(() => RegexFunctions.Split(context, "abc", "z"));
    }

    [Test]
    public void RegexMatchesEnforcesLoopLimitAndStringLimit()
    {
        // Lookahead expansion would allocate ~10 GB across 100K matches without guards
        var bigText = new string('a', 100_000);
        var stringLimitContext = new TemplateContext { LimitToString = 100_000, LoopLimit = 0 };
        var strEx = Assert.Throws<InvalidOperationException>(() => RegexFunctions.Matches(stringLimitContext, bigText, "(?=(.+))"));
        StringAssert.Contains("LimitToString", strEx!.Message);

        // LoopLimit enforcement
        var loopLimitContext = new TemplateContext { LimitToString = 0, LoopLimit = 5 };
        var loopEx = Assert.Throws<ScriptRuntimeException>(() => RegexFunctions.Matches(loopLimitContext, "a b c d e f g", @"\w+"));
        StringAssert.Contains("iteration limit `5`", loopEx!.Message);

        // Capturing groups also bounded by LoopLimit
        var groupPattern = string.Concat(Enumerable.Repeat("()", 20));
        var groupLoopEx = Assert.Throws<ScriptRuntimeException>(() => RegexFunctions.Matches(loopLimitContext, "a", groupPattern));
        StringAssert.Contains("iteration limit `5`", groupLoopEx!.Message);

        // Exact LimitToString boundary (["ab", "a", "b"] -> total 4 chars)
        var exactContext = new TemplateContext { LimitToString = 4, LoopLimit = 10 };
        var matches = RegexFunctions.Matches(exactContext, "ab", "(a)(b)");
        Assert.AreEqual(1, matches.Count);
        var first = (ScriptArray)matches[0]!;
        CollectionAssert.AreEqual(new[] { "ab", "a", "b" }, first);

        // One below boundary throws
        var belowContext = new TemplateContext { LimitToString = 3, LoopLimit = 10 };
        Assert.Throws<InvalidOperationException>(() => RegexFunctions.Matches(belowContext, "ab", "(a)(b)"));

        // Disabled limits allow full matches
        var disabledContext = new TemplateContext { LimitToString = 0, LoopLimit = 0 };
        var all = RegexFunctions.Matches(disabledContext, "a1 b2 c3", @"(\w)(\d)");
        Assert.AreEqual(3, all.Count);
        CollectionAssert.AreEqual(new[] { "b2", "b", "2" }, (ScriptArray)all[1]!);

        // Cancellation
        var cancelledContext = new TemplateContext { CancellationToken = new CancellationToken(true) };
        Assert.Throws<ScriptAbortException>(() => RegexFunctions.Matches(cancelledContext, "abc", "a"));
    }

    [TestCase("", "", null)]
    [TestCase("a", "", null)]
    [TestCase("ab", "", null)]
    [TestCase("", ",", null)]
    [TestCase(",", ",", null)]
    [TestCase("a,b", ",", null)]
    [TestCase(",a,b,", ",", null)]
    [TestCase("abc", "z", null)]
    [TestCase("ab", "(?=(.+))", null)]
    [TestCase("ab", "(a)?", null)]
    [TestCase("a", "(a)|(b)", null)]
    [TestCase("ab", "(a)(b)?", null)]
    [TestCase("aba", "(b)?", null)]
    [TestCase("abc", "^|$", null)]
    [TestCase("abc", @"\b", null)]
    [TestCase("aaa", "a*", null)]
    [TestCase("aba", "a*", null)]
    [TestCase("ab", "a*", null)]
    [TestCase("ba", "a*", null)]
    [TestCase("aa", "a?", null)]
    [TestCase("ab", "(?=b)", null)]
    [TestCase("ab", "(?<=a)", null)]
    [TestCase("ab", "(?<=a)(?=b)", null)]
    [TestCase("xaby", "(?<name>a)(b)", null)]
    [TestCase("xaby", "((a)(b))", null)]
    [TestCase("xabcy", "(a)(x)?(b)", null)]
    [TestCase("xaby", "(?<5>a)(b)", null)]
    [TestCase("xby", "(?<5>a)?(b)", null)]
    [TestCase("xaby", "(?<2>a)(?<5>b)", null)]
    [TestCase("xaby", "(?<5>a)(?<2>b)", null)]
    [TestCase("xay", "(?<a>a)|(?<b>b)", null)]
    [TestCase("aBbA", "b", "i")]
    [TestCase("a\nb", "^", "m")]
    [TestCase("xby", "(?<2>a)?(?<5>b)", null)]
    public void RegexSplitAndMatchesAgreeWithDotNet(string text, string pattern, string? options)
    {
        var regexOptions = RegexOptions.None;
        if (options is not null)
        {
            if (options.Contains('i')) regexOptions |= RegexOptions.IgnoreCase;
            if (options.Contains('m')) regexOptions |= RegexOptions.Multiline;
            if (options.Contains('s')) regexOptions |= RegexOptions.Singleline;
            if (options.Contains('x')) regexOptions |= RegexOptions.IgnorePatternWhitespace;
        }

        var expected = Regex.Split(text, pattern, regexOptions);
        var context = new TemplateContext { LimitToString = 0, LoopLimit = 0 };
        var actual = RegexFunctions.Split(context, text, pattern, options);
        CollectionAssert.AreEqual(expected, actual);

        var matches = Regex.Matches(text, pattern, regexOptions);
        var actualMatches = RegexFunctions.Matches(context, text, pattern, options);
        Assert.AreEqual(matches.Count, actualMatches.Count);
        for (var i = 0; i < matches.Count; i++)
        {
            CollectionAssert.AreEqual(matches[i].Groups.Cast<Group>().Select(group => group.Value), (ScriptArray)actualMatches[i]!);
        }
    }

    [Test]
    public void RegexSplitEnforcesLoopLimitAndStringLimit()
    {
        // Lookahead capturing group expansion would allocate ~10 GB without guards
        var bigText = new string('a', 100_000);
        var stringLimitContext = new TemplateContext { LimitToString = 100_000, LoopLimit = 0 };
        var strEx = Assert.Throws<InvalidOperationException>(() => RegexFunctions.Split(stringLimitContext, bigText, "(?=(.+))"));
        StringAssert.Contains("LimitToString", strEx!.Message);

        // Empty pattern split on huge string hits LoopLimit instead of returning 1,000,002 elements
        var hugeText = new string('a', 100_000);
        var loopContext = new TemplateContext { LimitToString = 0, LoopLimit = 50 };
        var loopEx = Assert.Throws<ScriptRuntimeException>(() => RegexFunctions.Split(loopContext, hugeText, ""));
        StringAssert.Contains("iteration limit `50`", loopEx!.Message);

        // Exact LimitToString boundary (["a", "-", "b"] -> total 3 chars)
        var exactContext = new TemplateContext { LimitToString = 3, LoopLimit = 10 };
        CollectionAssert.AreEqual(new[] { "a", "-", "b" }, RegexFunctions.Split(exactContext, "a-b", "(-)"));

        // One below boundary throws
        var belowContext = new TemplateContext { LimitToString = 2, LoopLimit = 10 };
        Assert.Throws<InvalidOperationException>(() => RegexFunctions.Split(belowContext, "a-b", "(-)"));

        // No-match case respects LimitToString
        Assert.Throws<InvalidOperationException>(() => RegexFunctions.Split(belowContext, "abc", ","));

        // Disabled limits succeed
        var disabledContext = new TemplateContext { LimitToString = -1, LoopLimit = 0 };
        CollectionAssert.AreEqual(new[] { "a", "b", "c", "d" }, RegexFunctions.Split(disabledContext, "a,b,c,d", ","));

        // Cancellation
        var cancelledContext = new TemplateContext { CancellationToken = new CancellationToken(true) };
        Assert.Throws<ScriptAbortException>(() => RegexFunctions.Split(cancelledContext, "a,b", ","));
    }

    [Test]
    public void ScriptRangeWrappedListPreservesLookupAndMutation()
    {
        var values = new List<int> { 42 };
        var range = new ScriptRange(new ScriptRange(values));
        Assert.IsTrue(range.Contains(42));
        Assert.AreEqual(0, range.IndexOf(42));
        range[0] = 7;
        range.Add(8);
        CollectionAssert.AreEqual(new[] { 7, 8 }, values);
        var copy = new int[2];
        ((ICollection)range).CopyTo(copy, 0);
        CollectionAssert.AreEqual(values, copy);
    }

    [Test]
    public void ScriptRangeCanSetElementOfFixedSizeList()
    {
        var values = new[] { 42 };
        var range = new ScriptRange(values);
        range[0] = 7;
        Assert.AreEqual(7, values[0]);
    }

    [Test]
    public void ScriptRangeEnumerationUsesEachContextsOwnDepth()
    {
        var sourceContext = new TemplateContext { RecursiveLimit = 1 };
        var outerContext = new TemplateContext { RecursiveLimit = 2 };
        var source = new ScriptRange(new[] { 42 }, sourceContext, default, 1);
        var outer = ScriptRange.Offset(outerContext, default, source, 0)!;
        Assert.AreEqual(42, ArrayFunctions.First(outer));
        Assert.AreEqual(42, ArrayFunctions.First(source));
    }

    [Test]
    public void ScriptRangeFirstStopsEarlyAndRestoresDepthAfterFailure()
    {
        var disposed = 0;
        IEnumerable Values()
        {
            try
            {
                yield return 42;
                throw new InvalidOperationException("Read past first value.");
            }
            finally
            {
                disposed++;
            }
        }

        var context = new TemplateContext { RecursiveLimit = 1 };
        var range = new ScriptRange(Values(), context, default, 1);
        Assert.Throws<InvalidOperationException>(() => _ = range.Count);
        Assert.AreEqual(42, ArrayFunctions.First(range));
        Assert.AreEqual(2, disposed);
        Assert.AreEqual(42, range[0]);
    }

    [Test]
    public void ScriptRangeNormalChainedPipelinesSucceed()
    {
        const string script = """
            {{
                func inc(x); ret x + 1; end
                func is_even(x); ret x % 2 == 0; end
                a = 1..10 | array.concat [11, 12] | array.offset 1 | array.limit 10 | array.compact | array.uniq | array.reverse | array.each @inc | array.filter @is_even
                a = (a << 100) | array.offset 0 | array.limit 10
                a = (0 >> a) | array.offset 0 | array.limit 10
                a = (a + [200]) | array.offset 0 | array.limit 15
                a | array.first
            }}
            """;
        var context = new TemplateContext();
        Assert.AreEqual("0", Template.Parse(script).Render(context).Trim());
    }

    [TestCase("a = a + a", "a | array.first")]
    [TestCase("a = a | array.concat a", "a | array.first")]
    [TestCase("a = a << 1", "a | array.first")]
    [TestCase("a = 1 >> a", "for x in a; end")]
    [TestCase("a = a | array.offset 0", "a | array.first")]
    [TestCase("a = a | array.limit 1", "a | array.first")]
    [TestCase("a = a | array.compact", "a | array.first")]
    [TestCase("a = a | array.uniq", "a | array.first")]
    [TestCase("a = a | array.reverse", "a | array.first")]
    [TestCase("a = a * 2", "a | array.first")]
    [TestCase("a = a / 2", "a | array.first")]
    [TestCase("a = a % 1", "a | array.first")]
    [TestCase("a = a | array.each @id", "a | array.first")]
    [TestCase("a = a | array.filter @keep", "a | array.first")]
    [TestCase("a = a | array.map 'v'", "a | array.first")]
    public void ScriptRangeDeepLazyCompositionThrowsCleanlyAndRecovers(string step, string consume)
    {
        var script = $$$"""
            {{
                func id(x); ret x; end
                func keep(x); ret true; end
                a = 1..1
                for i in 1..200
                    {{{step}}}
                end
                {{{consume}}}
            }}
            """;
        var context = new TemplateContext();
        var ex = Assert.Throws<ScriptRuntimeException>(() => Template.Parse(script).Render(context));
        StringAssert.Contains("depth limit", ex!.Message);

        // Subsequent render on the same context and thread must work cleanly (depth state restored in finally)
        Assert.AreEqual("1", Template.Parse("{{ (1..5 | array.offset 0 | array.limit 2) | array.first }}").Render(context));
    }

    [Test]
    public void ScriptRangeContextlessAndDisabledRecursiveLimitAreProtected()
    {
        // Contextless ScriptRange composition hits default depth limit cleanly
        var range = new ScriptRange(new object?[] { 1 });
        var ex = Assert.Throws<ScriptRuntimeException>(() =>
        {
            for (var i = 0; i < 200; i++)
            {
                range = ScriptRange.Concat(range, range)!;
            }
        });
        StringAssert.Contains("depth limit", ex!.Message);

        // Contextless ArrayFunctions.First on a valid nested range works and restores depth state
        var validRange = new ScriptRange(new object?[] { 42 });
        for (var i = 0; i < 20; i++)
        {
            validRange = ScriptRange.Offset(validRange, 0)!;
        }
        Assert.AreEqual(42, ArrayFunctions.First(validRange));

        // Even with RecursiveLimit = 0 (logical limit disabled), EnsureSufficientExecutionStack protects against StackOverflowException.
        // Run on a bounded-stack thread so the check triggers deterministically on platforms with large default stacks (e.g. 8 MB on Linux).
        var context = new TemplateContext { RecursiveLimit = 0, LoopLimit = 0 };
        var deep = new ScriptRange(new object?[] { 7 }, context, default, 1);
        for (var i = 0; i < 6000; i++)
        {
            deep = ScriptRange.Concat(context, default, deep, deep)!;
        }
        Exception? caughtOnWorker = null;
        object? validResultAfterFailure = null;
        var worker = new Thread(() =>
        {
            try
            {
                ArrayFunctions.First(deep);
            }
            catch (Exception ex)
            {
                caughtOnWorker = ex;
            }

            // Subsequent enumeration on the same thread still works cleanly
            validResultAfterFailure = ArrayFunctions.First(validRange);
        }, maxStackSize: 256 * 1024);
        worker.Start();
        worker.Join();

        Assert.IsInstanceOf<ScriptRuntimeException>(caughtOnWorker);
        StringAssert.Contains("stack overflow", caughtOnWorker!.Message);
        Assert.AreEqual(42, validResultAfterFailure);

        // BinaryOr, BinaryAnd, and Transform also enforce depth limits
        var orRange = new ScriptRange(new object?[] { 1 });
        Assert.Throws<ScriptRuntimeException>(() =>
        {
            for (var i = 0; i < 200; i++) orRange = ScriptRange.BinaryOr(orRange, orRange);
        });

        var andRange = new ScriptRange(new object?[] { 1 });
        Assert.Throws<ScriptRuntimeException>(() =>
        {
            for (var i = 0; i < 200; i++) andRange = ScriptRange.BinaryAnd(andRange, andRange);
        });

        var transformContext = new TemplateContext();
        var transformRange = new ScriptRange(new object?[] { 1 });
        Assert.Throws<ScriptRuntimeException>(() =>
        {
            for (var i = 0; i < 200; i++) transformRange = (ScriptRange)transformRange.Transform(transformContext, default, x => x, typeof(object))!;
        });
    }

    [Test]
    public async Task IncludeJoinEnforcesLimitToStringWithoutValueEncoder()
    {
        var loader = new InMemoryTemplateLoader(new Dictionary<string, string>
        {
            ["a"] = "123",
            ["b"] = "456",
            ["empty"] = ""
        });

        // Over limit via plain separators / start / end / rendered templates (ValueEncoder == null)
        var template = Template.Parse("{{ x = include_join ['a', 'b'] '---' '[' ']' }}");
        var overContext = new TemplateContext { TemplateLoader = loader, LimitToString = 10, OutputLimit = 0 };
        var syncEx = Assert.Throws<ScriptRuntimeException>(() => template.Render(overContext));
        StringAssert.Contains("LimitToString", syncEx!.Message);
        var asyncEx = Assert.ThrowsAsync<ScriptRuntimeException>(async () => await template.RenderAsync(overContext));
        StringAssert.Contains("LimitToString", asyncEx!.Message);

        // Exact boundary ("[123---456]" == 11 chars) succeeds in sync and async
        var exactSizeTemplate = Template.Parse("{{ x = include_join ['a', 'b'] '---' '[' ']'; x | string.size }}");
        var exactContext = new TemplateContext { TemplateLoader = loader, LimitToString = 11, OutputLimit = 0 };
        Assert.AreEqual("11", exactSizeTemplate.Render(exactContext));
        Assert.AreEqual("11", await exactSizeTemplate.RenderAsync(exactContext));
        var exactTemplate = Template.Parse("{{ include_join ['a', 'b'] '---' '[' ']' }}");
        Assert.AreEqual("[123---456]", exactTemplate.Render(new TemplateContext { TemplateLoader = loader, LimitToString = 12, OutputLimit = 0 }));
        Assert.AreEqual("[123---456]", await exactTemplate.RenderAsync(new TemplateContext { TemplateLoader = loader, LimitToString = 12, OutputLimit = 0 }));

        // Disabled limits (0 and negative) succeed in sync and async
        foreach (var disabledLimit in new[] { 0, -1 })
        {
            var disabledContext = new TemplateContext { TemplateLoader = loader, LimitToString = disabledLimit, OutputLimit = 0 };
            Assert.AreEqual("[123---456]", exactTemplate.Render(disabledContext));
            Assert.AreEqual("[123---456]", await exactTemplate.RenderAsync(disabledContext));
        }

        // Plain separator accumulation with empty templates also enforces LimitToString when ValueEncoder == null
        var sepTemplate = Template.Parse("{{ x = include_join ['empty', 'empty', 'empty'] '123456' }}");
        var sepContext = new TemplateContext { TemplateLoader = loader, LimitToString = 11, OutputLimit = 0 };
        Assert.Throws<ScriptRuntimeException>(() => sepTemplate.Render(sepContext));
        Assert.ThrowsAsync<ScriptRuntimeException>(async () => await sepTemplate.RenderAsync(sepContext));
    }

    [Test]
    public void TruncatewordsEnforcesLimitToStringInScribanAndLiquid()
    {
        // Scriban doubling loop stops at LimitToString
        var scribanLoop = Template.Parse("{{ s = 'a b'; for i in 1..25; s = s | string.truncatewords 1 s; end }}");
        var scribanCtx = new TemplateContext { LimitToString = 64, OutputLimit = 0 };
        var scribanEx = Assert.Throws<ScriptRuntimeException>(() => scribanLoop.Evaluate(scribanCtx));
        StringAssert.Contains("LimitToString", scribanEx!.Message);

        // Liquid doubling loop stops at LimitToString
        var liquidLoop = Template.ParseLiquid("{% assign s = 'a b' %}{% for i in (1..25) %}{% assign s = s | truncatewords: 1, s %}{% endfor %}");
        var liquidCtx = new LiquidTemplateContext { LimitToString = 64, OutputLimit = 0 };
        var liquidEx = Assert.Throws<ScriptRuntimeException>(() => liquidLoop.Render(liquidCtx));
        StringAssert.Contains("LimitToString", liquidEx!.Message);

        // Custom ellipsis boundary ("hello" + "12345" = 10 chars) in Scriban and Liquid
        Assert.AreEqual("hello12345", Template.Parse("{{ 'hello world' | string.truncatewords 1 '12345' }}").Evaluate(new TemplateContext { LimitToString = 10 }));
        Assert.Throws<ScriptRuntimeException>(() => Template.Parse("{{ 'hello world' | string.truncatewords 1 '12345' }}").Evaluate(new TemplateContext { LimitToString = 9 }));
        Assert.AreEqual("hello12345", Template.Parse("{{ 'hello world' | string.truncatewords 1 '12345' }}").Evaluate(new TemplateContext { LimitToString = 0 }));
        Assert.AreEqual("hello12345", Template.Parse("{{ 'hello world' | string.truncatewords 1 '12345' }}").Evaluate(new TemplateContext { LimitToString = -1 }));

        Assert.AreEqual("hello12345", Template.ParseLiquid("{% assign r = 'hello world' | truncatewords: 1, '12345' %}{{ r | size }}").Render(new LiquidTemplateContext { LimitToString = 10, OutputLimit = 0 }) == "10" ? "hello12345" : "mismatch");
        Assert.AreEqual("hello12345", Template.ParseLiquid("{{ 'hello world' | truncatewords: 1, '12345' }}").Render(new LiquidTemplateContext { LimitToString = 11, OutputLimit = 0 }));
        Assert.Throws<ScriptRuntimeException>(() => Template.ParseLiquid("{{ 'hello world' | truncatewords: 1, '12345' }}").Render(new LiquidTemplateContext { LimitToString = 9, OutputLimit = 0 }));
        Assert.AreEqual("hello12345", Template.ParseLiquid("{{ 'hello world' | truncatewords: 1, '12345' }}").Render(new LiquidTemplateContext { LimitToString = 0, OutputLimit = 0 }));
        Assert.AreEqual("hello12345", Template.ParseLiquid("{{ 'hello world' | truncatewords: 1, '12345' }}").Render(new LiquidTemplateContext { LimitToString = -1, OutputLimit = 0 }));

        // count == 0 with oversized ellipsis
        Assert.Throws<ScriptRuntimeException>(() => Template.Parse("{{ 'hello world' | string.truncatewords 0 '12345' }}").Evaluate(new TemplateContext { LimitToString = 4 }));

        // Legacy 3-arg overload parity
        var unlimited = new TemplateContext { LimitToString = 0 };
        foreach (var text in new[] { null, "", "   ", "one", "one two three", "  leading  tabs\tand\nlines  " })
        {
            Assert.AreEqual(StringFunctions.Truncatewords(text, 2, "--"), StringFunctions.Truncatewords(unlimited, text, 2, "--"));
        }
    }

    [TestCase("    ")]
    [TestCase(" a  ")]
    [TestCase("a  b")]
    public void TruncatewordsCountsOriginalWhitespaceWhenReturningInput(string text)
    {
        var context = new TemplateContext { LimitToString = text.Length };
        Assert.AreSame(text, StringFunctions.Truncatewords(context, text, 2));
        context.LimitToString--;
        Assert.Throws<InvalidOperationException>(() => StringFunctions.Truncatewords(context, text, 2));
    }

    [Test]
    public void StringFunctionsTlsBuilderNotCorruptedAfterException()
    {
        var smallContext = new TemplateContext { LimitToString = 6 };
        // "hello" (5 chars) is appended to _tlsBuilder, then ellipsis "12345" exceeds LimitToString = 6 and throws.
        Assert.Throws<InvalidOperationException>(() => StringFunctions.Truncatewords(smallContext, "hello world", 1, "12345"));

        // Subsequent calls on the same thread using _tlsBuilder must not see leftover "hello"
        Assert.AreEqual("Abc", StringFunctions.Capitalize("abc"));
        Assert.AreEqual("Foo Bar", StringFunctions.Capitalizewords("foo bar"));
        Assert.AreEqual("hello-world", StringFunctions.Handleize("Hello World"));
        Assert.AreEqual("a...", StringFunctions.Truncate("abcdef", 4));
        Assert.AreEqual("one two...", StringFunctions.Truncatewords(new TemplateContext(), "one two three", 2));
        Assert.AreEqual("098f6bcd4621d373cade4e832627b4f6", StringFunctions.Md5("test"));
    }

    [Test]
    public void StringTruncateHandlesIntMinValueWithoutUnderflow()
    {
        Assert.AreEqual("...", StringFunctions.Truncate("hello", int.MinValue));
        Assert.AreEqual("!", StringFunctions.Truncate("hello", int.MinValue, "!"));
        Assert.AreEqual("...", StringFunctions.Truncate("hello", int.MinValue + 1, "..."));
        Assert.AreEqual("", StringFunctions.Truncate("", int.MinValue));
    }

    private sealed class InMemoryTemplateLoader : ITemplateLoader
    {
        private readonly Dictionary<string, string> _templates;

        public InMemoryTemplateLoader(Dictionary<string, string> templates)
        {
            _templates = templates;
        }

        public string GetPath(TemplateContext context, SourceSpan callerSpan, string templateName) => templateName;

        public string Load(TemplateContext context, SourceSpan callerSpan, string templatePath) => _templates[templatePath];

        public ValueTask<string?> LoadAsync(TemplateContext context, SourceSpan callerSpan, string templatePath) => new(_templates[templatePath]);
    }

    [TestCase("{{ 1e999999999 }}", false)]
    [TestCase("{{ 1e1000000 }}", false)]
    [TestCase("{{ 1e315673 }}", false)]
    [TestCase("{{ 2e315672 }}", false)]
    [TestCase("{{ 1e999999999 }}", true)]
    [TestCase("{{ 1e1000000 }}", true)]
    public void OversizedDecimalExponentLiteralsProduceParserError(string input, bool isLiquid)
    {
        var sw = Stopwatch.StartNew();
        var template = isLiquid ? Template.ParseLiquid(input) : Template.Parse(input);
        sw.Stop();

        Assert.True(template.HasErrors);
        StringAssert.Contains("exceeds the maximum supported integer magnitude", template.Messages.ToString());
        Assert.Less(sw.ElapsedMilliseconds, 1000);
    }

    [Test]
    public void OversizedDecimalHexAndBinaryLiteralsProduceParserError()
    {
        var inputs = new[]
        {
            "{{ 1" + new string('0', 315673) + " }}",
            "{{ 0x1" + new string('0', 262160) + " }}",
            "{{ 0x" + new string('f', 262161) + " }}",
            "{{ 0b1" + new string('0', 1048640) + " }}",
            "{{ 0b" + new string('1', 1048641) + " }}",
            "{{ 0b1." + new string('1', 1048640) + " }}",
        };

        foreach (var input in inputs)
        {
            var sw = Stopwatch.StartNew();
            var template = Template.Parse(input);
            sw.Stop();

            Assert.True(template.HasErrors, $"Expected parser error for length {input.Length}");
            StringAssert.Contains("exceeds the maximum supported integer magnitude", template.Messages.ToString());
            Assert.Less(sw.ElapsedMilliseconds, 1000);

            var liquidTemplate = Template.ParseLiquid(input);
            Assert.True(liquidTemplate.HasErrors, $"Expected Liquid parser error for length {input.Length}");
            StringAssert.Contains("exceeds the maximum supported integer magnitude", liquidTemplate.Messages.ToString());
        }
    }

    [TestCase("{{ 1e3 }}", "1000", false)]
    [TestCase("{{ 1e15 }}", "1000000000000000", false)]
    [TestCase("{{ 1e40 }}", "10000000000000000000000000000000000000000", false)]
    [TestCase("{{ 0e999999999 }}", "0", false)]
    [TestCase("{{ 100e-2 }}", "1", false)]
    [TestCase("{{ 100000000000000000000000e-2 }}", "1000000000000000000000", false)]
    [TestCase("{{ 0x10000000000000000 }}", "18446744073709551616", false)]
    [TestCase("{{ 0x0ffffffffffffffffu }}", "18446744073709551615", false)]
    [TestCase("{{ 0b11111111 }}", "255", false)]
    [TestCase("{{ 0b11111111111111111111111111111111u }}", "4294967295", false)]
    [TestCase("{{ 0b11111111111111111111111111111111 }}", "-1", false)]
    [TestCase("{{ 0b10000000000000000000000000000000000000000000000000000000000000000 }}", "18446744073709551616", false)]
    [TestCase("{{ 0b101.01 }}", "5.25", false)]
    [TestCase("{{ 0b101.01f }}", "5.25", false)]
    [TestCase("{{ 0b0.001 }}", "0.125", false)]
    [TestCase("{{ 1e5 }}", "100000", true)]
    [TestCase("{{ 0xff }}", "255", true)]
    [TestCase("{{ 0b1010 }}", "10", true)]
    public void ValidIntegerExponentHexAndBinaryLiteralsStillWork(string input, string expected, bool isLiquid)
    {
        var template = isLiquid ? Template.ParseLiquid(input) : Template.Parse(input);
        Assert.False(template.HasErrors, template.Messages.ToString());
        Assert.AreEqual(expected, template.Render());
    }

    [TestCase("0b0.0f", typeof(float))]
    [TestCase("0b0.000F", typeof(float))]
    [TestCase("0b0.0d", typeof(double))]
    [TestCase("0b0.0", typeof(double))]
    public void ZeroBinaryFractionPreservesLiteralType(string input, Type expectedType)
    {
        var template = Template.Parse(input, lexerOptions: new LexerOptions { Mode = ScriptMode.ScriptOnly });
        Assert.False(template.HasErrors, template.Messages.ToString());
        var value = template.Evaluate(new TemplateContext());
        Assert.IsInstanceOf(expectedType, value);
        Assert.AreEqual(0, value);
    }

    [Test]
    public void LargestPositiveHexIntegerParsesExactly()
    {
        const int maxBits = 1048640;
        // The leading zero keeps BigInteger's signed hex representation positive.
        var input = "0x0" + new string('f', maxBits / 4);
        var template = Template.Parse(input, lexerOptions: new LexerOptions { Mode = ScriptMode.ScriptOnly });
        Assert.False(template.HasErrors, template.Messages.ToString());
        Assert.AreEqual((BigInteger.One << maxBits) - 1, template.Evaluate(new TemplateContext()));
    }

    [Test]
    public void InvalidNegativeExponentIntegerStillErrors()
    {
        var template = Template.Parse("{{ 1e-2 }}");
        Assert.True(template.HasErrors);
        StringAssert.Contains("Unable to parse the integer", template.Messages.ToString());
    }

    [Test]
    public void LargeValidBinaryLiteralParsesInLinearTime()
    {
        var input = "0b1" + new string('0', 100000);
        var sw = Stopwatch.StartNew();
        var template = Template.Parse(input, lexerOptions: new LexerOptions { Mode = ScriptMode.ScriptOnly });
        sw.Stop();

        Assert.False(template.HasErrors, template.Messages.ToString());
        Assert.Less(sw.ElapsedMilliseconds, 1000);
        Assert.AreEqual(BigInteger.One << 100000, template.Evaluate(new TemplateContext()));
    }

    [Test]
    public void ObjectFormatOnCyclicScriptObjectThrowsCleanly()
    {
        var template = Template.Parse("{{ o = {}; o.a = o; o | object.format '' }}");
        var exception = Assert.Throws<ScriptRuntimeException>(() => template.Render());
        StringAssert.Contains("Structure is too deeply nested or contains reference loops", exception!.Message);
    }

    [Test]
    public void ObjectFormatOnDagScriptObjectRespectsLimits()
    {
        var deepDag = Template.Parse("{{ o = {}; for i in 1..25; o = {a: o, b: o}; end; o | object.format '' }}");
        var exception = Assert.Throws<ScriptRuntimeException>(() => deepDag.Render());
        StringAssert.Contains("Structure is too deeply nested or contains reference loops", exception!.Message);

        var shallowDag = Template.Parse("{{ o = {x: 1}; for i in 1..16; o = {a: o, b: o}; end; o | object.format '' }}");
        var truncateContext = new TemplateContext { LimitToString = 64, OutputLimit = 0 };
        var truncated = shallowDag.Render(truncateContext);
        Assert.AreEqual(67, truncated.Length);
        StringAssert.EndsWith("...", truncated);

        var throwContext = new TemplateContext { LimitToString = 64, OutputLimit = 0, OnStringLimit = ScriptLimitBehavior.Throw };
        var limitEx = Assert.Throws<ScriptRuntimeException>(() => shallowDag.Render(throwContext));
        StringAssert.Contains("LimitToString", limitEx!.Message);

        var cancelContext = new TemplateContext { CancellationToken = new CancellationToken(true) };
        Assert.Throws<ScriptAbortException>(() => Template.Parse("{{ {a: 1} | object.format '' }}").Render(cancelContext));
    }

    [Test]
    public void DirectScriptObjectToStringHandlesCyclesAndSharedReferences()
    {
        var cyclic = new ScriptObject();
        cyclic["a"] = cyclic;
        Assert.Throws<InvalidOperationException>(() => cyclic.ToString());
        Assert.Throws<InvalidOperationException>(() => cyclic.ToString(null, CultureInfo.InvariantCulture));

        var a = new ScriptObject();
        var b = new ScriptObject();
        a["b"] = b;
        b["a"] = a;
        Assert.Throws<InvalidOperationException>(() => a.ToString());

        var leaf = new ScriptObject { ["x"] = 1 };
        var root = new ScriptObject { ["a"] = leaf, ["b"] = leaf };
        Assert.AreEqual("{a: {x: 1}, b: {x: 1}}", root.ToString());
    }

    [Test]
    public void ObjectFormatPassesFormatOnlyToTheRequestedObject()
    {
        var context = new TemplateContext();
        var child = new DecoratedScriptObject { ["n"] = 1.5 };
        var value = new DecoratedScriptObject { ["child"] = child };
        var culture = context.CurrentCulture;
        Assert.AreEqual("label<{child: <{n: 1,5}>}>", ObjectFunctions.Format(context, default, value, "label", "fr-FR"));
        Assert.AreSame(culture, context.CurrentCulture);
        Assert.AreEqual("<{child: <{n: 1.5}>}>", context.ObjectToString(value));
    }

    [TestCase("{{ 255 | object.format 'X4' }}", "00FF")]
    [TestCase("{{ 1523 | object.format 'N2' 'en-US' }}", "1,523.00")]
    [TestCase("{{ {a: 1.5} | object.format '' 'fr-FR' }}", "{a: 1,5}")]
    [TestCase("{{ date.parse '2016/01/05' | object.format 'yyyy-MM-dd' }}", "2016-01-05")]
    public void ObjectFormatPreservesValidFormattingAndCulture(string script, string expected)
    {
        Assert.AreEqual(expected, Template.Parse(script).Render());
    }

    [TestCase("{{ o = {}; o.a = o; o | math.format '' }}")]
    [TestCase("{{ o = {}; for i in 1..25; o = {a: o, b: o}; end; o | math.format '' }}")]
    public void MathFormatOnCyclicOrDeepDagScriptObjectFailsCleanly(string script)
    {
        Assert.Throws<ScriptRuntimeException>(() => Template.Parse(script).Render());
    }

    [TestCase("{{ x = 1; for i in 1..1000; x = x >> -1048576; end }}")]
    [TestCase("{{ x = 1 << 1048576; x >> -1048576 }}")]
    [TestCase("{{ x = 1 << 1048576; x >> -64 }}")]
    [TestCase("{{ x = -1 << 1048576; x >> -64 }}")]
    public void BigIntegerNegativeRightShiftEnforcesMaxBitLength(string script)
    {
        var exception = Assert.Throws<ScriptRuntimeException>(() => Template.Parse(script).Render());
        StringAssert.Contains("exceeds the maximum supported integer magnitude", exception!.Message);
    }

    [Test]
    public void BigIntegerNegativeRightShiftExceedingMaxShiftAmountRejects()
    {
        var exception = Assert.Throws<ScriptRuntimeException>(() => Template.Parse("{{ 1 >> -1048577 }}").Render());
        StringAssert.Contains("Shift amount", exception!.Message);
    }

    [TestCase("{{ 1 >> -4 }}", "16")]
    [TestCase("{{ 16 << -2 }}", "4")]
    [TestCase("{{ (1 << 100) >> 50 == (1 << 50) }}", "true")]
    [TestCase("{{ (1 << 100) << -50 == (1 << 50) }}", "true")]
    [TestCase("{{ (1 << 100) >> -50 == (1 << 150) }}", "true")]
    [TestCase("{{ (0 >> -1048576) == 0 }}", "true")]
    [TestCase("{{ ((1 << 1048576) >> -63) > 0 }}", "true")]
    public void BigIntegerShiftsWithinLimitsWork(string script, string expected)
    {
        Assert.AreEqual(expected, Template.Parse(script).Render());
    }

    [TestCase("{{ date.format = '%c' * 10; x = date.now | string.size }}")]
    [TestCase("{{ date.format = '%c' * 10; date.now }}")]
    [TestCase("{{ date.parse '2016/01/05' ('%c' * 10) }}")]
    [TestCase("{{ date.parse_to_string '2016/01/05' '%Y' input_pattern: ('%c' * 10) }}")]
    public void DateTimeObjectToStringAndParseCustomFormatEnforceLimitToString(string script)
    {
        var context = new TemplateContext { LimitToString = 64, OutputLimit = 0 };
        var exception = Assert.Throws<ScriptRuntimeException>(() => Template.Parse(script).Render(context));
        StringAssert.Contains("LimitToString", exception!.Message);
    }

    [Test]
    public void DateTimeObjectToStringAndParseCustomFormatWorkWithinAndWithoutLimits()
    {
        var limitedContext = new TemplateContext { LimitToString = 20, OutputLimit = 0 };
        Assert.AreEqual("2016-01-05", Template.Parse("{{ date.format = '%Y-%m-%d'; date.parse '2016/01/05' '%Y/%m/%d' }}").Render(limitedContext));

        var unlimitedContext = new TemplateContext { LimitToString = 0, OutputLimit = 0 };
        Assert.AreEqual("20162016201620162016", Template.Parse("{{ date.format = '%Y' * 5; date.parse '2016/01/05' }}").Render(unlimitedContext));

        var cancelContext = new TemplateContext { CancellationToken = new CancellationToken(true) };
        Assert.Throws<ScriptAbortException>(() => Template.Parse("{{ date.parse '2016/01/05' '%Y/%m/%d' }}").Render(cancelContext));
    }

    [Test]
    public void HtmlStripDoesNotBacktrackCatastrophically()
    {
        var inputs = new[]
        {
            "<" + string.Concat(Enumerable.Repeat("=a", 1000)),
            "<" + string.Concat(Enumerable.Repeat("=a ", 1000)),
            "<" + string.Concat(Enumerable.Repeat("='a", 1000)),
        };

        var scribanTemplate = Template.Parse("{{ text | html.strip }}");
        var liquidTemplate = Template.ParseLiquid("{{ text | strip_html }}");

        foreach (var text in inputs)
        {
            var sw = Stopwatch.StartNew();
            var scribanResult = scribanTemplate.Render(new { text });
            sw.Stop();
            Assert.AreEqual(text, scribanResult);
            Assert.Less(sw.ElapsedMilliseconds, 1000);

            sw.Restart();
            var liquidContext = new LiquidTemplateContext();
            liquidContext.PushGlobal(new ScriptObject { ["text"] = text });
            var liquidResult = liquidTemplate.Render(liquidContext);
            sw.Stop();
            Assert.AreEqual(text, liquidResult);
            Assert.Less(sw.ElapsedMilliseconds, 1000);
        }
    }

    [TestCase("<p>Hello</p>", "Hello")]
    [TestCase("<a href=foo=bar>link</a>", "link")]
    [TestCase("<a title=\"x=y\">link</a>", "link")]
    [TestCase("<a title='x>y' data=1=2>link</a>", "link")]
    [TestCase("<a b= c>ok</a>", "ok")]
    [TestCase("<script>var x = 1 < 2;</script>ok", "ok")]
    [TestCase("<style>body { color: red; }</style>ok", "ok")]
    [TestCase("<!-- comment -->ok", "ok")]
    public void HtmlStripPreservesNormalTagStripping(string input, string expected)
    {
        var template = Template.Parse("{{ text | html.strip }}");
        Assert.AreEqual(expected, template.Render(new { text = input }));
    }

    private sealed class DecoratedScriptObject : ScriptObject
    {
        public override string ToString(string? format, IFormatProvider? formatProvider)
        {
            return format + "<" + base.ToString(format, formatProvider) + ">";
        }
    }

    private sealed class HostFormattingContext : TemplateContext
    {
        private int _depth;

        public override string? ObjectToString(object? value, bool nested = false)
        {
            // Fail safely rather than overflowing the process stack if the formatter re-enters.
            if (++_depth > 8) Assert.Fail("ObjectToString re-entered the host override.");
            try
            {
                return value is ScriptObject obj ? obj.ToString(null, this) : base.ObjectToString(value, nested);
            }
            finally
            {
                _depth--;
            }
        }
    }

    private sealed class CancellingList : ArrayList
    {
        private readonly CancellationTokenSource _cancellation;

        public CancellingList(CancellationTokenSource cancellation)
        {
            _cancellation = cancellation;
        }

        public override IEnumerator GetEnumerator()
        {
            _cancellation.Cancel();
            return base.GetEnumerator();
        }
    }

    private sealed class UnexpectedFormat : IFormattable
    {
        public string ToString(string? format, IFormatProvider? formatProvider)
        {
            Assert.Fail("Formatting continued after the string budget was exhausted.");
            return string.Empty;
        }
    }
}
