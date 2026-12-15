using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework.Api;
using NUnit.Framework.Interfaces;
using NUnit.Framework.Internal;

namespace DecTestWasm
{
    // Runs one test assembly in-process with NUnit's own engine and prints a report ending in the DEC-TEST-EXIT sentinel, which util/wasm/run.py reads. Arguments: --list prints every discovered case, sorted, for diffing against the desktop `dotnet test --list-tests`.
    public static class Program
    {
        private const string Sentinel = "DEC-TEST-EXIT:";

        public static int Main(string[] args)
        {
            int failures;
            try
            {
                failures = Run(args.Contains("--list"));
            }
            catch (Exception e)
            {
                Console.WriteLine($"HOST FAILURE: {e}");
                failures = 1;
            }

            // The last line, which the drivers wait for; Node also gets it as the exit code.
            Console.WriteLine($"{Sentinel}{Math.Min(failures, 255)}");
            Console.Out.Flush();
            return Math.Min(failures, 255);
        }

        private static string HostMetadata(string key)
        {
            var value = typeof(Program).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().SingleOrDefault(attr => attr.Key == key)?.Value;
            if (string.IsNullOrEmpty(value))
            {
                throw new InvalidOperationException($"the host was built without its {key} metadata (test/wasm/Variant.props)");
            }
            return value;
        }

        private static int Run(bool list)
        {
            var suiteName = HostMetadata("DecTestSuite");
            Console.WriteLine($"suite {suiteName} on {HostMetadata("DecTestVariant")}, declared missing: {HostMetadata(DecUtilLib.Capabilities.MetadataKey)}");

            var suite = Assembly.Load(suiteName);
            ExtractData(suite);
            CheckCultures();

            var runner = new NUnitTestAssemblyRunner(new DefaultTestAssemblyBuilder());
            var settings = new Dictionary<string, object>
            {
                // Nothing in wasm may start NUnit's own worker or event threads; the threaded cell could, but runs the same way so the cells differ only in the runtime.
                { "RunOnMainThread", true },
                { "SynchronousEvents", true },
                { "NumberOfTestWorkers", 0 },
            };

            // By name: Load(Assembly) reads the assembly's CodeBase, which is null in wasm.
            var loaded = runner.Load(suiteName, settings);
            if (loaded.RunState != RunState.Runnable)
            {
                throw new InvalidOperationException($"NUnit couldn't load {suiteName} ({loaded.RunState}): {loaded.Properties.Get(PropertyNames.SkipReason) ?? "no reason recorded"}");
            }

            // NUnit discovers fixtures only in the assembly it loads, so the recorder_enumerator suite doesn't pick up test/unit's, which it references; the desktop run of that suite doesn't run them either.
            var filter = TestFilter.Empty;
            int discovered = runner.CountTestCases(filter);
            if (discovered == 0)
            {
                throw new InvalidOperationException($"NUnit found no tests in {suiteName}; the test sources didn't reach the assembly");
            }

            if (list)
            {
                var leaves = new List<ITest>();
                CollectLeaves(loaded, leaves);
                foreach (var name in leaves.Where(filter.Pass).Select(test => test.FullName).OrderBy(name => name, StringComparer.Ordinal))
                {
                    Console.WriteLine($"LIST {name}");
                }
            }

            var listener = new Listener(Console.Out);
            var result = runner.Run(listener, filter);

            int failures = result.FailCount;
            int executed = result.PassCount + result.FailCount + result.SkipCount + result.InconclusiveCount + result.WarningCount;
            if (executed != discovered)
            {
                // A shortfall means cases were dropped somewhere between discovery and the run, which would otherwise look like a pass.
                Console.WriteLine($"CROSS-CHECK FAILED: discovered {discovered} cases but {executed} reported a result");
                failures += 1;
            }

            if (failures == 0 && result.ResultState.Status == TestStatus.Failed)
            {
                // A failure in a fixture's one-time setup or teardown fails no single case.
                Console.WriteLine($"SUITE-LEVEL FAILURE: {result.Message}");
                failures += 1;
            }

            foreach (var group in listener.Skips.GroupBy(reason => reason).OrderBy(group => group.Key, StringComparer.Ordinal))
            {
                Console.WriteLine($"SKIPPED {group.Count()}: {group.Key}");
            }

            Console.WriteLine($"total: {executed}, passed: {result.PassCount}, failed: {result.FailCount}, skipped: {result.SkipCount}, inconclusive: {result.InconclusiveCount}, warnings: {result.WarningCount}");
            return failures;
        }

