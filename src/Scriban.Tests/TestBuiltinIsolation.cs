// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using NSubstitute;
using NUnit.Framework;
using Scriban.Functions;
using Scriban.Runtime;

namespace Scriban.Tests
{
    public class TestBuiltinIsolation
    {
        [Test]
        public void TestLiquidDateFormatMutationIsIsolated()
        {
            var sampleDate = new DateTime(2026, 1, 5);

            var mutatingLiquid = Template.ParseLiquid("{% assign date.format = '%Y' %}{{ d }}");
            Assert.That(mutatingLiquid.HasErrors, Is.False, mutatingLiquid.Messages?.ToString());
            var mutatedResult = mutatingLiquid.Render(new { d = sampleDate });
            Assert.That(mutatedResult, Is.EqualTo("2026"));

            var nextLiquid = Template.ParseLiquid("{{ d }}");
            Assert.That(nextLiquid.HasErrors, Is.False, nextLiquid.Messages?.ToString());
            Assert.That(nextLiquid.Render(new { d = sampleDate }), Is.EqualTo("05 Jan 2026"));

            var nextScriban = Template.Parse("{{ d }}");
            Assert.That(nextScriban.HasErrors, Is.False, nextScriban.Messages?.ToString());
            Assert.That(nextScriban.Render(new { d = sampleDate }), Is.EqualTo("05 Jan 2026"));
        }

        [Test]
        public void TestLiquidDateSelfCycleDoesNotPoisonOrCrash()
        {
            var sampleDate = new DateTime(2026, 1, 5);

            var cyclicLiquid = Template.ParseLiquid("{% assign date.self = date %}{{ d }}");
            Assert.That(cyclicLiquid.HasErrors, Is.False, cyclicLiquid.Messages?.ToString());
            Assert.That(cyclicLiquid.Render(new { d = sampleDate }), Is.EqualTo("05 Jan 2026"));

            // Subsequent Liquid and Scriban contexts must construct and render cleanly.
            var nextLiquid = Template.ParseLiquid("{{ d }}");
            Assert.That(nextLiquid.Render(new { d = sampleDate }), Is.EqualTo("05 Jan 2026"));

            var nextScriban = Template.Parse("{{ d }}|{{ date.self }}");
            Assert.That(nextScriban.Render(new { d = sampleDate }), Is.EqualTo("05 Jan 2026|"));
        }

        [Test]
        public void TestScribanDateMutationAndCycleAreIsolated()
        {
            var sampleDate = new DateTime(2026, 1, 5);

            var mutating = Template.Parse("{{ date.format = '%Y-%m-%d'; date.self = date; d }}");
            Assert.That(mutating.HasErrors, Is.False, mutating.Messages?.ToString());
            Assert.That(mutating.Render(new { d = sampleDate }), Is.EqualTo("2026-01-05"));

            var nextScriban = Template.Parse("{{ d }}|{{ date.self }}");
            Assert.That(nextScriban.Render(new { d = sampleDate }), Is.EqualTo("05 Jan 2026|"));

            var nextLiquid = Template.ParseLiquid("{{ d }}");
            Assert.That(nextLiquid.Render(new { d = sampleDate }), Is.EqualTo("05 Jan 2026"));
        }

