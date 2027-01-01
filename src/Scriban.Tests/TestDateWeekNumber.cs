// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System;
using System.Globalization;
using NUnit.Framework;
using Scriban.Runtime;

namespace Scriban.Tests;

public class TestDateWeekNumber
{
    [TestCase("2024-12-29", "52")]
    [TestCase("2024-12-30", "01")]
    [TestCase("2024-12-31", "01")]
    [TestCase("2025-01-01", "01")]
    [TestCase("2025-12-28", "52")]
    [TestCase("2025-12-29", "01")]
    [TestCase("2026-12-31", "53")]
    [TestCase("2027-01-03", "53")]
    [TestCase("2027-01-04", "01")]
    [TestCase("0001-01-01", "01")]
    [TestCase("9999-12-31", "52")]
    public void IsoWeekNumberAroundNewYear(string date, string expected)
    {
        Assert.AreEqual(expected, RenderWeek(Parse(date), CultureInfo.InvariantCulture));
    }

    [TestCase("fa-IR", "2024-12-30")]
    [TestCase("ar-SA", "2024-06-10")]
    public void KeepsNonGregorianCalendarWeeks(string name, string date)
    {
        var culture = CultureInfo.GetCultureInfo(name);
        var value = Parse(date);
        var week = culture.Calendar.GetWeekOfYear(value, CalendarWeekRule.FirstFourDayWeek, DayOfWeek.Monday);
        Assert.AreEqual(week.ToString("D2", culture), RenderWeek(value, culture));
    }

    [TestCase("en-US")]
    [TestCase("de-DE")]
    public void GregorianWeeksUseIsoYear(string name)
    {
        var culture = CultureInfo.GetCultureInfo(name);
        Assert.AreEqual("01", RenderWeek(Parse("2024-12-30"), culture));
        Assert.AreEqual("53", RenderWeek(Parse("2021-01-01"), culture));
    }

    [Test]
    public void IsoWeekNumberMatchesIsoWeek()
    {
        for (var date = new DateTime(2000, 1, 1); date.Year < 2029; date = date.AddDays(1))
        {
            var expected = ISOWeek.GetWeekOfYear(date).ToString("D2", CultureInfo.InvariantCulture);
            Assert.AreEqual(expected, RenderWeek(date, CultureInfo.InvariantCulture), date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        }
    }

    private static DateTime Parse(string date) => DateTime.ParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string RenderWeek(DateTime date, CultureInfo culture)
    {
        var context = new TemplateContext();
        context.PushCulture(culture);
        context.PushGlobal(new ScriptObject { ["x"] = date });
        return Template.Parse("{{ x | date.to_string '%V' }}").Render(context);
    }
}