        // wasm has no disk: the suite carries its data/ tree as resources named testdata:<path>, extracted here into the in-memory filesystem, with the working directory where the suite's walk up to data/ finds it.
        private static void ExtractData(Assembly suite)
        {
            const string prefix = "testdata:";
            const string root = "/work";

            var names = suite.GetManifestResourceNames().Where(name => name.StartsWith(prefix, StringComparison.Ordinal)).ToArray();
            if (names.Length == 0)
            {
                throw new InvalidOperationException($"{suite.GetName().Name} carries no {prefix} resources; its data directory didn't reach the build");
            }

            foreach (var name in names)
            {
                var path = Path.Combine(root, name.Substring(prefix.Length).Replace('\\', '/'));
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                using (var source = suite.GetManifestResourceStream(name))
                using (var destination = File.Create(path))
                {
                    source.CopyTo(destination);
                }
            }

            Environment.CurrentDirectory = root;
            Console.WriteLine($"extracted {names.Length} data files");
        }

        // The suite's culture tests pass trivially if a culture silently falls back to invariant data, as it does when the build's ICU lacks it.
        private static void CheckCultures()
        {
            if (new CultureInfo("hu-HU").NumberFormat.NumberDecimalSeparator != ",")
            {
                throw new InvalidOperationException("hu-HU has no culture data; the build needs full ICU (BlazorWebAssemblyLoadAllGlobalizationData)");
            }

            if (!new CultureInfo("he-IL").TextInfo.IsRightToLeft)
            {
                throw new InvalidOperationException("he-IL has no culture data; the build needs full ICU (BlazorWebAssemblyLoadAllGlobalizationData)");
            }
        }

        private static void CollectLeaves(ITest test, List<ITest> leaves)
        {
            if (!test.IsSuite)
            {
                leaves.Add(test);
                return;
            }

            foreach (var child in test.Tests)
            {
                CollectLeaves(child, leaves);
            }
        }

        private sealed class Listener : ITestListener
        {
            // NUnit redirects Console into per-test capture during the run; progress goes to the real writer, so a crash's last START line names the test that died.
            private readonly TextWriter output;

            public readonly List<string> Skips = new List<string>();

            public Listener(TextWriter output)
            {
                this.output = output;
            }

            public void TestStarted(ITest test)
            {
                if (!test.IsSuite)
                {
                    output.WriteLine($"START {test.FullName}");
                }
            }

            public void TestFinished(ITestResult result)
            {
                if (result.Test.IsSuite)
                {
                    return;
                }

                switch (result.ResultState.Status)
                {
                    case TestStatus.Failed:
                        output.WriteLine($"FAIL {result.Test.FullName}: {result.Message}");
                        if (!string.IsNullOrEmpty(result.StackTrace))
                        {
                            output.WriteLine(result.StackTrace);
                        }
                        break;
                    case TestStatus.Skipped:
                        // Capability skips are tallied by capability; any other skip is named, so an [Ignore] stays visible.
                        var message = result.Message ?? "";
                        Skips.Add(message.StartsWith(DecUtilLib.Capabilities.IgnorePrefix, StringComparison.Ordinal) ? message : $"{result.Test.FullName}: {message}");
                        break;
                }
            }

            public void TestOutput(TestOutput output)
            {
            }

            public void SendMessage(TestMessage message)
            {
            }
        }
    }
}