        [Test]
        public void TestAllBuiltinScriptObjectsAreIsolatedAcrossContexts()
        {
            var scriban1 = new BuiltinFunctions();
            var scriban2 = new BuiltinFunctions();
            var liquid1 = new LiquidBuiltinsFunctions();
            var liquid2 = new LiquidBuiltinsFunctions();

            var builtinNames = new[] { "array", "date", "html", "math", "object", "regex", "string", "timespan" };
            foreach (var name in builtinNames)
            {
                var proto = BuiltinFunctions.Default[name] as ScriptObject;
                var s1 = scriban1[name] as ScriptObject;
                var s2 = scriban2[name] as ScriptObject;
                var l1 = liquid1[name] as ScriptObject;
                var l2 = liquid2[name] as ScriptObject;

                Assert.That(proto, Is.Not.Null, $"BuiltinFunctions.Default[{name}]");
                Assert.That(s1, Is.Not.Null, $"scriban1[{name}]");
                Assert.That(s2, Is.Not.Null, $"scriban2[{name}]");
                Assert.That(l1, Is.Not.Null, $"liquid1[{name}]");
                Assert.That(l2, Is.Not.Null, $"liquid2[{name}]");

                Assert.That(s1, Is.Not.SameAs(proto), $"{name}: scriban1 shares prototype");
                Assert.That(s2, Is.Not.SameAs(proto), $"{name}: scriban2 shares prototype");
                Assert.That(s1, Is.Not.SameAs(s2), $"{name}: scriban1 shares instance with scriban2");

                Assert.That(l1, Is.Not.SameAs(proto), $"{name}: liquid1 shares prototype");
                Assert.That(l2, Is.Not.SameAs(proto), $"{name}: liquid2 shares prototype");
                Assert.That(l1, Is.Not.SameAs(l2), $"{name}: liquid1 shares instance with liquid2");
                Assert.That(l1, Is.Not.SameAs(s1), $"{name}: liquid1 shares instance with scriban1");

                Assert.That(proto!.IsReadOnly, Is.True, $"BuiltinFunctions.Default[{name}] must be read-only");
                Assert.That(s1!.IsReadOnly, Is.False, $"scriban1[{name}] must be writable");
                Assert.That(l1!.IsReadOnly, Is.False, $"liquid1[{name}] must be writable");
            }

            // Ensure no entry in LiquidBuiltinsFunctions shares a mutable ScriptObject with BuiltinFunctions.Default or another Liquid context.
            foreach (var kv in liquid1)
            {
                if (kv.Value is ScriptObject obj1)
                {
                    Assert.That(obj1, Is.Not.SameAs(BuiltinFunctions.Default[kv.Key]), $"Liquid entry `{kv.Key}` shares BuiltinFunctions.Default");
                    Assert.That(obj1, Is.Not.SameAs(liquid2[kv.Key]), $"Liquid entry `{kv.Key}` is shared across Liquid contexts");
                }
            }

            // Mutating every builtin ScriptObject in a Liquid template must not leak into subsequent templates.
            var mutateAll = Template.ParseLiquid(
                "{% assign array.leaked = 'x' %}" +
                "{% assign date.leaked = 'x' %}" +
                "{% assign html.leaked = 'x' %}" +
                "{% assign math.leaked = 'x' %}" +
                "{% assign object.leaked = 'x' %}" +
                "{% assign regex.leaked = 'x' %}" +
                "{% assign string.leaked = 'x' %}" +
                "{% assign timespan.leaked = 'x' %}");
            Assert.That(mutateAll.HasErrors, Is.False, mutateAll.Messages?.ToString());
            mutateAll.Render();

            var checkAll = Template.Parse(
                "{{ array.leaked }}{{ date.leaked }}{{ html.leaked }}{{ math.leaked }}{{ object.leaked }}{{ regex.leaked }}{{ string.leaked }}{{ timespan.leaked }}");
            Assert.That(checkAll.Render(), Is.EqualTo(string.Empty));
        }

        [Test]
        public void TestStaticBuiltinPrototypesAreReadOnly()
        {
            Assert.That(BuiltinFunctions.Default.IsReadOnly, Is.True);
            Assert.Throws<InvalidOperationException>(() => BuiltinFunctions.Default["leaked"] = 1);
            Assert.Throws<InvalidOperationException>(() => BuiltinFunctions.Default.SetValue("leaked", 1, false));
            Assert.Throws<InvalidOperationException>(() => BuiltinFunctions.Default.Add("leaked", 1));
            Assert.Throws<InvalidOperationException>(() => BuiltinFunctions.Default.Remove("math"));
            Assert.Throws<InvalidOperationException>(() => BuiltinFunctions.Default.Clear());
            Assert.Throws<InvalidOperationException>(() => new ScriptObject { ["k"] = "v" }.CopyTo(BuiltinFunctions.Default));

            var defaultDate = (DateTimeFunctions)BuiltinFunctions.Default[DateTimeFunctions.DateVariable.Name]!;
            Assert.That(defaultDate.IsReadOnly, Is.True);
            Assert.Throws<InvalidOperationException>(() => defaultDate.Format = "%Y");
            Assert.Throws<InvalidOperationException>(() => defaultDate["self"] = defaultDate);
            Assert.Throws<InvalidOperationException>(() => defaultDate.SetValue("self", defaultDate, false));
            Assert.That(defaultDate.Format, Is.EqualTo(DateTimeFunctions.DefaultFormat));

            Assert.That(LiquidBuiltinsFunctions.Default.IsReadOnly, Is.True);
            Assert.Throws<InvalidOperationException>(() => LiquidBuiltinsFunctions.Default["leaked"] = 1);
            Assert.Throws<InvalidOperationException>(() => LiquidBuiltinsFunctions.Default.SetValue("leaked", 1, false));
            foreach (var kv in LiquidBuiltinsFunctions.Default)
            {
                Assert.That(kv.Value, Is.Not.InstanceOf<ScriptObject>(), $"LiquidBuiltinsFunctions.Default[{kv.Key}] should not store a mutable ScriptObject");
                Assert.That(kv.Value, Is.Not.InstanceOf<ScriptArray>(), $"LiquidBuiltinsFunctions.Default[{kv.Key}] should not store a mutable ScriptArray");
            }

            // Per-context clones must remain writable while keeping member-level read-only protections.
            var builtins = new BuiltinFunctions();
            Assert.That(builtins.IsReadOnly, Is.False);
            Assert.That(builtins.CanWrite("date"), Is.False);
            var contextDate = (DateTimeFunctions)builtins[DateTimeFunctions.DateVariable.Name]!;
            Assert.That(contextDate.IsReadOnly, Is.False);
            Assert.That(contextDate.CanWrite("default_format"), Is.False);
            Assert.That(contextDate.CanWrite("to_string"), Is.False);
            Assert.That(contextDate.CanWrite("format"), Is.True);
            contextDate.Format = "%Y";
            Assert.That(contextDate.Format, Is.EqualTo("%Y"));
            Assert.That(defaultDate.Format, Is.EqualTo(DateTimeFunctions.DefaultFormat));
        }

