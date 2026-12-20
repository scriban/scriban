// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System;
using System.Net;
using System.Threading.Tasks;
using Scriban.Parsing;
using Scriban.Runtime;
using Scriban.Syntax;

namespace Scriban.Tests;

public class TestValueEncoder
{
    // The model exposes `name` with the value `<b>`, which `WebUtility.HtmlEncode` encodes to `&lt;b&gt;`.

    // The text of the template is written as-is, a value is encoded
    [TestCase("<p>{{ name }}</p>", "<p>&lt;b&gt;</p>")]
    [TestCase("{{ '<br>' }}", "&lt;br&gt;")]
    [TestCase("{{ 42 }}|{{ 1.5 }}|{{ true }}", "42|1.5|true")]
    [TestCase("{{ [name, 1] }}", "[&quot;&lt;b&gt;&quot;, 1]")]
    [TestCase("{{ item }}", "&lt;i&gt;")]
    [TestCase("{{ ret name }}", "&lt;b&gt;")]
    [TestCase("{{ tablerow x in [name] }}{{ x }}{{ end }}", "<tr class=\"row1\"><td class=\"col1\">&lt;b&gt;</td></tr>\n")]
    // A text already rendered by the template is not encoded again
    [TestCase("{{ capture x }}<i>{{ name }}</i>{{ end }}{{ x }}", "<i>&lt;b&gt;</i>")]
    [TestCase("{{ include 'part' }}", "<div>&lt;b&gt;</div>")]
    [TestCase("{{ x = include 'part' }}[{{ x }}]", "[<div>&lt;b&gt;</div>]")]
    [TestCase("{{ include_join ['part', 'part'] 'tpl:separator' }}", "<div>&lt;b&gt;</div><hr><div>&lt;b&gt;</div>")]
    [TestCase("{{ include_join ['part'] '' 'tpl:separator' 'tpl:separator' }}", "<hr><div>&lt;b&gt;</div><hr>")]
    [TestCase("{{ '<em>{{ name }}</em>' | object.eval_template }}", "<em>&lt;b&gt;</em>")]
    [TestCase("{{ func f }}<u>{{ $0 }}</u>{{ end }}{{ f name }}", "<u>&lt;b&gt;</u>")]
    [TestCase("{{ func w }}<s>{{ $$ }}</s>{{ end }}{{ wrap w }}{{ name }}{{ end }}", "<s>&lt;b&gt;</s>")]
    // A plain separator or delimiter of include_join is a value, even marked with string.raw: markup needs `tpl:`
    [TestCase("{{ include_join ['part', 'part'] '<br>' }}", "<div>&lt;b&gt;</div>&lt;br&gt;<div>&lt;b&gt;</div>")]
    [TestCase("{{ include_join ['part', 'part'] 1 name ('<p>' | string.raw) }}", "&lt;b&gt;<div>&lt;b&gt;</div>1<div>&lt;b&gt;</div>&lt;p&gt;")]
    [TestCase("{{ include_join [] ',' '<' '>' }}", "&lt;&gt;")]
    // A value that is already escaped is encoded again
    [TestCase("{{ name | html.escape }}", "&amp;lt;b&amp;gt;")]
    // A template or a custom function can opt out
    [TestCase("{{ name | string.raw }}", "<b>")]
    [TestCase("{{ name | html.escape | string.raw }}", "&lt;b&gt;")]
    [TestCase("{{ markup }}", "<hr>")]
    [TestCase("{{ name | html.escape | html.newline_to_br | string.raw }}", "&lt;b&gt;")]
    [TestCase("{{ direct name }}", "<b>")]
    [TestCase("{{ x = render }}[{{ x }}]", "[<div>&lt;b&gt;</div>]")]
    // A raw text is not a string and has no member, but functions and operators use its text.
    // The text they build is a regular value.
    [TestCase("{{ x = include 'part' }}{{ x | object.typeof }}|{{ x.text }}|{{ x | string.size }}|{{ x + '' | object.typeof }}", "object||20|string")]
    [TestCase("{{ capture x }}<i>{{ name }}</i>{{ end }}{{ x | object.typeof }}|{{ x + '' }}", "object|&lt;i&gt;&amp;lt;b&amp;gt;&lt;/i&gt;")]
    [TestCase("{{ x = include 'empty' }}{{ x.empty? }}|{{ x | object.default 'd' }}|{{ x == '' }}|{{ x | string.empty }}", "false||true|true")]
    [TestCase("{{ include 'part' | string.upcase }}", "&lt;DIV&gt;&amp;LT;B&amp;GT;&lt;/DIV&gt;")]
    [TestCase("{{ (name | string.raw) + (name | string.raw) }}", "&lt;b&gt;&lt;b&gt;")]
    [TestCase("{{ (name | string.raw) + 1 }}", "&lt;b&gt;1")]
    [TestCase("{{ '2' * (name | string.raw) }}", "&lt;b&gt;&lt;b&gt;")]
    [TestCase("{{ ('2' | string.raw) * name }}", "&lt;b&gt;&lt;b&gt;")]
    [TestCase("{{ (name | string.raw) == (name | string.raw) }}|{{ (name | string.raw) == name }}", "true|true")]
    // object.eval and object.eval_template unwrap ScriptRawString
    [TestCase("{{ include 'tpl' | object.eval_template }}", "&lt;b&gt;")]
    [TestCase("{{ capture x }}{{ '{{ name }}' }}{{ end }}{{ x | object.eval_template }}", "&lt;b&gt;")]
    [TestCase("{{ '<em>{{ name }}</em>' | string.raw | object.eval_template }}", "<em>&lt;b&gt;</em>")]
    [TestCase("{{ include 'num' | object.eval }}|{{ include 'num' | object.eval | object.typeof }}", "12|number")]
    [TestCase("{{ capture x }}12{{ end }}{{ x | object.eval }}|{{ x | object.eval | object.typeof }}", "12|number")]
    [TestCase("{{ '1 + 2' | string.raw | object.eval }}", "3")]
    // Array functions compare and sort ScriptRawString by its text while keeping it distinct from plain strings
    [TestCase("{{ x = include 'part' }}{{ y = include 'part' }}{{ x == y }}|{{ [x, y] | array.uniq | array.size }}|{{ [x] | array.contains y }}|{{ [x] | array.contains '<div>&lt;b&gt;</div>' }}", "true|1|true|false")]
    [TestCase("{{ ['<b>', ('<b>' | string.raw)] | array.uniq | array.size }}", "2")]
    [TestCase("{{ for v in [include 'part', include 'separator'] | array.sort }}{{ v }}{{ end }}", "<div>&lt;b&gt;</div><hr>")]
    [TestCase("{{ for v in [include 'separator', include 'part'] | array.sort }}{{ v }}{{ end }}", "<div>&lt;b&gt;</div><hr>")]
    // string.raw with non-string, raw, empty and null inputs
    [TestCase("{{ 42 | string.raw }}|{{ item | string.raw }}|{{ ('<b>' | string.raw) | string.raw }}|{{ '' | string.raw }}|{{ null | string.raw }}", "42|<i>|<b>||")]
    // Nested capture / include / eval_template
    [TestCase("{{ capture outer }}<section>{{ include 'part' }}</section>{{ end }}{{ outer }}", "<section><div>&lt;b&gt;</div></section>")]
    [TestCase("{{ include 'nested' }}", "<article><div>&lt;b&gt;</div></article>")]
    [TestCase("{{ capture x }}<p>{{ '<em>{{ name }}</em>' | object.eval_template }}</p>{{ end }}{{ x }}", "<p><em>&lt;b&gt;</em></p>")]
    // ScriptRawString exposes no members
    [TestCase("{{ x = include 'part' }}{{ x | object.keys | array.size }}", "0")]
    [TestCase("{{ name | string.raw | object.to_json }}", "{}")]
    public async Task ValueEncoderShouldEncodeValuesOnly(string text, string expected)
    {
        var template = Template.Parse(text);
        Assert.That(template.HasErrors, Is.False, template.Messages.ToString());

        TextAssert.AreEqual(expected, template.Render(CreateContext(WebUtility.HtmlEncode)));
        TextAssert.AreEqual(expected, await template.RenderAsync(CreateContext(WebUtility.HtmlEncode)));
    }

