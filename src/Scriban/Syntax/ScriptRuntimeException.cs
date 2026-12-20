// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

#nullable enable

using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Threading;
using Scriban.Helpers;
using Scriban.Parsing;

namespace Scriban.Syntax
{
#if SCRIBAN_PUBLIC
    public
#else
    internal
#endif
    class ScriptRuntimeException : Exception
    {
        private static readonly object LimitExceptionDataKey = new object();

        public ScriptRuntimeException(SourceSpan span, string message) : base(message)
        {
            Span = span;
        }

        public ScriptRuntimeException(SourceSpan span, string message, Exception? innerException) : base(message, innerException)
        {
            Span = span;
            // Keep cancellation and limit semantics when adding source context (e.g. include loaders).
            IsLimitException = innerException is not null && IsLimitOrAbortException(innerException);
        }

        internal bool IsLimitException { get; set; }

        internal bool ShouldBypassRenderRuntimeException => IsLimitException || this is ScriptAbortException;

        internal static ScriptRuntimeException CreateLimitException(SourceSpan span, string message, Exception? innerException = null)
        {
            return innerException is null
                ? new ScriptRuntimeException(span, message) { IsLimitException = true }
                : new ScriptRuntimeException(span, message, innerException) { IsLimitException = true };
        }

        internal static T MarkAsLimitException<T>(T exception) where T : Exception
        {
            exception.Data[LimitExceptionDataKey] = true;
            return exception;
        }

        internal static bool IsLimitOrAbortException(Exception exception)
        {
            if (exception is ScriptAbortException
                || exception is OperationCanceledException
                || exception is RegexMatchTimeoutException
                || exception is InsufficientExecutionStackException)
            {
                return true;
            }

            if (exception is ScriptRuntimeException scriptException && scriptException.IsLimitException)
            {
                return true;
            }

            return exception.Data.Contains(LimitExceptionDataKey);
        }

        public SourceSpan Span { get; }

        public override string Message
        {
            get
            {
                return new LogMessage(ParserMessageType.Error, Span, base.Message).ToString();
            }
        }
        public static bool EnableDisplayInnerException
        {
            get;
            set;
        }

        /// <summary>
        /// Provides the exception message without the source span prefix.
        /// </summary>
        public string OriginalMessage
        {
            get
            {
                return base.Message;
            }
        }

        public override string ToString()
        { 
            if (ScriptRuntimeException.EnableDisplayInnerException && InnerException is not null)
            {
                return base.ToString();
            }

            return Message;
        }
    }
#if SCRIBAN_PUBLIC
    public
#else
    internal
#endif
    class ScriptAbortException : ScriptRuntimeException
    {
        public ScriptAbortException(SourceSpan span, CancellationToken cancellationToken) : this(span, "The operation was cancelled", cancellationToken)
        {
            CancellationToken = cancellationToken;
        }

        public ScriptAbortException(SourceSpan span, string message, CancellationToken cancellationToken) : base(span, message)
        {
            CancellationToken = cancellationToken;
        }

        public CancellationToken CancellationToken { get; }
    }

#if SCRIBAN_PUBLIC
    public
#else
    internal
#endif
    class ScriptParserRuntimeException : ScriptRuntimeException
    {
        public ScriptParserRuntimeException(SourceSpan span, string message, LogMessageBag parserMessages) : this(span, message, parserMessages, null)
        {
        }

        public ScriptParserRuntimeException(SourceSpan span, string message, LogMessageBag parserMessages, Exception? innerException) : base(span, message, innerException)
        {
            if (parserMessages is null) throw new ArgumentNullException(nameof(parserMessages));
            ParserMessages = parserMessages;
        }

        public LogMessageBag ParserMessages { get; }

        public override string Message
        {
            get
            {
                return $"{base.Message} Parser messages:\n {ParserMessages}";
            }
        }

    }
}