        [Test]
        public void TestContextsCreatedInsideCustomCloneAreIndependent()
        {
            var child = Substitute.For<IScriptObject>();
            child.Clone(true).Returns(_ =>
            {
                var scriban = new TemplateContext();
                var liquid = new LiquidTemplateContext();
                return new ScriptArray { scriban.BuiltinObject["date"], liquid.BuiltinObject["date"] };
            });
            var root = new ScriptObject { ["first"] = child, ["second"] = child };

            var shallow = (ScriptObject)root.Clone(false);
            Assert.That(shallow["first"], Is.SameAs(child));
            var deep = (ScriptObject)root.Clone(true);
            var dates = (ScriptArray)deep["first"]!;
            Assert.That(deep["second"], Is.SameAs(dates));
            child.Received(1).Clone(true);
            Assert.That(dates[0], Is.Not.SameAs(dates[1]));
        }

        [Test]
        public void TestCustomCloneCanReferBackToAncestor()
        {
            var child = Substitute.For<IScriptObject>();
            var root = new ScriptArray { child };
            child.Clone(true).Returns(_ => new ScriptObject { ["parent"] = root.Clone(true) });

            var clone = (ScriptArray)root.Clone(true);
            var childClone = (ScriptObject)clone[0]!;
            Assert.That(childClone["parent"], Is.SameAs(clone));
        }

        [Test]
        public void TestCloneUsesOverrideResultForSharedReferences()
        {
            var child = new WrappingObject();
            var array = new ScriptArray { child, child };
            var clone = (ScriptArray)array.Clone(true);
            Assert.That(clone[0], Is.InstanceOf<ScriptArray>());
            Assert.That(clone[1], Is.SameAs(clone[0]));
        }

        private sealed class WrappingObject : ScriptObject
        {
            public override IScriptObject Clone(bool deep) => new ScriptArray { base.Clone(deep) };
        }

        [Test]
        public void TestCloneFailureDoesNotLeavePartialCopies()
        {
            var root = new ScriptObject { ["items"] = new ScriptArray<WrappingObject> { new WrappingObject() } };
            Assert.Throws<InvalidCastException>(() => root.Clone(true));

            root["items"] = new ScriptArray { root };
            var clone = (ScriptObject)root.Clone(true);
            var items = (ScriptArray)clone["items"]!;
            Assert.That(items[0], Is.SameAs(clone));
        }