    [TestCase("<p>{{ name }}</p>", "<p><b></p>")]
    [TestCase("{{ include 'part' }}|{{ include 'part' | object.typeof }}", "<div><b></div>|string")]
    [TestCase("{{ include_join ['part', 'part'] '<br>' }}", "<div><b></div><br><div><b></div>")]
    [TestCase("{{ include_join ['part', 'part'] 1 name ('</ul>' | string.raw) }}", "<b><div><b></div>1<div><b></div></ul>")]
    [TestCase("{{ capture x }}<i>{{ name }}</i>{{ end }}{{ x | object.typeof }}|{{ x }}", "object|<i><b></i>")]
    [TestCase("{{ '<em>{{ name }}</em>' | object.eval_template | object.typeof }}", "string")]
    [TestCase("{{ name | string.raw }}|{{ name | string.raw | object.typeof }}", "<b>|string")]
    [TestCase("{{ null | string.raw }}", "")]
    [TestCase("{{ markup }}", "<hr>")]
    public async Task ValueEncoderShouldBeDisabledByDefault(string text, string expected)
    {
        Assert.That(new TemplateContext().ValueEncoder, Is.Null);

        var template = Template.Parse(text);
        Assert.That(template.HasErrors, Is.False, template.Messages.ToString());

        TextAssert.AreEqual(expected, template.Render(CreateContext(null)));
        TextAssert.AreEqual(expected, await template.RenderAsync(CreateContext(null)));
    }

