// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using NUnit.Framework;
using Scriban.Functions;
using Scriban.Parsing;
using Scriban.Runtime;
using Scriban.Syntax;

namespace Scriban.Tests
{
    public class TestFunctions
    {
        public class Arrays
        {
            [Test]
            public void TestOffset()
            {
                Assert.Null(ArrayFunctions.Offset(null, 0));
            }

            [Test]
            public void TestLimit()
            {
                Assert.Null(ArrayFunctions.Limit(null, 0));
            }

            [Test]
            public void TestSortNoError()
            {
                TestParser.AssertTemplate("true", "{{ [1,2] || array.sort }}");
            }

            [Test]
            public void TestSortMixedNumberTypes()
            {
                var context = new TemplateContext();
                var items = new ScriptArray { 3, 1.5, 2L, (decimal)0.5 };

                var sorted = ArrayFunctions.Sort(context, new SourceSpan(), items).Cast<object>().ToArray();

                Assert.That(sorted, Is.EqualTo(new object[] { (decimal)0.5, 1.5, 2L, 3 }));
            }

            [Test]
            public void TestSortMixedNumberTypesByMember()
            {
                var context = new TemplateContext();
                var items = new ScriptArray
                {
                    new ScriptObject { { "name", "int" }, { "key", 3 } },
                    new ScriptObject { { "name", "double" }, { "key", 1.5 } },
                    new ScriptObject { { "name", "long" }, { "key", 2L } },
                };

                var sorted = ArrayFunctions.Sort(context, new SourceSpan(), items, "key");
                var orderedNames = sorted.Cast<ScriptObject>().Select(item => item["name"]?.ToString()).ToArray();

                Assert.That(orderedNames, Is.EqualTo(new[] { "double", "long", "int" }));
            }

            [Test]
            public void TestSortComparerOrdersNaNFirst()
            {
                var comparer = ArrayFunctions.SortComparer.Instance;

                Assert.That(comparer.Compare(double.NaN, 1), Is.LessThan(0));
                Assert.That(comparer.Compare(double.NaN, 1.0), Is.LessThan(0));
                Assert.That(comparer.Compare(double.NaN, (decimal)1), Is.LessThan(0));
                Assert.That(comparer.Compare(float.NaN, 1L), Is.LessThan(0));
                Assert.That(comparer.Compare(1, double.NaN), Is.GreaterThan(0));
                Assert.That(comparer.Compare(double.NaN, float.NaN), Is.Zero);
                Assert.That(comparer.Compare(double.NaN, double.NegativeInfinity), Is.LessThan(0));
                Assert.That(comparer.Compare(-0.0, 0), Is.Zero);
                Assert.That(comparer.Compare(-0.0m, 0.0), Is.Zero);
            }

            [Test]
            public void TestSortComparerKeepsIntegerPrecisionAgainstDouble()
            {
                var comparer = ArrayFunctions.SortComparer.Instance;

                Assert.That(comparer.Compare(0.1m, 0.1), Is.LessThan(0));
                Assert.That(comparer.Compare(9007199254740993L, 9007199254740992d), Is.GreaterThan(0));
                Assert.That(comparer.Compare(9007199254740992d, 9007199254740992L), Is.Zero);
                Assert.That(comparer.Compare(9007199254740993L, 9007199254740992L), Is.GreaterThan(0));
                Assert.That(comparer.Compare(ulong.MaxValue, (double)ulong.MaxValue), Is.LessThan(0));
                Assert.That(comparer.Compare(BigInteger.Pow(10, 40), 1e40), Is.LessThan(0));
                Assert.That(comparer.Compare(BigInteger.Parse("10000000000000000303786028427003666890752"), 1e40), Is.Zero);
            }

            [Test]
            public void TestSortComparerIsATotalOrder()
            {
                var comparer = ArrayFunctions.SortComparer.Instance;
                var values = new object[]
                {
                    double.NaN, float.NaN,
                    double.NegativeInfinity, float.NegativeInfinity,
                    double.PositiveInfinity, float.PositiveInfinity,
                    -1, -1L, -1.0, (decimal)-1, new BigInteger(-1),
                    0, 0.0, -0.0, (decimal)0, BigInteger.Zero, (byte)0,
                    1, 1L, 1.0f, 1.0, 1.00m, new BigInteger(1),
                    0.5, 0.5m, 0.1, 0.1m,
                    double.Epsilon, -double.Epsilon, float.Epsilon,
                    9007199254740992L, 9007199254740992d, 9007199254740993L,
                    ulong.MaxValue, (double)ulong.MaxValue, new BigInteger(ulong.MaxValue),
                    decimal.MaxValue, BigInteger.Pow(10, 40), 1e40,
                };

                foreach (var x in values)
                {
                    Assert.That(comparer.Compare(x, x), Is.Zero, $"{Describe(x)} must compare equal to itself.");

                    foreach (var y in values)
                    {
                        if (System.Math.Sign(comparer.Compare(x, y)) != -System.Math.Sign(comparer.Compare(y, x)))
                        {
                            Assert.Fail($"{Describe(x)} vs {Describe(y)} is not antisymmetric.");
                        }
                    }
                }

                foreach (var x in values)
                {
                    foreach (var y in values)
                    {
                        var xy = System.Math.Sign(comparer.Compare(x, y));
                        foreach (var z in values)
                        {
                            var yz = System.Math.Sign(comparer.Compare(y, z));
                            var xz = System.Math.Sign(comparer.Compare(x, z));
                            if (xy == 0 && xz != yz)
                            {
                                Assert.Fail($"{Describe(x)}, {Describe(y)}, {Describe(z)} are not transitive.");
                            }
                            else if (xy != 0 && (yz == 0 || yz == xy) && xz != xy)
                            {
                                Assert.Fail($"{Describe(x)}, {Describe(y)}, {Describe(z)} are not transitive.");
                            }
                        }
                    }
                }
            }

            private static string Describe(object value) => $"{value.GetType().Name}({value})";

