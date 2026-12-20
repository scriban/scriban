// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

#nullable enable

using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Scriban.Helpers;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using Scriban.Functions;
using Scriban.Parsing;
using Scriban.Syntax;

namespace Scriban.Runtime
{
    // Snapshot the storage of each builtin separately so Reset preserves references,
    // including cycles, host aliases, and delegates bound to a particular instance.
    internal interface IBuiltinSnapshotSource
    {
        Action? CaptureSnapshot(Stack<IBuiltinSnapshotSource> pending);
    }

    /// <summary>
    /// Base runtime object used to store properties.
    /// </summary>
    /// <seealso cref="System.Collections.IEnumerable" />
#if SCRIBAN_PUBLIC
    public
#else
    internal
#endif
    partial class ScriptObject : IDictionary<string, object?>, IEnumerable, IScriptObject, IDictionary, IFormattable, IBuiltinSnapshotSource
    {
        internal Dictionary<string, InternalValue> Store { get; private set; }

        Action? IBuiltinSnapshotSource.CaptureSnapshot(Stack<IBuiltinSnapshotSource> pending)
        {
            foreach (var member in Store.Values)
            {
                if (member.Value is IBuiltinSnapshotSource child) pending.Push(child);
            }

            if (IsReadOnly) return null;
            var saved = new Dictionary<string, InternalValue>(Store, Store.Comparer);
            return () => Store = saved;
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="ScriptObject"/> class.
        /// </summary>
        public ScriptObject() : this(0)
        {
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="ScriptObject"/> class.
        /// </summary>
        public ScriptObject(IEqualityComparer<string>? keyComparer) : this (0, true, keyComparer)
        {
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="ScriptObject"/> class.
        /// </summary>
        public ScriptObject(int capacity) : this(capacity, true, null)
        {
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="ScriptObject"/> class.
        /// </summary>
        public ScriptObject(int capacity, IEqualityComparer<string>? keyComparer) : this(capacity, true, keyComparer)
        {
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="ScriptObject"/> class.
        /// </summary>
        /// <param name="capacity">Initial capacity of the dictionary</param>
        /// <param name="autoImportStaticsFromThisType">if set to <c>true</c> it is automatically importing statics members from the derived type.</param>
        public ScriptObject(int capacity, bool? autoImportStaticsFromThisType) : this(capacity, autoImportStaticsFromThisType, null)
        {
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="ScriptObject"/> class.
        /// </summary>
        /// <param name="capacity">Initial capacity of the dictionary</param>
        /// <param name="autoImportStaticsFromThisType">if set to <c>true</c> it is automatically importing statics members from the derived type.</param>
        /// <param name="keyComparer">Comparer to use when looking up members</param>
        [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "Auto-import of static members from derived types; derived types within Scriban are statically known.")]
        public ScriptObject(int capacity, bool? autoImportStaticsFromThisType, IEqualityComparer<string>? keyComparer)
        {
            Store = new Dictionary<string, InternalValue>(capacity, keyComparer);

            // Only import if we are asked for and we have a derived type
            if (this.GetType() != typeof(ScriptObject) && autoImportStaticsFromThisType.GetValueOrDefault())
            {
                this.Import(this.GetType());
            }
        }

        void IDictionary.Add(object key, object? value)
        {
            this.AssertNotReadOnly();
            Store.Add((string) key, new InternalValue(value));
        }

        /// <summary>
        /// Clears all members stored in this object.
        /// </summary>
        public void Clear()
        {
            this.AssertNotReadOnly();
            Store.Clear();
        }

        bool IDictionary.Contains(object key)
        {
            return ((IDictionary) Store).Contains(key);
        }

        IDictionaryEnumerator IDictionary.GetEnumerator()
        {
            return ((IDictionary) Store).GetEnumerator();
        }

        void IDictionary.Remove(object key)
        {
            this.AssertNotReadOnly();
            ((IDictionary) Store).Remove(key);
        }

        bool IDictionary.IsFixedSize
        {
            get { return ((IDictionary) Store).IsFixedSize; }
        }

        void ICollection.CopyTo(Array array, int index)
        {
            ((ICollection) Store).CopyTo(array, index);
        }

        /// <summary>
        /// Gets the number of members.
        /// </summary>
        public int Count => Store.Count;

        bool ICollection.IsSynchronized
        {
            get { return ((ICollection) Store).IsSynchronized; }
        }

        object ICollection.SyncRoot
        {
            get { return ((ICollection) Store).SyncRoot; }
        }

        /// <summary>
        /// Gets a value indicating whether this instance is read-only.
        /// </summary>
        /// <value><c>true</c> if this instance is read only; otherwise, <c>false</c>.</value>
        public virtual bool IsReadOnly { get; set; }

        object? IDictionary.this[object key]
        {
            get
            {
                var str = key as string ?? key?.ToString() ?? throw new ArgumentNullException(nameof(key));
                return Store[str].Value;
            }
            set
            {
                this.AssertNotReadOnly();
                var str = key as string ?? key?.ToString() ?? throw new ArgumentNullException(nameof(key));
                if (Store.TryGetValue(str, out var previousValue))
                {
                    Store[str] = new InternalValue(value, previousValue.IsReadOnly);
                }
                else
                {
                    Store[str] = new InternalValue(value);
                }
            }
        }

        public IEnumerable<string> GetMembers()
        {
            return Store.Keys;
        }

        /// <summary>
        /// Determines whether this object contains the specified member.
        /// </summary>
        /// <param name="member">The member.</param>
        /// <returns><c>true</c> if this object contains the specified member; <c>false</c> otherwise</returns>
        /// <exception cref="System.ArgumentNullException">If member is null</exception>
        public virtual bool Contains(string member)
        {
            if (member is null) throw new ArgumentNullException(nameof(member));
            return Store.ContainsKey(member);
        }

        /// <summary>
        /// Tries the get the value of the specified member.
        /// </summary>
        /// <param name="context">The active template context, or <c>null</c> when accessed outside template evaluation.</param>
        /// <param name="span"></param>
        /// <param name="member">The member.</param>
        /// <param name="value">The value.</param>
        /// <returns><c>true</c> if the value was retrieved</returns>
        public virtual bool TryGetValue(TemplateContext? context, SourceSpan span, string member, out object? value)
        {
            InternalValue internalValue;
            var result = Store.TryGetValue(member, out internalValue);
            value = internalValue.Value;
            return result;
        }

        /// <summary>
        /// Gets the value for the specified member and type.
        /// </summary>
        /// <typeparam name="T">Type of the expected member</typeparam>
        /// <param name="name">The name of the member.</param>
        /// <returns>The value or default{T} if the value is different. Note that this method will override the value in this instance if the value doesn't match the type {T}.</returns>
        public T? GetSafeValue<T>(string name)
        {
            return GetSafeValue(name, default(T));
        }

        /// <summary>
        /// Gets the value for the specified member and type.
        /// </summary>
        /// <typeparam name="T">Type of the expected member</typeparam>
        /// <param name="name">The name of the member.</param>
        /// <param name="defaultValue">Default value used if the value is not set or not of the expected type.</param>
        /// <returns>The value or <paramref name="defaultValue"/> if the value is different. Note that this method will override the value in this instance if the value doesn't match the type {T}.</returns>
        public T GetSafeValue<T>(string name, T defaultValue)
        {
            if (name is null) throw new ArgumentNullException(nameof(name));
            object? obj = this[name];
            // If value is null, the property does no exist,
            // so we can safely return immediately with the default value
            if (obj is null)
            {
                return defaultValue;
            }
            if (!(obj is T))
            {
                obj = defaultValue;
                this[name] = obj;
            }
            return obj is T typedValue ? typedValue : defaultValue;
        }

        bool IDictionary<string, object?>.TryGetValue(string key, out object? value)
        {
            return TryGetValue(null, new SourceSpan(), key, out value);
        }

        public virtual object? this[string key]
        {
            get
            {
                if (key is null) throw new ArgumentNullException(nameof(key));
                object? value;
                TryGetValue(null, new SourceSpan(), key, out value);
                return value;
            }
            set
            {
                if (key is null) throw new ArgumentNullException(nameof(key));
                this.AssertNotReadOnly();
                TrySetValue(null, new SourceSpan(), key, value, false);
            }
        }

        public ICollection<string> Keys => Store.Keys;
        ICollection IDictionary.Values
        {
            get { return ((IDictionary) Store).Values; }
        }

        ICollection IDictionary.Keys
        {
            get { return ((IDictionary) Store).Keys; }
        }

        public ICollection<object?> Values
        {
            get { return Store.Values.Select(val => val.Value).ToList(); }
        }

        /// <summary>
        /// Determines whether the specified member is read-only.
        /// </summary>
        /// <param name="member">The member.</param>
        /// <returns><c>true</c> if the specified member is read-only</returns>
        public virtual bool CanWrite(string member)
        {
            InternalValue internalValue;
            Store.TryGetValue(member, out internalValue);
            return !internalValue.IsReadOnly;
        }

        /// <summary>
        /// Sets the value and readonly state of the specified member. This method overrides previous readonly state.
        /// </summary>
        /// <param name="context">The active template context, or <c>null</c> when accessed outside template evaluation.</param>
        /// <param name="span"></param>
        /// <param name="member">The member.</param>
        /// <param name="value">The value.</param>
        /// <param name="readOnly">if set to <c>true</c> the value will be read only.</param>
        public virtual bool TrySetValue(TemplateContext? context, SourceSpan span, string member, object? value, bool readOnly)
        {
            if (!CanWrite(member)) return false;
            this.AssertNotReadOnly();
            Store[member] = new InternalValue(value, readOnly);
            return true;
        }

        public void SetValue(string member, object? value, bool readOnly)
        {
            this.AssertNotReadOnly();
            Store[member] = new InternalValue(value, readOnly);
        }

        public void Add(string key, object? value)
        {
            this.AssertNotReadOnly();
            Store.Add(key, new InternalValue(value, false));
        }

        public bool ContainsKey(string key)
        {
            return Contains(key);
        }

        /// <summary>
        /// Removes the specified member from this object.
        /// </summary>
        /// <param name="member">The member.</param>
        /// <returns><c>true</c> if it was removed</returns>
        public virtual bool Remove(string member)
        {
            this.AssertNotReadOnly();
            return Store.Remove(member);
        }

        /// <summary>
        /// Sets to read only the specified member.
        /// </summary>
        /// <param name="member">The member.</param>
        /// <param name="readOnly">if set to <c>true</c> the value will be read only.</param>
        public virtual void SetReadOnly(string member, bool readOnly)
        {
            this.AssertNotReadOnly();
            InternalValue internalValue;
            if (Store.TryGetValue(member, out internalValue))
            {
                internalValue.IsReadOnly = readOnly;
                Store[member] = internalValue;
            }
        }

        private static bool IsSimpleKey(string key)
        {
            if (string.IsNullOrEmpty(key)) return false;

            var c = key[0];
            if (!(char.IsLetter(key[0]) || c == '_')) return false;

            for (int i = 1; i < key.Length; i++)
            {
                c = key[i];
                if (!(char.IsLetterOrDigit(c) || c == '_')) return false;
            }
            return true;
        }

        public virtual string ToString(string? format, IFormatProvider? formatProvider)
        {
            var context = formatProvider as TemplateContext;
            if (context is not null && !context.IsObjectToStringActive)
            {
                // Bypass host overrides that may themselves call this formatter.
                return context.ObjectToStringCore(this, false, formatScriptObject: true) ?? string.Empty;
            }
            return ToStringCore(formatProvider);
        }

        [ThreadStatic]
        private static HashSet<ScriptObject>? _activeToString;

        [ThreadStatic]
        private static int _standaloneToStringLimit;

        [ThreadStatic]
        private static int _standaloneToStringDepth;

        internal string ToStringCore(IFormatProvider? formatProvider)
        {
            var active = _activeToString ??= new HashSet<ScriptObject>(ScriptObjectCloneContext.ObjectReferenceEqualityComparer.Default);
            var context = formatProvider as TemplateContext;
            if (context is not null)
            {
                RuntimeHelpers.EnsureSufficientExecutionStack();
                if (!active.Add(this))
                {
                    throw ScriptRuntimeException.MarkAsLimitException(new InvalidOperationException("Structure is too deeply nested or contains reference loops."));
                }

                try
                {
                    var result = new StringBuilder();
                    if (!context.TryAppendToString(result, "{")) return result.ToString();
                    bool isFirst = true;
                    foreach (var item in this)
                    {
                        context.CheckAbort();
                        if (!isFirst)
                        {
                            if (!context.TryAppendToString(result, ", ")) return result.ToString();
                        }
                        if (IsSimpleKey(item.Key))
                        {
                            if (!context.TryAppendToString(result, item.Key)) return result.ToString();
                        }
                        else
                        {
                            if (!context.TryAppendToString(result, context.ObjectToStringNested(item.Key, result.Length))) return result.ToString();
                        }
                        if (!context.TryAppendToString(result, ": ")) return result.ToString();
                        if (!context.TryAppendToString(result, context.ObjectToStringNested(item.Value, result.Length))) return result.ToString();
                        isFirst = false;
                    }
                    context.TryAppendToString(result, "}");
                    return result.ToString();
                }
                finally
                {
                    active.Remove(this);
                }
            }

            // Standalone ToString (without TemplateContext): enforce DefaultLimitToString across the whole
            // object graph so shared-reference DAGs cannot expand exponentially and exhaust memory.
            var isTopLevel = _standaloneToStringDepth == 0;
            var limit = isTopLevel ? TemplateContext.DefaultLimitToString : _standaloneToStringLimit;
            var standaloneResult = new StringBuilder();
            _standaloneToStringDepth++;
            bool completed;
            try
            {
                completed = AppendStandalone(standaloneResult, formatProvider, active, limit);
            }
            finally
            {
                _standaloneToStringDepth--;
            }
            if (!completed && isTopLevel)
            {
                standaloneResult.Append("...");
            }
            return standaloneResult.ToString();
        }

        private bool AppendStandalone(StringBuilder result, IFormatProvider? formatProvider, HashSet<ScriptObject> active, int limit)
        {
            RuntimeHelpers.EnsureSufficientExecutionStack();

            if (!active.Add(this))
            {
                throw ScriptRuntimeException.MarkAsLimitException(new InvalidOperationException("Structure is too deeply nested or contains reference loops."));
            }

            try
            {
                if (!Append("{")) return false;
                bool isFirst = true;
                foreach (var item in this)
                {
                    if (!isFirst)
                    {
                        if (!Append(", ")) return false;
                    }
                    if (IsSimpleKey(item.Key))
                    {
                        if (!Append(item.Key)) return false;
                    }
                    else
                    {
                        var remainingForKey = Math.Max(0, limit - result.Length);
                        var keyToEscape = item.Key.Length > remainingForKey ? item.Key.Substring(0, remainingForKey) : item.Key;
                        if (!Append($"\"{StringFunctions.Escape(keyToEscape)}\"")) return false;
                    }
                    if (!Append(": ")) return false;

                    var value = item.Value;
                    if (value is ScriptObject childObject && childObject.GetType() == typeof(ScriptObject))
                    {
                        if (!childObject.AppendStandalone(result, formatProvider, active, limit)) return false;
                    }
                    else if (value is string text)
                    {
                        if (!Append(text)) return false;
                    }
                    else if (value is IFormattable formattable)
                    {
                        var previousLimit = _standaloneToStringLimit;
                        _standaloneToStringLimit = Math.Max(0, limit - result.Length);
                        string? formatted;
                        try
                        {
                            formatted = formattable.ToString(null, formatProvider);
                        }
                        finally
                        {
                            _standaloneToStringLimit = previousLimit;
                        }
                        if (!Append(formatted)) return false;
                    }
                    else
                    {
                        if (!Append(value?.ToString())) return false;
                    }
                    isFirst = false;
                }
                return Append("}");

                bool Append(string? text)
                {
                    if (text is null || text.Length == 0)
                    {
                        return result.Length < limit;
                    }
                    var remaining = (long)limit - result.Length;
                    if (text.Length >= remaining)
                    {
                        if (remaining > 0)
                        {
                            result.Append(text, 0, (int)remaining);
                        }
                        return false;
                    }
                    result.Append(text);
                    return true;
                }
            }
            finally
            {
                active.Remove(this);
            }
        }

        public string ToString(IFormatProvider formatProvider)
        {
            return ToString(null, formatProvider);
        }

        public sealed override string ToString()
        {
            return ToString(null, null);
        }

        public virtual void CopyTo(ScriptObject dest)
        {
            if (dest is null) throw new ArgumentNullException(nameof(dest));
            dest.AssertNotReadOnly();
            foreach (var keyPair in Store)
            {
                dest.Store[keyPair.Key] = keyPair.Value;
            }
        }

        /// <summary>
        /// Clones the content of this object.
        /// </summary>
        /// <param name="deep">If set to <c>true</c> all <see cref="IScriptObject"/> members will be cloned and copied recursively while preserving object graph cycles and shared references.</param>
        public virtual IScriptObject Clone(bool deep)
        {
            if (!deep)
            {
                var shallowCopy = (ScriptObject)MemberwiseClone();
                shallowCopy.Store = new Dictionary<string, InternalValue>(Store.Count, Store.Comparer);
                foreach (var keyPair in Store)
                {
                    shallowCopy.Store[keyPair.Key] = keyPair.Value;
                }
                return shallowCopy;
            }

            var cloned = ScriptObjectCloneContext.GetOrCreate(this, out var existing);
            if (existing is not null)
            {
                return existing;
            }

            var toObject = (ScriptObject)MemberwiseClone();
            toObject.Store = new Dictionary<string, InternalValue>(Store.Count, Store.Comparer);
            cloned[this] = toObject;

            foreach (var keyPair in Store)
            {
                var value = keyPair.Value.Value;
                if (value is IScriptObject fromObject)
                {
                    value = ScriptObjectCloneContext.CloneChild(fromObject, cloned);
                }
                toObject.Store[keyPair.Key] = new InternalValue(value, keyPair.Value.IsReadOnly);
            }

            return toObject;
        }

        public IEnumerator<KeyValuePair<string, object?>> GetEnumerator()
        {
            foreach (var item in Store)
            {
                yield return new KeyValuePair<string, object?>(item.Key, item.Value.Value);
            }
        }

        IEnumerator IEnumerable.GetEnumerator()
        {
            return GetEnumerator();
        }

        /// <summary>
        /// Creates a <see cref="ScriptObject"/> by importing from the specified object. See remarks.
        /// </summary>
        /// <param name="obj">The object or a type.</param>
        /// <returns>A script object</returns>
        /// <remarks>
        /// <ul>
        /// <li>If <paramref name="obj"/> is a <see cref="System.Type"/>, this method will import only the static field/properties of the specified object.</li>
        /// <li>If <paramref name="obj"/> is a <see cref="ScriptObject"/>, this method will import the members of the specified object into the new object.</li>
        /// <li>If <paramref name="obj"/> is a plain object, this method will import the public fields/properties of the specified object into the <see cref="ScriptObject"/>.</li>
        /// </ul>
        /// </remarks>
        [ScriptMemberIgnore]
        [RequiresUnreferencedCode("ScriptObject.From uses reflection to import members from the specified object.")]
        public static ScriptObject From(object? obj)
        {
            var scriptObject = new ScriptObject();
            scriptObject.Import(obj);
            return scriptObject;
        }

        /// <summary>
        /// Determines whether the specified object is importable by the method the various Import methods.
        /// </summary>
        /// <param name="obj">The object.</param>
        /// <returns><c>true</c> if the object is importable; <c>false</c> otherwise</returns>
        [ScriptMemberIgnore]
        public static bool IsImportable(object obj)
        {
            if (obj is null)
            {
                return true;
            }

            var typeInfo = (obj as Type ?? obj.GetType());
            return !(obj is string || typeInfo.IsPrimitive || typeInfo == typeof(decimal) || typeInfo.IsEnum || typeInfo.IsArray);
        }

        void ICollection<KeyValuePair<string, object?>>.Add(KeyValuePair<string, object?> item)
        {
            Add(item.Key, item.Value);
        }

        bool ICollection<KeyValuePair<string, object?>>.Contains(KeyValuePair<string, object?> item)
        {
            return Store.TryGetValue(item.Key, out var value) && Equals(value.Value, item.Value);
        }

        void ICollection<KeyValuePair<string, object?>>.CopyTo(KeyValuePair<string, object?>[] array, int arrayIndex)
        {
            if (array is null)
                throw new ArgumentNullException(nameof(array));
            if (arrayIndex > array.Length)
                throw new ArgumentOutOfRangeException(nameof(arrayIndex), arrayIndex, "The arrayIndex parameter is larger than the array's length.");
            if (array.Length - arrayIndex < Count)
                throw new ArgumentException("The array is too small to fit.", nameof(array));
            var count = Count;
            var store = Store;
            foreach (var pair in Store)
                array[arrayIndex++] = new KeyValuePair<string, object?>(pair.Key, pair.Value.Value);
        }

        bool ICollection<KeyValuePair<string, object?>>.Remove(KeyValuePair<string, object?> item)
        {
            if (Store.TryGetValue(item.Key, out var value) && Equals(value.Value, item.Value))
            {
                Remove(item.Key);
                return true;
            }
            return false;
        }

        bool ICollection<KeyValuePair<string, object?>>.IsReadOnly => IsReadOnly;

        internal struct InternalValue
        {
            public InternalValue(object? value, bool isReadOnly)
            {
                Value = value;
                IsReadOnly = isReadOnly;
            }

            public InternalValue(object? value) : this()
            {
                Value = value;
            }

            public object? Value { get; }

            public bool IsReadOnly { get; set; }
        }

    }

    internal static class ScriptObjectCloneContext
    {
        // Pass the map through the virtual Clone(bool) call only to the intended child.
        // An independent clone started by user code (e.g. creating a context) needs its own map.
        [ThreadStatic]
        private static (IScriptObject? Source, Dictionary<IScriptObject, IScriptObject>? Map) _pending;

        internal static Dictionary<IScriptObject, IScriptObject> GetOrCreate(IScriptObject source, out IScriptObject? existing)
        {
            var map = _pending.Map;
            if (map is not null && map.TryGetValue(source, out existing))
            {
                // A custom clone can call back into an ancestor directly.
                return map;
            }

            RuntimeHelpers.EnsureSufficientExecutionStack();
            existing = null;
            return map is not null && ReferenceEquals(source, _pending.Source)
                ? map
                : new Dictionary<IScriptObject, IScriptObject>(ObjectReferenceEqualityComparer.Default);
        }

        internal static IScriptObject CloneChild(IScriptObject source, Dictionary<IScriptObject, IScriptObject> map)
        {
            if (map.TryGetValue(source, out var existing))
            {
                return existing;
            }

            var previous = _pending;
            _pending = (source, map);
            try
            {
                // An override can return a different object from the one registered by base.Clone.
                return map[source] = source.Clone(true);
            }
            finally
            {
                _pending = previous;
            }
        }

        internal sealed class ObjectReferenceEqualityComparer : IEqualityComparer<object>
        {
            internal static readonly ObjectReferenceEqualityComparer Default = new ObjectReferenceEqualityComparer();

            public new bool Equals(object? x, object? y) => ReferenceEquals(x, y);

            public int GetHashCode(object obj) => RuntimeHelpers.GetHashCode(obj);
        }
    }
}