    [Test]
    public async Task ValueEncoderShouldEncodeAwaitedValue()
    {
        var template = Template.Parse("<p>{{ fetch }}</p>");
        var context = CreateContext(WebUtility.HtmlEncode);
        ((ScriptObject)context.CurrentGlobal!).Import("fetch", new Func<Task<string>>(async () =>
        {
            await Task.Delay(1);
            return "<b>";
        }));

        TextAssert.AreEqual("<p>&lt;b&gt;</p>", await template.RenderAsync(context));
    }

    [TestCase("a{{ name }}b{{ 1 }}c{{ name | string.raw }}d{{ '' }}e{{ '' | string.raw }}f{{ 42 | string.raw }}", "a[<b>]b[1]c<b>d[]e" + "f42")]
    [TestCase("{{ include_join ['part', 'part'] ', ' }}", "<div>[<b>]</div>[, ]<div>[<b>]</div>")]
    [TestCase("{{ include_join ['part'] '' '' 'tpl:separator' }}", "<div>[<b>]</div><hr>")]
    [TestCase("{{ include_join [] ', ' }}|{{ include_join null ', ' }}|{{ include 'empty' }}", "||")]
    [TestCase("{{ include 'tpl' | object.eval_template }}", "[[<b>]]")]
    public async Task ValueEncoderShouldNotBeTiedToHtml(string text, string expected)
    {
        var template = Template.Parse(text);
        Assert.That(template.HasErrors, Is.False, template.Messages.ToString());

        TextAssert.AreEqual(expected, template.Render(CreateContext(value => $"[{value}]")));
        TextAssert.AreEqual(expected, await template.RenderAsync(CreateContext(value => $"[{value}]")));
    }