            [Test]
            public void TestSortOrdersNaNBeforeNumbers()
            {
                var context = new TemplateContext();
                var items = new ScriptArray { 1, double.NaN, 0.5 };

                var sorted = ArrayFunctions.Sort(context, new SourceSpan(), items).Cast<object>().ToArray();

                Assert.That(sorted, Is.EqualTo(new object[] { double.NaN, 0.5, 1 }));
            }

            [Test]
            public void TestSortOrdersInfinitiesAcrossNumberTypes()
            {
                var context = new TemplateContext();
                var items = new ScriptArray { double.PositiveInfinity, 0, float.NegativeInfinity, new BigInteger(long.MaxValue) };

                var sorted = ArrayFunctions.Sort(context, new SourceSpan(), items).Cast<object>().ToArray();

                Assert.That(sorted, Is.EqualTo(new object[] { float.NegativeInfinity, 0, new BigInteger(long.MaxValue), double.PositiveInfinity }));
            }

            [Test]
            public void TestSortKeepsIntegerPrecisionAgainstDouble()
            {
                var context = new TemplateContext();
                var items = new ScriptArray { 9007199254740993L, 9007199254740992d, 9007199254740992L };

                var sorted = ArrayFunctions.Sort(context, new SourceSpan(), items).Cast<object>().ToArray();

                Assert.That(sorted.Select(item => item.GetType()).ToArray(), Is.EqualTo(new[] { typeof(double), typeof(long), typeof(long) }));
                Assert.That(sorted[2], Is.EqualTo(9007199254740993L));
            }

            [Test]
            public void TestSortIsStableAcrossChainedSorts()
            {
                var context = new TemplateContext();
                var items = new ScriptArray
                {
                    new ScriptObject { { "name", "00" }, { "key", 1 } },
                    new ScriptObject { { "name", "01" }, { "key", 2 } },
                    new ScriptObject { { "name", "02" }, { "key", 3 } },
                    new ScriptObject { { "name", "03" }, { "key", 2 } },
                    new ScriptObject { { "name", "04" }, { "key", 1 } },
                    new ScriptObject { { "name", "05" }, { "key", 0 } },
                    new ScriptObject { { "name", "06" }, { "key", 3 } },
                    new ScriptObject { { "name", "07" }, { "key", 1 } },
                    new ScriptObject { { "name", "08" }, { "key", 2 } },
                    new ScriptObject { { "name", "09" }, { "key", 2 } },
                    new ScriptObject { { "name", "10" }, { "key", 1 } },
                    new ScriptObject { { "name", "11" }, { "key", 0 } },
                    new ScriptObject { { "name", "12" }, { "key", 0 } },
                    new ScriptObject { { "name", "13" }, { "key", 0 } },
                    new ScriptObject { { "name", "14" }, { "key", 2 } },
                    new ScriptObject { { "name", "15" }, { "key", 3 } },
                    new ScriptObject { { "name", "16" }, { "key", 1 } },
                };

                var sortedByName = ArrayFunctions.Sort(context, new SourceSpan(), items, "name") ?? throw new AssertionException("Expected a sorted array.");
                var sortedByKey = ArrayFunctions.Sort(context, new SourceSpan(), sortedByName, "key") ?? throw new AssertionException("Expected a sorted array.");
                var orderedNames = sortedByKey.Cast<ScriptObject>().Select(item => item["name"]?.ToString() ?? throw new AssertionException("Expected a name value.")).ToArray();

                Assert.That(orderedNames, Is.EqualTo(new[]
                {
                    "05", "11", "12", "13",
                    "00", "04", "07", "10", "16",
                    "01", "03", "08", "09", "14",
                    "02", "06", "15",
                }));
            }

            [Test]
            public void TestSortFallsBackToNestedMemberPath()
            {
                var context = new TemplateContext();
                var lines = new ScriptArray
                {
                    new ScriptObject
                    {
                        { "department", "food" },
                        { "product", new ScriptObject { { "name", "celery" } } },
                    },
                    new ScriptObject
                    {
                        { "department", "pets" },
                        { "product", new ScriptObject { { "name", "dog" } } },
                    },
                    new ScriptObject
                    {
                        { "department", "bakery" },
                        { "product", new ScriptObject { { "name", "bread" } } },
                    },
                };

                var sorted = ArrayFunctions.Sort(context, new SourceSpan(), lines, "product.name") ?? throw new AssertionException("Expected a sorted array.");
                var orderedDepartments = sorted.Cast<ScriptObject>().Select(item => item["department"]?.ToString() ?? throw new AssertionException("Expected a department value.")).ToArray();

                Assert.That(orderedDepartments, Is.EqualTo(new[] { "bakery", "food", "pets" }));
            }

            [Test]
            public void TestSortPrefersExactDottedMemberOverNestedPath()
            {
                var context = new TemplateContext();
                var lines = new ScriptArray
                {
                    new ScriptObject
                    {
                        { "department", "food" },
                        { "product.name", "celery" },
                        { "product", new ScriptObject { { "name", "sedano" } } },
                    },
                    new ScriptObject
                    {
                        { "department", "pets" },
                        { "product.name", "dog" },
                        { "product", new ScriptObject { { "name", "cane" } } },
                    },
                };

                var sorted = ArrayFunctions.Sort(context, new SourceSpan(), lines, "product.name") ?? throw new AssertionException("Expected a sorted array.");
                var orderedDepartments = sorted.Cast<ScriptObject>().Select(item => item["department"]?.ToString() ?? throw new AssertionException("Expected a department value.")).ToArray();

                Assert.That(orderedDepartments, Is.EqualTo(new[] { "food", "pets" }));
            }