        [Test]
        public void TestScriptObjectDeepCloneHandlesCyclesAndSharedReferences()
        {
            // Direct self-cycle
            var self = new ScriptObject { ["name"] = "root" };
            self["self"] = self;

            var selfClone = (ScriptObject)self.Clone(true);
            Assert.That(selfClone, Is.Not.SameAs(self));
            Assert.That(selfClone["name"], Is.EqualTo("root"));
            Assert.That(selfClone["self"], Is.SameAs(selfClone));

            // Mutual cycle
            var a = new ScriptObject { ["id"] = "a" };
            var b = new ScriptObject { ["id"] = "b" };
            a["b"] = b;
            b["a"] = a;

            var aClone = (ScriptObject)a.Clone(true);
            var bClone = (ScriptObject)aClone["b"]!;
            Assert.That(aClone, Is.Not.SameAs(a));
            Assert.That(bClone, Is.Not.SameAs(b));
            Assert.That(bClone["a"], Is.SameAs(aClone));

            // Shared DAG reference preserved in clone without aliasing original
            var shared = new ScriptObject { ["value"] = 42 };
            var root = new ScriptObject
            {
                ["first"] = shared,
                ["second"] = shared
            };

            var rootClone = (ScriptObject)root.Clone(true);
            var firstClone = (ScriptObject)rootClone["first"]!;
            var secondClone = (ScriptObject)rootClone["second"]!;
            Assert.That(firstClone, Is.Not.SameAs(shared));
            Assert.That(firstClone, Is.SameAs(secondClone));
            firstClone["value"] = 99;
            Assert.That(secondClone["value"], Is.EqualTo(99));
            Assert.That(shared["value"], Is.EqualTo(42));
        }

        [Test]
        public void TestScriptArrayDeepCloneHandlesCyclesAndNestedObjects()
        {
            // Direct self-cycle on ScriptArray
            var arr = new ScriptArray();
            arr.Add(arr);
            arr.ScriptObject["self"] = arr;
            arr.ScriptObject["meta"] = arr.ScriptObject;

            var arrClone = (ScriptArray)arr.Clone(true);
            Assert.That(arrClone, Is.Not.SameAs(arr));
            Assert.That(arrClone[0], Is.SameAs(arrClone));
            Assert.That(arrClone.ScriptObject, Is.Not.SameAs(arr.ScriptObject));
            Assert.That(arrClone.ScriptObject["self"], Is.SameAs(arrClone));
            Assert.That(arrClone.ScriptObject["meta"], Is.SameAs(arrClone.ScriptObject));

            // Mutual cycle between ScriptObject and ScriptArray
            var obj = new ScriptObject();
            var list = new ScriptArray { obj };
            obj["list"] = list;

            var objClone = (ScriptObject)obj.Clone(true);
            var listClone = (ScriptArray)objClone["list"]!;
            Assert.That(objClone, Is.Not.SameAs(obj));
            Assert.That(listClone, Is.Not.SameAs(list));
            Assert.That(listClone[0], Is.SameAs(objClone));

            // Mutual cycle between ScriptObject and generic ScriptArray<ScriptObject>
            var holder = new ScriptObject();
            var typedArray = new ScriptArray<ScriptObject> { holder };
            holder["items"] = typedArray;

            var holderClone = (ScriptObject)holder.Clone(true);
            var typedArrayClone = (ScriptArray<ScriptObject>)holderClone["items"]!;
            Assert.That(typedArrayClone, Is.Not.SameAs(typedArray));
            Assert.That(typedArrayClone[0], Is.SameAs(holderClone));
        }

        [Test]
        public void TestDateTimeFunctionsDeepCloneHandlesCyclesAndReadOnly()
        {
            var original = new DateTimeFunctions();
            original["self"] = original;
            original.IsReadOnly = true;

            var clone = (DateTimeFunctions)original.Clone(true);
            Assert.That(clone, Is.Not.SameAs(original));
            Assert.That(clone["self"], Is.SameAs(clone));
            Assert.That(clone.IsReadOnly, Is.True);

            clone.IsReadOnly = false;
            clone.Format = "%Y";
            Assert.That(original.Format, Is.EqualTo(DateTimeFunctions.DefaultFormat));
            var context = new TemplateContext();
            context.PushGlobal(new ScriptObject { ["date"] = clone, ["d"] = new DateTime(2026, 1, 5) });
            Assert.That(Template.Parse("{{ d | date.to_string '%g' }}").Render(context), Is.EqualTo(" 2026"));
            Assert.That(clone.ToString(new DateTime(2026, 1, 5), "%g", CultureInfo.InvariantCulture), Is.EqualTo(" 2026"));
            Assert.That(original.ToString(new DateTime(2026, 1, 5), "%g", CultureInfo.InvariantCulture), Is.EqualTo(" 05 Jan 2026"));
        }

        [Test]
        public void TestScriptObjectClonePreservesComparer()
        {
            var original = new ScriptObject(StringComparer.OrdinalIgnoreCase) { ["Key"] = "Value" };
            var shallow = (ScriptObject)original.Clone(false);
            var deep = (ScriptObject)original.Clone(true);

            Assert.That(shallow["key"], Is.EqualTo("Value"));
            Assert.That(deep["key"], Is.EqualTo("Value"));
        }
    }
}
