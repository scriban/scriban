// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using NUnit.Framework;
using Scriban.Parsing;

namespace Scriban.Tests;

public class TestDateFormatFlags
{
    [TestCase("%-d/%-m/%Y", "5/1/2016")]
    [TestCase("%-H:%-M:%-S", "0:7:0")]
    [TestCase("%-I %-l %-k %-e", "12 12 0 5")]
    [TestCase("%-j %-y %-U %-V", "5 16 1 1")]
    [TestCase("%_d|%_m|%_H|%_j", " 5| 1| 0|  5")]
    [TestCase("%0e|%0k|%0l", "05|00|12")]
    [TestCase("%^a %^B %^p", "TUE JANUARY AM")]
    [TestCase("%-b %-p %-L %-N %-D", "Jan AM 000 000000000 01/05/16")]
    [TestCase("%-", "%-")]
    [TestCase("%-q %^", "%-q %^")]
    [TestCase("%-%d", "%-05")]
    [TestCase("%-g%d", "%-g05")]
    public void Flags(string pattern, string expected)
    {
        TestParser.AssertTemplate(expected, "{{ date.parse '2016-01-05 00:07:00' | date.to_string '" + pattern + "' }}");
    }

    [Test]
    public void UpperCaseUsesTheCultureOfTheDate()
    {
        TestParser.AssertTemplate("5 JANVIER", "{{ date.parse '2016-01-05' | date.to_string '%-d %^B' 'fr-FR' }}");
    }

    [Test]
    public void LiquidDateFilter()
    {
        TestParser.AssertTemplate("January 5, 2016 at 9:07 AM", "{{ '2016-01-05 09:07:00' | date: '%B %-d, %Y at %-I:%M %p' }}", ScriptLang.Liquid);
    }

    [TestCase("%_d/%_m/%Y %_H:%_M:%_S", "2016-01-05 09:07:03")]
    [TestCase("%_e/%_m/%Y %_k:%_M:%_S", "2016-12-15 19:37:03")]
    public void SpacePaddedFieldsRoundTrip(string pattern, string text)
    {
        TestParser.AssertTemplate(text,
            "{{ value = date.parse '" + text + "' | date.to_string '" + pattern + "' 'en-GB'; " +
            "date.parse value '" + pattern + "' culture:'en-GB' | date.to_string '%Y-%m-%d %H:%M:%S' }}");
    }

    [TestCase("%d/%m/%Y")]
    [TestCase("%-d/%-m/%Y")]
    public void WithoutSpaceFlagParsingStaysStrict(string pattern)
    {
        TestParser.AssertTemplate("0001", "{{ date.parse ' 5/ 1/2016' '" + pattern + "' culture:'en-GB' | date.to_string '%Y' }}");
    }

    [TestCase("5/1/2016", "%-d/%-m/%Y")]
    [TestCase("05/01/2016", "%-d/%-m/%Y")]
    [TestCase("5 JAN 2016", "%-d %^b %Y")]
    public void Parse(string text, string pattern)
    {
        TestParser.AssertTemplate("2016-01-05", "{{ date.parse '" + text + "' '" + pattern + "' culture:'en-GB' | date.to_string '%Y-%m-%d' }}");
    }
}