            [Test]
            public void TestContains()
            {
                var mixed = new object[] { "hi", 1, TestEnum.First };
                Assert.True(ArrayFunctions.Contains(mixed, "hi"));
                Assert.True(ArrayFunctions.Contains(mixed, 1));
                Assert.True(ArrayFunctions.Contains(mixed, TestEnum.First));
                Assert.True(ArrayFunctions.Contains(mixed, "First"));
                Assert.True(ArrayFunctions.Contains(mixed, 100));
                Assert.False(ArrayFunctions.Contains(mixed, TestEnum.Second));
                Assert.False(ArrayFunctions.Contains(mixed, 101));
                Assert.False(ArrayFunctions.Contains(mixed, "Third"));
                Assert.False(ArrayFunctions.Contains(null, 1));
                TestParser.AssertTemplate("true", "{{ value | array.contains 'First' }}", model: new ObjectModel { Value = mixed });
                TestParser.AssertTemplate("true", "{{ value | array.contains 100 }}", model: new ObjectModel { Value = mixed });
                TestParser.AssertTemplate("false", "{{ value | array.contains 'Second' }}", model: new ObjectModel { Value = mixed });
                TestParser.AssertTemplate("false", "{{ value | array.contains 101 }}", model: new ObjectModel { Value = mixed });
                TestParser.AssertTemplate("false", "{{ value | array.contains 'Third' }}", model: new ObjectModel { Value = mixed });
                TestParser.AssertTemplate("false", "{{ null | array.contains 100 }}");
            }

            [TestCase("{{ longs | array.contains 2 }}", "true")]
            [TestCase("{{ longs | array.contains 4 }}", "false")]
            [TestCase("{{ longs | array.contains 2.5 }}", "false")]
            [TestCase("{{ longs | array.contains '2' }}", "false")]
            [TestCase("{{ longs | array.contains true }}", "false")]
            [TestCase("{{ decimals | array.contains 2.5 }}", "true")]
            [TestCase("{{ decimals | array.contains 1 }}", "true")]
            [TestCase("{{ [1, 2] | array.contains id }}", "true")]
            [TestCase("{{ [1, 2] | array.contains 2.0 }}", "true")]
            [TestCase("{{ [9007199254740993] | array.contains 9007199254740992.0 }}", "false")]
            public void TestContainsNumbersOfDifferentTypes(string template, string expected)
            {
                var model = new { longs = new List<long> { 1, 2, 3 }, decimals = new[] { 1m, 2.5m }, id = 2L };

                Assert.AreEqual(expected, Template.Parse(template).Render(model));
            }

            [Test]
            public void TestContainsNumbersWithoutContext()
            {
                Assert.True(ArrayFunctions.Contains(new List<long> { 1, 2 }, 2));
                Assert.False(ArrayFunctions.Contains(new List<long> { 1, 2 }, 3));
                Assert.False(ArrayFunctions.Contains(new List<long> { 1, 2 }, "2"));
            }

            class ObjectModel
            {
                public object[]? Value { get; set; }
            }

            enum TestEnum : int
            {
                First = 100,
                Second = 101
            }
        }

        public class Strings
        {
            [Test]
            public void TestSliceError()
            {
                TestParser.AssertTemplate("text(1,16) : error : Invalid number of arguments `0` passed to `string.slice` while expecting `2` arguments", "{{ string.slice }}");
            }

            [Test]
            public void TestSliceAtError()
            {
                TestParser.AssertTemplate("text(1,17) : error : Invalid number of arguments `0` passed to `string.slice1` while expecting `2` arguments", "{{ string.slice1 }}");
            }

            [TestCase(-4, "test")]
            [TestCase(-5, "")]
            [TestCase(-6, "")]
            [TestCase(-7, "")]
            [TestCase(-10, "")]
            [TestCase(int.MinValue, "")]
            public void TestSliceNegativeStartWithoutLength(int start, string expected)
            {
                Assert.That(StringFunctions.Slice("test", start), Is.EqualTo(expected));
                TestParser.AssertTemplate($"[{expected}]", $"[{{{{ 'test' | string.slice ({start}) }}}}]");
            }

            [TestCase(1, -1)]
            [TestCase(0, -4)]
            [TestCase(-2, -1)]
            [TestCase(1, 0)]
            [TestCase(0, 0)]
            [TestCase(-4, 0)]
            [TestCase(-5, 0)]
            [TestCase(0, int.MinValue)]
            [TestCase(int.MinValue, int.MinValue)]
            public void TestSliceNonPositiveLength(int start, int length)
            {
                Assert.That(StringFunctions.Slice("test", start, length), Is.EqualTo(string.Empty));
                Assert.That(StringFunctions.Slice1("test", start, length), Is.EqualTo(string.Empty));
                TestParser.AssertTemplate("[]", $"[{{{{ 'test' | string.slice ({start}) ({length}) }}}}]");
                TestParser.AssertTemplate("[]", $"[{{{{ 'test' | string.slice1 ({start}) ({length}) }}}}]");
            }

            [TestCase(0, int.MaxValue, "test")]
            [TestCase(1, int.MaxValue, "est")]
            [TestCase(3, int.MaxValue, "t")]
            [TestCase(4, int.MaxValue, "")]
            [TestCase(-2, int.MaxValue, "st")]
            [TestCase(-5, int.MaxValue, "test")]
            [TestCase(int.MinValue, int.MaxValue, "tes")]
            [TestCase(int.MinValue, 1, "")]
            [TestCase(int.MaxValue, 1, "")]
            [TestCase(int.MaxValue, int.MaxValue, "")]
            public void TestSliceOverflowAndBoundaryArguments(int start, int length, string expected)
            {
                Assert.That(StringFunctions.Slice("test", start, length), Is.EqualTo(expected));
                Assert.That(StringFunctions.Slice1("test", start, length), Is.EqualTo(expected));
            }

