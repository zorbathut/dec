using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using NUnit.Framework;

namespace DecUtilLib
{
    // Things some test runtimes lack. The WebAssembly test hosts (test/wasm) declare what their runtime lacks; everything else declares nothing, and so must have everything.
    public enum Capability
    {
        // Compiling C# at runtime with Roslyn, which needs assemblies on disk.
        RuntimeCompile,

        // Starting threads.
        Threads,

        // Dec's own source tree, for tests that scan it.
        SourceTree,

        // A stack deep enough for the suite's deliberately deep data; the wasm interpreters' isn't. Declared only, since running out can't be probed without crashing.
        DeepStack,

        // Dec's stack guard catching deep data before the stack runs out; ARCHITECTURE.md "Stack Exhaustion" lists the runtimes where it can't. Declared only, for the same reason.
        GuardReliable,

        // A collector that frees an unreachable object once collections run; AOT-compiled wasm scans conservatively, and a stale stack word can keep one alive. Declared only, since retention can't be told apart from a leak.
        PreciseGc,
    }

    // Tests that need a capability call Require (or Present, to choose a fallback), rather than checking the platform themselves. A capability the build declares missing skips the test; one that's missing without being declared fails it, as does one declared missing that turns out to be there, so a misdetection can't silently shrink the suite. See test/wasm/README.md "Capabilities".
    [System.Diagnostics.CodeAnalysis.ExcludeFromCodeCoverage]
    public static class Capabilities
    {
        // The entry assembly's AssemblyMetadata entry listing the capabilities it lacks, comma-separated; test/wasm/Variant.props writes it.
        public const string MetadataKey = "DecTestMissingCapabilities";

        // The ignore reason Require gives, followed by the capability's name; the wasm runner counts skips by it.
        public const string IgnorePrefix = "Capability unavailable: ";

        private static readonly Lazy<Capability[]> Declared = new Lazy<Capability[]>(ReadDeclared);
        private static readonly Lazy<bool> ThreadsProbe = new Lazy<bool>(ProbeThreads);
        private static readonly Lazy<string> RepoRootProbe = new Lazy<string>(ProbeRepoRoot);

        public static void Require(Capability capability)
        {
            if (!Present(capability))
            {
                Assert.Ignore(IgnorePrefix + capability);
            }
        }

        // Whether the capability is here, failing the test if that disagrees with what the build declared.
        public static bool Present(Capability capability)
        {
            switch (Judge(Declared.Value.Contains(capability), Probe(capability)))
            {
                case Verdict.Present:
                    return true;
                case Verdict.Missing:
                    return false;
                case Verdict.DeclaredButPresent:
                    Assert.Fail($"Capability {capability} is declared missing ({MetadataKey}) but is available; fix the declaration so the tests that need it run.");
                    return false;
                default:
                    Assert.Fail($"Capability {capability} is unavailable, but this build doesn't declare it missing ({MetadataKey}); either the runtime lost it or the probe is wrong.");
                    return false;
            }
        }

        public enum Verdict
        {
            Present,
            Missing,
            DeclaredButPresent,
            UndeclaredMissing,
        }

        // probed is null for a capability that can only be declared, which then is whatever the declaration says.
        public static Verdict Judge(bool declaredMissing, bool? probed)
        {
            if (declaredMissing)
            {
                return probed == true ? Verdict.DeclaredButPresent : Verdict.Missing;
            }

            return probed == false ? Verdict.UndeclaredMissing : Verdict.Present;
        }

        // The repository root, found by walking up from the working directory; null when there's no source tree.
        public static string RepoRoot
        {
            get
            {
                return RepoRootProbe.Value;
            }
        }

        // null for capabilities that can only be declared.
        private static bool? Probe(Capability capability)
        {
            switch (capability)
            {
                case Capability.RuntimeCompile:
                    return !string.IsNullOrEmpty(typeof(object).Assembly.Location);
                case Capability.Threads:
                    return ThreadsProbe.Value;
                case Capability.SourceTree:
                    return RepoRootProbe.Value != null;
                case Capability.DeepStack:
                case Capability.GuardReliable:
                case Capability.PreciseGc:
                    return null;
                default:
                    throw new ArgumentOutOfRangeException(nameof(capability), capability, "unknown capability");
            }
        }

        private static Capability[] ReadDeclared()
        {
            var entry = Assembly.GetEntryAssembly();
            if (entry == null)
            {
                return new Capability[0];
            }

            var attribute = entry.GetCustomAttributes<AssemblyMetadataAttribute>().SingleOrDefault(attr => attr.Key == MetadataKey);
            if (attribute == null || string.IsNullOrEmpty(attribute.Value))
            {
                return new Capability[0];
            }

            return attribute.Value.Split(',').Select(name =>
            {
                if (!Enum.TryParse<Capability>(name.Trim(), out var capability))
                {
                    throw new InvalidOperationException($"{entry.GetName().Name} declares unknown capability `{name}` in {MetadataKey}");
                }
                return capability;
            }).ToArray();
        }

        private static bool ProbeThreads()
        {
            try
            {
                var thread = new Thread(() => { });
                thread.Start();
                thread.Join();
                return true;
            }
            catch (PlatformNotSupportedException)
            {
                return false;
            }
        }

        private static string ProbeRepoRoot()
        {
            var dir = new DirectoryInfo(Environment.CurrentDirectory);
            while (dir != null && !File.Exists(Path.Combine(dir.FullName, "src", "dec.csproj")))
            {
                dir = dir.Parent;
            }
            return dir?.FullName;
        }
    }
}