    [Test]
    public async Task ValueEncoderShouldNotEncodeAwaitedRawString()
    {
        var template = Template.Parse("<p>{{ fetch_raw }}</p>");
        var context = CreateContext(WebUtility.HtmlEncode);
        ((ScriptObject)context.CurrentGlobal!).Import("fetch_raw", new Func<Task<ScriptRawString>>(async () =>
        {
            await Task.Delay(1);
            return new ScriptRawString("<b>safe</b>");
        }));

        TextAssert.AreEqual("<p><b>safe</b></p>", await template.RenderAsync(context));
    }

    [Test]
    public void TextRenderedWithoutValueEncoderShouldBeEncoded()
    {
        // The capture stays in the globals: it was rendered when values were not encoded, so it is not a raw text
        var context = CreateContext(null);
        Template.Parse("{{ capture x }}<i>{{ name }}</i>{{ end }}{{ y = include 'part' }}{{ z = name | string.raw }}").Render(context);

        context.ValueEncoder = WebUtility.HtmlEncode;
        var result = Template.Parse("{{ x }}|{{ y }}|{{ z }}").Render(context);

        TextAssert.AreEqual("&lt;i&gt;&lt;b&gt;&lt;/i&gt;|&lt;div&gt;&lt;b&gt;&lt;/div&gt;|&lt;b&gt;", result);
    }

    [Test]
    public async Task ValueEncoderReturningNullShouldWriteNothing()
    {
        var template = Template.Parse("a{{ name }}b");

        TextAssert.AreEqual("ab", template.Render(CreateContext(_ => null)));
        TextAssert.AreEqual("ab", await template.RenderAsync(CreateContext(_ => null)));
    }

    [TestCase("{{ s = 'object.eval s' | string.raw; object.eval s }}")]
    [TestCase("{{ s = '{{ object.eval_template s }}' | string.raw; object.eval_template s }}")]
    public void RecursiveRawEvaluationShouldNotConsumeDepthAfterReset(string text)
    {
        var context = CreateContext(WebUtility.HtmlEncode);
        context.RecursiveLimit = 2;
        var template = Template.Parse(text);
        Assert.That(template.HasErrors, Is.False, template.Messages.ToString());

        var error = Assert.Throws<ScriptRuntimeException>(() => template.Render(context));
        Assert.That(error?.Message, Does.Contain("recursive depth limit"));

        context.Reset();
        // One function call and one evaluation should still fit.
        TextAssert.AreEqual("1", Template.Parse("{{ '1' | object.eval }}").Render(context));
    }

    [Test]
    public void ValueEncoderShouldBePreservedAcrossReset()
    {
        var template = Template.Parse("<p>{{ name }}</p>");
        var context = CreateContext(WebUtility.HtmlEncode);

        TextAssert.AreEqual("<p>&lt;b&gt;</p>", template.Render(context));

        context.Reset();
        Assert.That(context.ValueEncoder, Is.Not.Null);
        context.PushGlobal(new ScriptObject { ["name"] = "<i>" });

        TextAssert.AreEqual("<p>&lt;i&gt;</p>", template.Render(context));
    }