            [Test]
            public void TestSliceEmptyAndNullAndExplicitNullLength()
            {
                Assert.That(StringFunctions.Slice(null, 0), Is.EqualTo(string.Empty));
                Assert.That(StringFunctions.Slice(null, -1, 2), Is.EqualTo(string.Empty));
                Assert.That(StringFunctions.Slice(string.Empty, 0), Is.EqualTo(string.Empty));
                Assert.That(StringFunctions.Slice(string.Empty, -1), Is.EqualTo(string.Empty));
                Assert.That(StringFunctions.Slice(string.Empty, 0, 1), Is.EqualTo(string.Empty));
                Assert.That(StringFunctions.Slice1(null, 0), Is.EqualTo(string.Empty));
                Assert.That(StringFunctions.Slice1(string.Empty, 0), Is.EqualTo(string.Empty));
                Assert.That(StringFunctions.Slice1("test", int.MinValue), Is.EqualTo(string.Empty));
                TestParser.AssertTemplate("[est]", "[{{ 'test' | string.slice 1 null }}]");
                TestParser.AssertTemplate("[]", "[{{ 'test' | string.slice (-5) null }}]");
            }

            [TestCase("tr-TR")]
            [TestCase("az-Latn-AZ")]
            [TestCase("en-US")]
            [TestCase("")]
            public void TestCapitalizeIsCultureInvariant(string cultureName)
            {
                var previousCulture = CultureInfo.CurrentCulture;
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
                try
                {
                    // char.ToUpper('i') is 'İ' in the Turkish and Azerbaijani cultures; char.ToUpperInvariant leaves
                    // the dotless 'ı' unchanged, and with NLS (DOTNET_SYSTEM_GLOBALIZATION_USENLS=1) also 'ς' and 'ſ'.
                    Assert.That(StringFunctions.Capitalize("is"), Is.EqualTo("Is"));
                    Assert.That(StringFunctions.Capitalize("ılık"), Is.EqualTo("Ilık"));
                    Assert.That(StringFunctions.Capitalize("ſs"), Is.EqualTo("Ss"));
                    Assert.That(StringFunctions.Capitalizewords("this is easy"), Is.EqualTo("This Is Easy"));
                    Assert.That(StringFunctions.Capitalizewords("ılık ışık"), Is.EqualTo("Ilık Işık"));
                    Assert.That(StringFunctions.Capitalizewords("ςs ſs"), Is.EqualTo("Σs Ss"));
                }
                finally
                {
                    CultureInfo.CurrentCulture = previousCulture;
                }
            }

            [TestCase("da-DK")]
            [TestCase("cs-CZ")]
            [TestCase("en-US")]
            [TestCase("")]
            public void TestStartsWithAndEndsWithAreOrdinal(string cultureName)
            {
                var previousCulture = CultureInfo.CurrentCulture;
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
                try
                {
                    // With ICU, "aa" is a single letter in Danish and "ch" in Czech, and "\0" is ignored by culture comparisons.
                    Assert.That(StringFunctions.StartsWith("Aarhus", "A"), Is.True);
                    Assert.That(StringFunctions.StartsWith("chata", "c"), Is.True);
                    Assert.That(StringFunctions.EndsWith("Saab", "aab"), Is.True);
                    Assert.That(StringFunctions.EndsWith("Bach", "c"), Is.False);
                    Assert.That(StringFunctions.EndsWith("abc", "\0"), Is.False);
                    Assert.That(StringFunctions.StartsWith("abc", "\0a"), Is.False);
                    Assert.That(StringFunctions.StartsWith("abc", "A"), Is.False);
                }
                finally
                {
                    CultureInfo.CurrentCulture = previousCulture;
                }
            }

            [Test]
            public void TestNullFriendlyStringFunctionsDoNotRejectNullArguments()
            {
                Assert.That(Render("{{ null | string.capitalize }}"), Is.EqualTo(StringFunctions.Capitalize(null)));
                Assert.That(Render("{{ null | string.empty }}"), Is.EqualTo(ToTemplateBoolean(StringFunctions.Empty(null))));
                Assert.That(Render("{{ null | string.whitespace }}"), Is.EqualTo(ToTemplateBoolean(StringFunctions.Whitespace(null))));
                Assert.That(Render("{{ null | string.equals_ignore_case null }}"), Is.EqualTo(ToTemplateBoolean(StringFunctions.EqualsIgnoreCase(null, null))));
                Assert.That(Render("{{ null | string.md5 }}"), Is.EqualTo(StringFunctions.Md5(null)));
                Assert.That(Render("{{ null | string.sha1 }}"), Is.EqualTo(StringFunctions.Sha1(null)));
                Assert.That(Render("{{ null | string.sha256 }}"), Is.EqualTo(StringFunctions.Sha256(null)));
                Assert.That(Render("{{ null | string.sha512 }}"), Is.EqualTo(StringFunctions.Sha512(null)));
                Assert.That(Render("{{ null | string.hmac_sha1 null }}"), Is.EqualTo(StringFunctions.HmacSha1(null, null)));
                Assert.That(Render("{{ null | string.hmac_sha256 null }}"), Is.EqualTo(StringFunctions.HmacSha256(null, null)));
                Assert.That(Render("{{ null | string.hmac_sha512 null }}"), Is.EqualTo(StringFunctions.HmacSha512(null, null)));
                Assert.That(Render("{{ null | string.pad_left 3 }}"), Is.EqualTo(StringFunctions.PadLeft(null, 3)));
                Assert.That(Render("{{ null | string.pad_right 3 }}"), Is.EqualTo(StringFunctions.PadRight(null, 3)));
                Assert.That(Render("{{ null | string.base64_encode }}"), Is.EqualTo(StringFunctions.Base64Encode(null)));
                Assert.That(Render("{{ null | string.base64_decode }}"), Is.EqualTo(StringFunctions.Base64Decode(null)));
            }

            [TestCase("2147483648", "{{ x = -2147483647 - 1; x | math.abs }}")]
            [TestCase("9223372036854775808", "{{ x = -9223372036854775807 - 1; x | math.abs }}")]
            [TestCase("15442450941000000000", "{{ -15442450941000000000 | math.abs }}")]
            [TestCase("15442450941000000000", "{{ 15442450941000000000 | math.abs }}")]
            [TestCase("2147483648", "{{ x = -2147483647 - 1; -x }}")]
            [TestCase("9223372036854775808", "{{ x = -9223372036854775807 - 1; -x }}")]
            [TestCase("-2147483647", "{{ x = 2147483647; -x }}")]
            public void TestNegateAndAbsOfLargeIntegers(string expected, string script)
            {
                TestParser.AssertTemplate(expected, script);
            }

