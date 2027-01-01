// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license. See license.txt file in the project root for full license information.

using NUnit.Framework;
using Scriban.Parsing;

namespace Scriban.Tests.LiquidTests;

public class CounterTests
{
    [TestCase("{% assign a = 10 %}{% increment a %}|{% increment a %}|{{ a }}", "0|1|10")]
    [TestCase("{% capture a %}word{% endcapture %}{% decrement a %}|{{ a }}|{% increment a %}", "-1|word|-1")]
    [TestCase("{% increment a %}|{% assign a = 1 %}{% increment a %}|{{ a }}", "0|1|1")]
    [TestCase("{% increment a %}|{% increment b %}|{% decrement a %}|{{ a }}|{{ b }}", "0|0|0|0|1")]
    public void SeparateCounterState(string input, string expected)
    {
        foreach (var convert in new[] { false, true })
        {
            var template = Template.ParseLiquid(input, parserOptions: new ParserOptions { LiquidFunctionsToScriban = convert });
            Assert.AreEqual(expected, template.Render(new LiquidTemplateContext()));
            Assert.AreEqual(expected, Template.Parse(template.ToText()).Render(new TemplateContext()));
        }
    }

    [Test]
    public void CountersResetWithContext()
    {
        var template = Template.ParseLiquid("{% increment a %}{{ a }}");
        var context = new LiquidTemplateContext { StrictVariables = true };
        Assert.AreEqual("01", template.Render(context));
        Assert.AreEqual("12", template.Render(context));
        context.Reset();
        Assert.AreEqual("01", template.Render(context));
    }
}
