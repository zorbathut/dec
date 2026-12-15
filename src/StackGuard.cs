using System;
using System.Runtime.CompilerServices;

namespace Dec
{
    // Thrown where Dec's recursion finds the stack nearly exhausted, and caught only at the entry point of the operation, which reports it from a shallow stack. Nothing between may report it: on small-stack runtimes (Mono's wasm interpreter) the margin left at the throw is a few levels, too thin to run an error handler in. See ARCHITECTURE.md "Stack Exhaustion".
    internal sealed class StackGuardException : Exception
    {
        // Where the guard tripped, when reading; checksum reports no location, since formatting a writer path walks the whole deep chain again.
        private readonly ReaderNodeParseable readerNode;

        internal StackGuardException(ReaderNodeParseable readerNode)
        {
            this.readerNode = readerNode;
        }

        // Only call this from the entry point, which has the stack to spare.
        internal string Report(string abandoned)
        {
            var location = readerNode != null ? $"{readerNode.GetContext()}: " : "";
            return $"{location}Data is nested too deeply for this runtime's stack, so {abandoned} was abandoned. Long chains of objects that aren't shared are the usual cause; recording links with `.Shared()` lets Dec store them as references instead of nesting them.";
        }
    }

    // One per guarded operation, shared by every copy of the operation's state. It keeps the first trip even if user code catches the exception on its way out, so the entry point still reports and abandons rather than returning a silently truncated result.
    internal sealed class StackGuardState
    {
        internal StackGuardException Tripped;

        // For an entry point about to act on what it parsed (run setup functions, return the result): a trip that user code swallowed stops it here.
        internal void ThrowIfTripped()
        {
            if (Tripped != null)
            {
                throw Tripped;
            }
        }
    }

    internal static class StackGuard
    {
        internal static void Check(StackGuardState state, ReaderNodeParseable node)
        {
            if (!RuntimeHelpers.TryEnsureSufficientExecutionStack())
            {
                var exception = new StackGuardException(node);
                if (state != null && state.Tripped == null)
                {
                    state.Tripped = exception;
                }
                throw exception;
            }
        }
    }
}