            [Test]
            public void TestNullFriendlyBuiltinStringArgumentsDoNotRejectNull()
            {
                TestParser.AssertTemplate("true", "{{ (null | html.url_escape) == null }}");
                TestParser.AssertTemplate("true", "{{ (null | date.parse) == null }}");
                TestParser.AssertTemplate("true", "{{ (null | date.parse_to_string) == null }}");
                TestParser.AssertTemplate("123", "{{ [1, 2, 3] | array.join null }}");
                TestParser.AssertTemplate("42", "{{ 42 | object.format null }}");
                TestParser.AssertTemplate("42", "{{ 42 | math.format null }}");
                TestParser.AssertTemplate("false", "{{ null | object.has_key null }}");
                TestParser.AssertTemplate("false", "{{ null | object.has_value null }}");
            }

            public record IndexOfTestCase(
                string Text,
                string Search,
                int Expected,
                int? StartIndex = null,
                int? Count = null,
                StringComparison? StringComparison = null
            );

            public static readonly IReadOnlyList<IndexOfTestCase> IndexOfTestCases = new IndexOfTestCase[]
            {
                new ("The quick brown fox", "quick", 4),
                new ("The the the the", "the", 0, null, null, StringComparison.OrdinalIgnoreCase),
                new ("The quick brown fox", "quick", -1, null, 2),
                new ("The the the the", "the", 8, 6),
            };

            [Test]
            [TestCaseSource(nameof(IndexOfTestCases))]
            public void TestIndexOf(IndexOfTestCase testCase)
            {
                testCase = testCase ?? throw new ArgumentNullException(nameof(testCase));
                var args = new[]
                {
                    (Name: "text", Value: MakeString(testCase.Text)),
                    (Name: "search", Value: MakeString(testCase.Search)),
                    (Name: "start_index", Value: MakeInt(testCase.StartIndex)),
                    (Name: "count", Value: MakeInt(testCase.Count)),
                    (Name: "string_comparison", Value: MakeString(testCase.StringComparison?.ToString())),
                }.Select(x => $"{x.Name}: {x.Value}");
                var script = $@"{{{{ string.index_of {string.Join(" ", args)} }}}}";
                Template? template = null;
                Assert.DoesNotThrow(() => template = Template.Parse(script));
                if (template is null)
                {
                    throw new AssertionException("Expected template parsing to succeed.");
                }
                Assert.That(template.HasErrors, Is.False);
                Assert.That(template.Messages, Is.Not.Null);
                Assert.That(template.Messages.Count, Is.EqualTo(0));
                var result = template.Render();
                Assert.That(result, Is.EqualTo(testCase.Expected.ToString()));

                static string MakeString(string? value) => value is null ? "null" : $"'{value}'";
                static string MakeInt(int? value) => value is null ? "null" : value.Value.ToString();
            }

            [Test]
            [TestCaseSource(nameof(TestReplaceFirstArguments))]
            public void TestReplaceFirst(string source, string match, string replace, bool fromend, string expected)
            {
                var script = @"{{source | string.replace_first  match replace fromend}}";
                var template = Template.Parse(script);
                var result = template.Render(new
                {
                    Source = source,
                    Match = match,
                    Replace = replace,
                    Fromend = fromend,
                });
                Assert.AreEqual(result, expected);
            }

            static readonly object[] TestReplaceFirstArguments =
            {
                // Replace from start
                new object [] {
                    "Hello, world. Goodbye, world.",    // source
                    "world",                            // match
                    "buddy",                            // replace
                    false,                              // fromEnd
                    "Hello, buddy. Goodbye, world.",    // expected
                },
                // Replace from end
                new object [] {
                    "Hello, world. Goodbye, world.",    // source
                    "world",                            // match
                    "buddy",                            // replace
                    true,                               // fromEnd
                    "Hello, world. Goodbye, buddy.",    // expected
                },
                // nothing to replace
                new object [] {
                    "Hello, world. Goodbye, world.",    // source
                    "xxxx",                             // match
                    "buddy",                            // replace
                    false,                              // fromEnd
                    "Hello, world. Goodbye, world.",    // expected
                },
                // Case-insensitive from start
                new object [] {
                    "World, world, world.",             // source
                    "world",                            // match
                    "buddy",                            // replace
                    false,                              // fromEnd
                    "buddy, world, world.",             // expected
                },
                // Case-insensitive from end
                new object [] {
                    "world, world, World.",             // source
                    "world",                            // match
                    "buddy",                            // replace
                    true,                               // fromEnd
                    "world, world, buddy.",             // expected
                },
            };

            [TestCase("{{ 'Hello hello' | string.remove_first 'hello' }}", " hello")]
            [TestCase("{{ 'hello Hello' | string.remove_last 'hello' }}", "hello ")]
            [TestCase("{{ 'HELLO' | string.replace_first 'hello' 'bye' }}", "bye")]
            public void TestReplaceAndRemoveKeepNativeDefaults(string script, string expected)
            {
                Assert.That(Template.Parse(script).Render(), Is.EqualTo(expected));
            }

            [Test]
            public void ClrReplacementKeepsIgnoreCaseDefault()
            {
                Assert.AreEqual("X hello", StringFunctions.ReplaceFirst("Hello hello", "hello", "X"));
                Assert.AreEqual("hello X", StringFunctions.ReplaceFirst("hello Hello", "hello", "X", true));
                Assert.AreEqual(" hello", StringFunctions.RemoveFirst("Hello hello", "hello"));
                Assert.AreEqual("hello ", StringFunctions.RemoveLast("hello Hello", "hello"));
            }

