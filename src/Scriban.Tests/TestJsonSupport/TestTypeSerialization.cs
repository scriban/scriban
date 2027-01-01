// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using Newtonsoft.Json.Linq;
using System;
using System.Globalization;
using System.Numerics;
using System.Text.Json;
using Scriban.Functions;
using Scriban.Runtime;

namespace Scriban.Tests.TestJsonSupport;

[TestFixture]
public class TestTypeSerialization {
    public static object[][] TestValues = [
        [(DateTime) new DateTime(2024, 08, 07, 15, 27, 0), "\"2024-08-07T15:27:00\""],
        [(TimeSpan) TimeSpan.FromTicks(123434563), "\"00:00:12.3434563\""],
        [(DateOnly) DateOnly.FromDateTime(new DateTime(2024, 08, 07)), "\"2024-08-07\""],
        [(DateTimeOffset) new DateTimeOffset(2024, 08, 07, 15, 27, 0, TimeSpan.FromHours(2)), "\"2024-08-07T15:27:00+02:00\""],
        [(byte) 255, "255"],
        [(char) 'R', "\"R\""],
        [(decimal) 99.99m, "99.99"],
        [(double) 99.99, "99.99"],
        [(float) 99.99f, "99.99"],
        [(Enum) StringSplitOptions.RemoveEmptyEntries, "1"],
        [(Guid) Guid.Parse("82865716-6e99-4ba9-9a12-3e8b2e3cd891"), "\"82865716-6e99-4ba9-9a12-3e8b2e3cd891\""],
        [(Uri) new Uri("/relative/url/?with=query", UriKind.Relative), "\"/relative/url/?with=query\""],
        [(BigInteger) BigInteger.Parse("99999999999999999999"), "99999999999999999999"],
        [(BigInteger) BigInteger.Parse("-99999999999999999999"), "-99999999999999999999"]
    ];

    [Test]
    public void BigIntegerChecksSignAndRemainingJsonBudget()
    {
        var context = new TemplateContext();
        context.PushCulture(CultureInfo.GetCultureInfo("fa-IR"));
        foreach (var number in new[] { BigInteger.Zero, BigInteger.Pow(10, 30) - 1, BigInteger.Pow(10, 30), -BigInteger.Pow(10, 30) })
        {
            var value = new ScriptArray { 1, new ScriptObject { ["x"] = number } };
            var expected = "[1,{\"x\":" + number.ToString(CultureInfo.InvariantCulture) + "}]";
            context.LimitToString = expected.Length;
            Assert.AreEqual(expected, ObjectFunctions.ToJson(context, value));
            context.LimitToString--;
            Assert.Throws<InvalidOperationException>(() => ObjectFunctions.ToJson(context, value));
            context.LimitToString = 0;
            Assert.AreEqual(expected, ObjectFunctions.ToJson(context, value));
        }
    }

    [Test]
    public void RejectsOversizedBigIntegerBeforeAllocatingDecimalText()
    {
        var context = new TemplateContext { LimitToString = 16 };
        var value = BigInteger.One << 200000;
        Assert.Throws<InvalidOperationException>(() => ObjectFunctions.ToJson(context, value));
        var before = GC.GetAllocatedBytesForCurrentThread();
        try
        {
            ObjectFunctions.ToJson(context, value);
            Assert.Fail("Expected a string limit error.");
        }
        catch (InvalidOperationException)
        {
            // The decimal string alone would require more than 120 KB.
            Assert.That(GC.GetAllocatedBytesForCurrentThread() - before, Is.LessThan(64000));
        }
    }

    [TestCaseSource(nameof(TestValues))]
    public void Can_serialize_special_types_and_structs_to_json(object modelValue, string expected)
    {
        var template = Template.Parse("{{ model | object.to_json }}");

        var model = new {
            model = modelValue
        };

        var result = template.Render(model);

        Console.WriteLine($"Result: {result}");
        Assert.AreEqual(expected, result);
    }

    [Test]
    public void JsonSerializer_produces_iso8601_with_trimmed_zeros()
    {
        var date = new DateTime(2024, 08, 07, 15, 27, 12, 234, DateTimeKind.Utc);

        var iso8601Result = date.ToString("O");
        Assert.AreEqual("2024-08-07T15:27:12.2340000Z", iso8601Result);

        var jsonResult = JsonSerializer.Serialize(date);
        Assert.AreEqual("\"2024-08-07T15:27:12.234Z\"", jsonResult);
    }
}