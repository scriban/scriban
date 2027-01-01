// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.
#nullable enable

using Scriban.Runtime;

namespace Scriban.Functions
{
#if SCRIBAN_PUBLIC
    public
#else
    internal
#endif
    class BuiltinFunctions : ScriptObject
    {
        /// <summary>
        /// This object is readonly, should not be modified by any other objects internally.
        /// </summary>
        internal static readonly ScriptObject Default = new DefaultBuiltins();

        public BuiltinFunctions() : base(12)
        {
            CopyWritableCloneTo(Default, this);
        }

        internal static void CopyWritableCloneTo(ScriptObject source, ScriptObject destination)
        {
            var clone = (ScriptObject)source.Clone(true);
            Unfreeze(clone);
            clone.CopyTo(destination);
        }

        private static T Freeze<T>(T scriptObject) where T : ScriptObject
        {
            scriptObject.IsReadOnly = true;
            return scriptObject;
        }

        private static void Unfreeze(ScriptObject scriptObject)
        {
            scriptObject.IsReadOnly = false;
            foreach (var keyPair in scriptObject.Store)
            {
                if (keyPair.Value.Value is ScriptObject child && child.IsReadOnly)
                {
                    Unfreeze(child);
                }
            }
        }

        /// <summary>
        /// Use an internal object to create all default builtins just once to avoid allocations of delegates/IScriptCustomFunction
        /// </summary>
        private sealed class DefaultBuiltins : ScriptObject
        {
            public DefaultBuiltins() : base(12, false)
            {
                SetValue("array", Freeze(new ArrayFunctions()), true);
                SetValue("empty", EmptyScriptObject.Default, true);
                SetValue("blank", EmptyScriptObject.Default, true);
                SetValue("include", new IncludeFunction(), true);
                SetValue("include_join", new IncludeJoinFunction(), true);
                SetValue(DateTimeFunctions.DateVariable.Name, Freeze(new DateTimeFunctions()), true);
                SetValue("html", Freeze(new HtmlFunctions()), true);
                SetValue("math", Freeze(new MathFunctions()), true);
                var objects = new ObjectFunctions();
                objects.SetValue("liquid_counter", DynamicCustomFunction.Create(new System.Func<TemplateContext, string, bool, long>(TemplateContext.LiquidCounter)), true);
                SetValue("object", Freeze(objects), true);
                SetValue("regex", Freeze(new RegexFunctions()), true);
                SetValue("string", Freeze(new StringFunctions()), true);
                SetValue("timespan", Freeze(new TimeSpanFunctions()), true);
                IsReadOnly = true;
            }
        }
    }
}