            [TestCase(true)]
            [TestCase(false)]
            public void TestLiquidReplacementIsCaseSensitive(bool convert)
            {
                var template = Template.ParseLiquid("{{ 'Hello hello' | replace_first: 'hello', 'bye' }}|{{ 'Hello hello' | remove_first: 'hello' }}|" +
                    "{{ 'hello Hello' | replace_last: 'hello', 'bye' }}|{{ 'hello Hello' | remove_last: 'hello' }}",
                    parserOptions: new ParserOptions { LiquidFunctionsToScriban = convert });
                Assert.That(template.Render(), Is.EqualTo("Hello bye|Hello |bye Hello| Hello"));
            }

            [Test]
            public void LiquidReplacementRespectsLimits()
            {
                var context = new LiquidTemplateContext { LimitToString = 5 };
                var template = Template.ParseLiquid("{{ 'ab' | replace_last: 'a', 'ccccc' }}");
                Assert.Throws<ScriptRuntimeException>(() => template.Render(context));
                Assert.AreEqual("A", Template.ParseLiquid("{{ 'Aa' | replace_last: 'a' }}").Render());
            }

            [Test]
            public void TestPadLeft()
            {
                var template = Template.Parse("{{ 'world' | string.pad_left 10 }}");
                var result = template.Render();
                Assert.AreEqual("     world", result);
            }

            [Test]
            public void TestPadRight()
            {
                var template = Template.Parse("{{ 'hello' | string.pad_right 10 }}");
                var result = template.Render();
                Assert.AreEqual("hello     ", result);
            }

            [Test]
            public void TestPadLeftRespectsLimitToString()
            {
                var template = Template.Parse("{{ 'x' | string.pad_left 4 }}");
                var context = new TemplateContext { LimitToString = 3 };

                var exception = Assert.Throws<ScriptRuntimeException>(() => template.Render(context));
                StringAssert.Contains("LimitToString", exception!.Message);
            }

            [Test]
            public void TestPadRightRespectsLimitToString()
            {
                var template = Template.Parse("{{ 'x' | string.pad_right 4 }}");
                var context = new TemplateContext { LimitToString = 3 };

                var exception = Assert.Throws<ScriptRuntimeException>(() => template.Render(context));
                StringAssert.Contains("LimitToString", exception!.Message);
            }

            [Test]
            public void TestAppendRespectsLimitToString()
            {
                var template = Template.Parse("{{ 'abc' | string.append 'def' }}");
                var context = new TemplateContext { LimitToString = 5 };

                var exception = Assert.Throws<ScriptRuntimeException>(() => template.Render(context));
                StringAssert.Contains("LimitToString", exception!.Message);
            }

            [Test]
            public void TestPrependRespectsLimitToString()
            {
                var template = Template.Parse("{{ 'abc' | string.prepend 'def' }}");
                var context = new TemplateContext { LimitToString = 5 };

                var exception = Assert.Throws<ScriptRuntimeException>(() => template.Render(context));
                StringAssert.Contains("LimitToString", exception!.Message);
            }

            [Test]
            public void TestReplaceRespectsLimitToString()
            {
                // "aa" replacing each "a" with "bbb" produces "bbbbbb" (length 6)
                var template = Template.Parse("{{ 'aa' | string.replace 'a' 'bbb' }}");
                var context = new TemplateContext { LimitToString = 5 };

                var exception = Assert.Throws<ScriptRuntimeException>(() => template.Render(context));
                StringAssert.Contains("LimitToString", exception!.Message);
            }

            [Test]
            public void TestReplaceFirstRespectsLimitToString()
            {
                // "ab" replacing "a" with "ccccc" produces "cccccb" (length 6)
                var template = Template.Parse("{{ 'ab' | string.replace_first 'a' 'ccccc' }}");
                var context = new TemplateContext { LimitToString = 5 };

                var exception = Assert.Throws<ScriptRuntimeException>(() => template.Render(context));
                StringAssert.Contains("LimitToString", exception!.Message);
            }

            [Test]
            public void TestAppendDoublingLoopRespectsLimitToString()
            {
                // Doubling loop: x grows exponentially, should be caught by LimitToString
                var template = Template.Parse("{{ x = 'a'; for i in 1..30; x = x | string.append x; end; x }}");
                var context = new TemplateContext { LimitToString = 1000 };

                var exception = Assert.Throws<ScriptRuntimeException>(() => template.Render(context));
                StringAssert.Contains("LimitToString", exception!.Message);
            }

            private static string Render(string script)
            {
                var template = Template.Parse(script);
                Assert.That(template.HasErrors, Is.False, template.Messages?.ToString());
                return template.Render();
            }

            private static string ToTemplateBoolean(bool value) => value ? "true" : "false";
        }

        public class Math
        {
            [TestCase("{{ 10000000000 | math.divided_by 2 }}", "5000000000")]
            [TestCase("{{ -10000000000 | math.divided_by 3 }}", "-3333333334")]
            [TestCase("{{ 10000000000 | math.times 10000000000 | math.divided_by 1 }}", "100000000000000000000")]
            [TestCase("{{ 9007199254740993 | math.divided_by 1 }}", "9007199254740993")]
            [TestCase("{{ 7 | math.divided_by (-3) }}", "-3")]
            public void TestDividedByResultOutOfIntRange(string script, string expected)
            {
                TestParser.AssertTemplate(expected, script);
            }