    [Test]
    public async Task ValueEncoderShouldEnforceOutputLimitWhenEncodingExpandsValue()
    {
        var template = Template.Parse("{{ name }}");

        // Truncate mode: "<<<" (3 chars) expands to "&lt;&lt;&lt;" (12 chars), exceeding OutputLimit 8
        var truncateSync = new TemplateContext
        {
            LimitToString = 100,
            OutputLimit = 8,
            OnOutputLimit = ScriptLimitBehavior.Truncate,
            ValueEncoder = WebUtility.HtmlEncode
        };
        truncateSync.PushGlobal(new ScriptObject { ["name"] = "<<<" });
        TextAssert.AreEqual("&lt;&lt;...", template.Render(truncateSync));

        var truncateAsync = new TemplateContext
        {
            LimitToString = 100,
            OutputLimit = 8,
            OnOutputLimit = ScriptLimitBehavior.Truncate,
            ValueEncoder = WebUtility.HtmlEncode
        };
        truncateAsync.PushGlobal(new ScriptObject { ["name"] = "<<<" });
        TextAssert.AreEqual("&lt;&lt;...", await template.RenderAsync(truncateAsync));

        // Throw mode: custom encoder expanding beyond OutputLimit throws in both Render and RenderAsync
        var throwSync = new TemplateContext
        {
            LimitToString = 100,
            OutputLimit = 8,
            OnOutputLimit = ScriptLimitBehavior.Throw,
            ValueEncoder = _ => new string('x', 50)
        };
        throwSync.PushGlobal(new ScriptObject { ["name"] = "a" });
        Assert.Throws<ScriptRuntimeException>(() => template.Render(throwSync));

        var throwAsync = new TemplateContext
        {
            LimitToString = 100,
            OutputLimit = 8,
            OnOutputLimit = ScriptLimitBehavior.Throw,
            ValueEncoder = _ => new string('x', 50)
        };
        throwAsync.PushGlobal(new ScriptObject { ["name"] = "a" });
        Assert.ThrowsAsync<ScriptRuntimeException>(async () => await template.RenderAsync(throwAsync));
    }

    [TestCase("{{ x = include_join ['empty', 'empty', 'empty'] '<>' }}")]
    [TestCase("{{ x = include_join ['empty'] '' '<>' '<>' }}")]
    public void IncludeJoinShouldBoundEncodedTextBeforeWriting(string text)
    {
        var template = Template.Parse(text);
        Assert.That(template.HasErrors, Is.False, template.Messages.ToString());

        // Each encoded component fits, but the join exceeds the limit even when only assigned.
        var context = CreateContext(WebUtility.HtmlEncode);
        context.LimitToString = 12;
        context.OutputLimit = 0;
        var sync = Assert.Throws<ScriptRuntimeException>(() => template.Render(context));
        Assert.That(sync?.Message, Does.Contain("LimitToString"));
        var asyncError = Assert.ThrowsAsync<ScriptRuntimeException>(async () => await template.RenderAsync(context));
        Assert.That(asyncError?.Message, Does.Contain("LimitToString"));
    }

    [Test]
    public void ValueEncoderShouldRespectLimitToStringBeforeEncoding()
    {
        var encoderCalled = false;
        var context = new TemplateContext
        {
            LimitToString = 5,
            OutputLimit = 100,
            OnStringLimit = ScriptLimitBehavior.Throw,
            ValueEncoder = value =>
            {
                encoderCalled = true;
                return WebUtility.HtmlEncode(value);
            }
        };
        context.PushGlobal(new ScriptObject { ["name"] = "<<<<<<" });

        Assert.Throws<ScriptRuntimeException>(() => Template.Parse("{{ name }}").Render(context));
        Assert.That(encoderCalled, Is.False);
    }

    [Test]
    public void ValueEncoderShouldNotApplyToEvaluate()
    {
        Assert.That(Template.Evaluate("name", CreateContext(WebUtility.HtmlEncode)), Is.EqualTo("<b>"));
    }

    [Test]
    public async Task ValueEncoderShouldApplyToLiquidTemplates()
    {
        var template = Template.ParseLiquid("<p>{{ name }}</p>{% capture x %}<i>{{ name }}</i>{% endcapture %}{{ x }}{% include 'part' %}|{{ name | escape }}|{{ name | string.raw }}");
        Assert.That(template.HasErrors, Is.False, template.Messages.ToString());

        var syncContext = new LiquidTemplateContext { TemplateLoader = new Loader(), ValueEncoder = WebUtility.HtmlEncode };
        syncContext.PushGlobal(new ScriptObject { ["name"] = "<b>" });
        TextAssert.AreEqual("<p>&lt;b&gt;</p><i>&lt;b&gt;</i><div>&lt;b&gt;</div>|&amp;lt;b&amp;gt;|<b>", template.Render(syncContext));

        var asyncContext = new LiquidTemplateContext { TemplateLoader = new Loader(), ValueEncoder = WebUtility.HtmlEncode };
        asyncContext.PushGlobal(new ScriptObject { ["name"] = "<b>" });
        TextAssert.AreEqual("<p>&lt;b&gt;</p><i>&lt;b&gt;</i><div>&lt;b&gt;</div>|&amp;lt;b&amp;gt;|<b>", await template.RenderAsync(asyncContext));
    }

