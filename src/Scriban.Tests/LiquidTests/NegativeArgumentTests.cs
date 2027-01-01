// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license. See license.txt file in the project root for full license information.

using NUnit.Framework;
using Scriban.Parsing;
using Scriban.Syntax;

namespace Scriban.Tests.LiquidTests;

public class NegativeArgumentTests
{
    [TestCase(true)]
    [TestCase(false)]
    public void SignedFilterArguments(bool convert)
    {
        var template = Template.ParseLiquid("{{ 200 | minus: -1 }}|{{ -150 | round: -2 }}|{{ 'Liquid' | slice: -3, 2 }}|{{ 'abcdef' | slice: -7, 3 }}",
            parserOptions: new ParserOptions { LiquidFunctionsToScriban = convert });
        Assert.AreEqual("201|-200|ui|", template.Render());
        Assert.AreEqual("201|-200|ui|", Template.Parse(template.ToText()).Render(new LiquidTemplateContext()));
    }

    [Test]
    public void NativeRoundingAndSlicingAreUnchanged()
    {
        Assert.Throws<ScriptRuntimeException>(() => Template.Parse("{{ 25 | math.round (-1) }}").Render());
        Assert.AreEqual("ab", Template.Parse("{{ 'abcdef' | string.slice1 (-7) 3 }}").Render());
    }
}