            [Test]
            public void DividedByPreservesIntegerTypesAndPrecision()
            {
                static object? Divide(object value, object divisor)
                    => Template.Evaluate("value | math.divided_by divisor", new { value, divisor });

                Assert.That(Divide(5, 2L), Is.TypeOf<int>().And.EqualTo(2));
                Assert.That(Divide(-5L, 2L), Is.TypeOf<int>().And.EqualTo(-3));
                Assert.That(Divide(5, 2.0), Is.TypeOf<double>().And.EqualTo(2.5));
                Assert.That(Divide(5.5, 2L), Is.TypeOf<int>().And.EqualTo(2));
                Assert.That(Divide(int.MinValue, -1), Is.TypeOf<long>().And.EqualTo(2147483648L));
                Assert.That(Divide(long.MaxValue, 1), Is.TypeOf<long>().And.EqualTo(long.MaxValue));
                Assert.That(Divide(long.MinValue, -1), Is.TypeOf<BigInteger>().And.EqualTo(BigInteger.One << 63));
                Assert.That(Divide(ulong.MaxValue, 2UL), Is.TypeOf<long>().And.EqualTo(long.MaxValue));
                Assert.That(Divide(BigInteger.One << 101, BigInteger.One << 100), Is.TypeOf<int>().And.EqualTo(2));
                Assert.AreEqual("9007199254740993", Template.ParseLiquid("{{ n | divided_by: 1 }}").Render(new { n = 9007199254740993L }));
                Assert.AreEqual(5000000000L, MathFunctions.DividedBy(new TemplateContext(), default, 10000000000d, 2));
            }

            [TestCase(-5)]
            [TestCase(0)]
            [TestCase(5)]
            public void DividedByZeroPreservesRuntimeConversion(int value)
            {
                var expected = (int)System.Math.Floor(value / 0d);
                Assert.That(Template.Evaluate("value | math.divided_by 0", new { value }), Is.TypeOf<int>().And.EqualTo(expected));
                Assert.That(Template.Evaluate("value | math.divided_by divisor", new { value, divisor = 0L }), Is.TypeOf<double>());
            }

            [Test]
            public void TestMathUuid()
            {
                var script = @"{{math.uuid}}";
                var template = Template.Parse(script);
                var result = template.Render();
                Assert.IsTrue(Guid.TryParse(result, out var _));
            }

            [Test]
            public void TestMathRandom()
            {
                var script = @"{{math.random 1 10}}";
                var template = Template.Parse(script);
                var result = template.Render();
                Assert.IsTrue(int.TryParse(result, out var number));
                Assert.IsTrue(number < 10 && number >= 1);
            }

            [Test]
            public void TestMathRandomError()
            {
                TestParser.AssertTemplate("text(1,4) : error : minValue must be greater than maxValue", "{{ math.random 11 10 }}");
            }

            [TestCase("1.02", "{{ 1.015m | math.round_decimal 2 }}")]
            [TestCase("1.02", "{{ 1.015m | math.format '0.00' }}")]
            [TestCase("2", "{{ 1.5m | math.round_decimal }}")]
            [TestCase("1234567890123456.78", "{{ 1234567890123456.785m | math.round_decimal 2 }}")]
            [TestCase("12345678901234567", "{{ 12345678901234567.8m | math.floor_decimal }}")]
            [TestCase("12345678901234568", "{{ 12345678901234567.1m | math.ceil_decimal }}")]
            [TestCase("true", "{{ (1.015m | math.round_decimal 2) == 1.02m }}")]
            [TestCase("1.01", "{{ 1.015 | math.round 2 }}")]
            [TestCase("5|4|5", "{{ 5 | math.round }}|{{ 4.6 | math.floor }}|{{ 4.3 | math.ceil }}")]
            [TestCase("0|0|0", "{{ null | math.round }}|{{ null | math.floor }}|{{ null | math.ceil }}")]
            public void TestRoundingKeepsDecimals(string expected, string script)
            {
                TestParser.AssertTemplate(expected, script);
            }

            [Test]
            public void DecimalRoundingIsExplicit()
            {
                var context = new TemplateContext();
                foreach (var name in new[] { "ceil", "floor", "round" })
                {
                    Assert.That(Template.Evaluate($"1.20m | math.{name}", context), Is.TypeOf<double>());
                    Assert.That(Template.Evaluate($"1.20m | math.{name}_decimal", context), Is.TypeOf<decimal>());
                }
                Assert.That(Template.Evaluate("1.20m | math.round 2", context), Is.TypeOf<double>().And.EqualTo(1.2));
                Assert.Throws<ScriptRuntimeException>(() => Template.Evaluate("1.2m | math.round 16", context));
                Assert.Throws<ScriptRuntimeException>(() => Template.Evaluate("1.2m | math.round_decimal 29", context));
                Assert.AreEqual(1.2m, Template.Evaluate("1.2m | math.round_decimal 28", context));
                Assert.AreEqual(-1.02m, Template.Evaluate("-1.015m | math.round_decimal 2", context));
                Assert.AreEqual(2m, Template.Evaluate("2.5m | math.round_decimal", context));
            }

            [Test]
            public void TestFormatWithCulture()
            {
                TestParser.AssertTemplate("1,234.50|1.234,50", @"{{ 1234.5 | math.format ""N2"" ""en-US"" }}|{{ 1234.5 | math.format ""N2"" ""de-DE"" }}");
                TestParser.AssertTemplate("1,234.50|1.234,50", @"{{ 1234.5 | object.format ""N2"" ""en-US"" }}|{{ 1234.5 | object.format ""N2"" ""de-DE"" }}");
                TestParser.AssertTemplate("1,5;2,5;1,5;", @"{{ for x in [1.5, 2.5, 1.5] }}{{ x | math.format ""N1"" ""de-DE"" }};{{ end }}");
                TestParser.AssertTemplate("1.234,50|1,234.50", @"{{ 1234.5 | math.format ""N2"" ""DE-de"" }}|{{ 1234.5 | math.format ""N2"" ""EN-us"" }}");
            }
        }

        public class Dates
        {
            [TestCase("2013-09-12", "36 36")]
            [TestCase("2016-01-05", "01 01")]
            [TestCase("2013-01-01", "00 00")]
            [TestCase("2012-01-01", "01 00")]
            [TestCase("2018-01-01", "00 01")]
            [TestCase("2012-12-31", "53 53")]
            [TestCase("2017-12-31", "53 52")]
            public void TestWeekOfYear(string date, string expected)
            {
                TestParser.AssertTemplate(expected, $@"{{{{ date.parse ""{date}"" | date.to_string ""%g%U %W"" }}}}");
            }