    [Test]
    public void ScriptRawStringShouldExposeItsTextAndValueSemantics()
    {
        var raw = new ScriptRawString("<b>");
        var same = new ScriptRawString("<b>");
        var other = new ScriptRawString("<i>");

        Assert.That(raw.Text, Is.EqualTo("<b>"));
        Assert.That(raw.ToString(), Is.EqualTo("<b>"));
        Assert.That(raw.Equals(same), Is.True);
        Assert.That(raw.Equals((object)same), Is.True);
        Assert.That(raw.GetHashCode(), Is.EqualTo(same.GetHashCode()));
        Assert.That(raw.Equals(other), Is.False);
        Assert.That(raw.Equals((object)"<b>"), Is.False);
        Assert.That(raw.CompareTo(same), Is.EqualTo(0));
        Assert.That(raw.CompareTo(other), Is.LessThan(0));
        Assert.That(other.CompareTo(raw), Is.GreaterThan(0));
        Assert.That(raw.CompareTo(null), Is.GreaterThan(0));
        Assert.That(((IComparable)raw).CompareTo(null), Is.GreaterThan(0));
        Assert.That(((IComparable)raw).CompareTo(same), Is.EqualTo(0));
        Assert.Throws<ArgumentException>(() => ((IComparable)raw).CompareTo("<b>"));
        Assert.That(raw.Equals((ScriptRawString?)null), Is.False);
        Assert.That(same.Equals((object?)null), Is.False);
        Assert.Throws<ArgumentNullException>(() => _ = new ScriptRawString(null!));
        Assert.Throws<ArgumentNullException>(() => Functions.StringFunctions.Raw(null!, "<b>"));
    }

    private static TemplateContext CreateContext(Func<string, string?>? encoder)
    {
        var globals = new ScriptObject
        {
            ["name"] = "<b>",
            ["item"] = new Item(),
        };
        globals.Import("markup", new Func<ScriptRawString>(() => new ScriptRawString("<hr>")));
        // A custom function that writes a text by itself, instead of returning a value
        globals.Import("direct", new Action<TemplateContext, string>((context, text) => context.Write(text)));
        // A custom function that renders a template with the context of its caller, so with the same encoder
        globals.Import("render", new Func<TemplateContext, ScriptRawString>(context =>
            new ScriptRawString(context.RenderTemplate(Template.Parse("<div>{{ name }}</div>"), new ScriptArray(), null))));

        var context = new TemplateContext { TemplateLoader = new Loader(), ValueEncoder = encoder, NewLine = "\n" };
        context.PushGlobal(globals);
        return context;
    }

    private sealed class Item
    {
        public override string ToString() => "<i>";
    }

    private sealed class Loader : ITemplateLoader
    {
        public string GetPath(TemplateContext context, SourceSpan callerSpan, string templateName) => templateName;

        public string Load(TemplateContext context, SourceSpan callerSpan, string templatePath)
        {
            return templatePath switch
            {
                "separator" => "<hr>",
                "empty" => string.Empty,
                "tpl" => "{{ '{{ name }}' }}",
                "num" => "12",
                "nested" => "<article>{{ include 'part' }}</article>",
                _ => "<div>{{ name }}</div>",
            };
        }

        public ValueTask<string?> LoadAsync(TemplateContext context, SourceSpan callerSpan, string templatePath)
        {
            return new ValueTask<string?>(Load(context, callerSpan, templatePath));
        }
    }
}