            [TestCase("en-US")]
            [TestCase("de-DE")]
            [TestCase("fr-FR")]
            public void TestWeekOfYearIgnoresTheWeekRuleOfTheCulture(string culture)
            {
                TestParser.AssertTemplate("01 00", $@"{{{{ date.parse ""2012-01-01"" | date.to_string ""%U %W"" ""{culture}"" }}}}");
            }

            [TestCase("fa-IR")]
            [TestCase("ar-SA")]
            [TestCase("en-US")]
            public void TestWeekOfYearUsesCultureCalendar(string name)
            {
                var culture = CultureInfo.GetCultureInfo(name);
                var date = new DateTime(2024, 3, 21);
                var actual = new DateTimeFunctions().ToString(date, "%U %W", culture);

                // The default calendar for ar-SA varies by platform. In Gregorian 2024,
                // January 1 was a Monday and January 7 was the first Sunday.
                if (culture.Calendar is GregorianCalendar)
                {
                    Assert.AreEqual("11 12", actual);
                    return;
                }

                var rule = culture.DateTimeFormat.CalendarWeekRule;
                var sunday = culture.Calendar.GetWeekOfYear(date, rule, DayOfWeek.Sunday);
                var monday = culture.Calendar.GetWeekOfYear(date, rule, DayOfWeek.Monday);
                Assert.AreEqual($"{sunday:D2} {monday:D2}", actual);
            }

            [Test]
            public void TestWeekOfYearCountsSundaysAndMondays()
            {
                var functions = new DateTimeFunctions();
                var sundays = 0;
                var mondays = 0;
                for (var date = new DateTime(2000, 1, 1); date.Year < 2029; date = date.AddDays(1))
                {
                    if (date.DayOfYear == 1)
                    {
                        sundays = 0;
                        mondays = 0;
                    }

                    if (date.DayOfWeek == DayOfWeek.Sunday) sundays++;
                    if (date.DayOfWeek == DayOfWeek.Monday) mondays++;

                    var expected = $"{sundays:D2} {mondays:D2}";
                    Assert.AreEqual(expected, functions.ToString(date, "%U %W", CultureInfo.InvariantCulture), date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
                }
            }

            [Test]
            public void TestAddTimeSpanToDate()
            {
                TestParser.AssertTemplate("2026-01-02", @"{{ ((date.parse ""2026-01-01"") + (timespan.from_days 1)) | date.to_string ""%Y-%m-%d"" }}");
            }

            [Test]
            public void TestSubtractTimeSpanFromDate()
            {
                TestParser.AssertTemplate("2026-01-01", @"{{ ((date.parse ""2026-01-02"") - (timespan.from_days 1)) | date.to_string ""%Y-%m-%d"" }}");
            }

            [Test]
            public void TestSubtractTimeSpanFromDateKeepsTime()
            {
                TestParser.AssertTemplate("2026-01-01 22:30", @"{{ ((date.parse ""2026-01-02 00:00"") - (timespan.from_minutes 90)) | date.to_string ""%Y-%m-%d %H:%M"" }}");
            }

            [TestCase("{{ 'March 14, 2016' | date: '%b %d, %y' }}", "Mar 14, 16")]
            [TestCase("{{ d | date: '%Y-%m-%d %H:%M' }}", "2016-03-14 21:22")]
            [TestCase("{% assign day = d | date: '%A' %}{{ day | upcase }}", "MONDAY")]
            [TestCase("[{{ missing | date: '%Y' }}]", "[]")]
            [TestCase("{{ d | date: missing }}", "14 Mar 2016")]
            [TestCase("{{ 'not a date' | date: '%Y' }}", "not a date")]
            [TestCase("{{ '2024-01-02' | date: '' }}", "2024-01-02")]
            [TestCase("{{ '0001-01-01' | date: '%Y' }}", "0001")]
            public async System.Threading.Tasks.Task TestLiquidDateWithFormat(string input, string expected)
            {
                var model = new { d = new DateTime(2016, 3, 14, 21, 22, 23) };
                foreach (var convert in new[] { false, true })
                {
                    var template = Template.ParseLiquid(input, parserOptions: new ParserOptions { LiquidFunctionsToScriban = convert });
                    Assert.AreEqual(expected, template.Render(model));
                    Assert.AreEqual(expected, await template.RenderAsync(model));
                }
            }

            [TestCase(false)]
            [TestCase(true)]
            public void LiquidCurrentDate(bool convert)
            {
                var template = Template.ParseLiquid("{{ 'now' | date: '%Y-%m-%d' }}|{{ 'today' | date: '%Y-%m-%d' }}",
                    parserOptions: new ParserOptions { LiquidFunctionsToScriban = convert });
                var before = DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                var result = template.Render().Split('|');
                var after = DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                Assert.That(result, Has.Length.EqualTo(2));
                foreach (var day in result) Assert.That(day, Is.AnyOf(before, after));
            }

            [Test]
            public void TestLiquidDateWithoutFormatReturnsDate()
            {
                Assert.AreEqual("14 Mar 2016", Template.ParseLiquid("{{ 'March 14, 2016' | date }}").Render());
                Assert.AreEqual("%d %b %Y", Template.ParseLiquid("{{ date.format }}").Render());
                TestParser.AssertTemplate("0001", "{{ date.parse 'not a date' | date.to_string '%Y' }}");
            }

            [Test]
            public void TestDateRejectsTooManyArguments()
            {
                var liquid = Template.ParseLiquid("{{ 'March 14, 2016' | date: '%Y', 'fr-FR' }}");
                StringAssert.Contains("Invalid number of parameters `3`", Assert.Throws<ScriptRuntimeException>(() => liquid.Render())!.Message);

                var scriban = Template.Parse("{{ 'March 14, 2016' | date '%Y' }}");
                StringAssert.Contains("Invalid number of parameters `2`", Assert.Throws<ScriptRuntimeException>(() => scriban.Render())!.Message);
            }
        }
    }
}
