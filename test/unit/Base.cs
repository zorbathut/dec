using System;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;

namespace DecTest
{
    [TestFixture]
    public partial class Base
    {
        [SetUp] [TearDown]
        public void Clean()
        {
            // Turns out Hebrew is basically the worst-case scenario for parsing of this sort.
            System.Threading.Thread.CurrentThread.CurrentCulture = new System.Globalization.CultureInfo("he-IL");

            // But reset stuff just in case.
            Dec.Config.CultureInfo = new System.Globalization.CultureInfo("en-US");

            // The mode the docs tell users to avoid, because the suite wants each platform tested at its own limits: the wasm cells at the browser's, desktop at desktop's.
            Dec.Config.SetEnvironmentLimits(Dec.Config.EnvironmentLimits.PlatformLimitsOptimal);
            Dec.Config.TestPlatformBrowser = null;
            Dec.Config.TestStackSplitDepth = null;
            Dec.Config.TestStackCeilingDepth = null;
            Dec.Config.CompatTypeLookup = null;
            Dec.Config.CompatDecLookup = null;

            // flatten these entirely for the sake of tests that don't list anything
            UpdateTestParameters(new Dec.Config.UnitTestParameters { explicitTypes = new Type[] {}, explicitConverters = new Type[] {}, explicitStaticRefs = new Type[] {}, explicitSetupScanTypes = new Type[] {}});

            // stop verifying things
            errorValidator = null;
            warningValidator = null;

            // we turn on error handling so that Clear can work even if we're in the wrong mode
            handlingErrors = true;

            Dec.Database.Clear();

            handlingWarnings = false;
            handledWarning = false;

            handlingErrors = false;
            handledError = false;

            withinExpect = false;

            Dec.Config.TestForceFallbackEmit = false;
            Dec.Config.TestChecksumSplitDepth = null;

            Dec.Config.UsingNamespaces = new string[0];

            AssertWrapper.Assert.FailureCallback = null;
        }

        [ThreadStatic] private static bool handlingWarnings;
        [ThreadStatic] private static bool handledWarning;

        [ThreadStatic] private static bool handlingErrors;
        [ThreadStatic] private static bool handledError;
        [ThreadStatic] private static Func<string, bool> errorValidator;
        [ThreadStatic] private static Func<string, bool> warningValidator;

        [SetUp]
        public void PrepHooks()
        {
            Dec.Config.InfoHandler = str =>
            {
                System.Diagnostics.Debug.Print(str);
                Console.WriteLine(str);

                // we forgot to do the string interpolation correctly
                Assert.IsFalse(str.Contains("{"));
                Assert.IsFalse(str.Contains("}"));
            };

            Dec.Config.WarningHandler = str =>
            {
                System.Diagnostics.Debug.Print(str);
                Console.WriteLine(str);

                // we forgot to do the string interpolation correctly
                Assert.IsFalse(str.Contains("{"));
                Assert.IsFalse(str.Contains("}"));

                // Check to see if this is considered a "valid" warning.
                Assert.IsTrue(warningValidator == null || warningValidator(str), $"Warning message validation failed: {str}");

                if (handlingWarnings)
                {
                    handledWarning = true;
                }
                else
                {
                    // Throw if we're not handling it - this way we get test failures
                    throw new ArgumentException(str);
                }
            };

            Dec.Config.ErrorHandler = str =>
            {
                System.Diagnostics.Debug.Print(str);
                Console.WriteLine(str);

                // we forgot to do the string interpolation correctly
                Assert.IsFalse(str.Contains("{"));
                Assert.IsFalse(str.Contains("}"));

                // Check to see if this is considered a "valid" error.
                Assert.IsTrue(errorValidator == null || errorValidator(str), $"Error message validation failed: {str}");

                if (str.Contains("Internal error", StringComparison.InvariantCultureIgnoreCase))
                {
                    throw new InvalidOperationException(str);
                }

                if (handlingErrors)
                {
                    // If we're handling it, don't throw - this way we can validate that fallback behavior is working right
                    handledError = true;
                }
                else
                {
                    // Throw if we're not handling it - this way we get test failures and can validate that exception-passing behavior is working right
                    throw new ArgumentException(str);
                }
            };

            Dec.Config.ExceptionHandler = e =>
            {
                Dec.Config.ErrorHandler(e.ToString());
            };

            PrepCwd();
        }

        internal static void UpdateTestParameters(Dec.Config.UnitTestParameters parameters)
        {
            typeof(Dec.Config).GetField("TestParameters", BindingFlags.NonPublic | BindingFlags.Static).SetValue(null, parameters);
        }

        // Public entry point for runtime-compiled test harnesses (golden tests) that can't access internal types.
        public static void UpdateTestParametersExplicitTypes(Type[] explicitTypes)
        {
            UpdateTestParameters(new Dec.Config.UnitTestParameters { explicitTypes = explicitTypes });
        }

        public static void UpdateTestRefEverything(bool testRefEverything)
        {
            typeof(Dec.Config).GetField("TestRefEverything", BindingFlags.NonPublic | BindingFlags.Static).SetValue(null, testRefEverything);
        }

        public static void UpdateTestForceFallbackEmit(bool testForceFallbackEmit)
        {
            typeof(Dec.Config).GetField("TestForceFallbackEmit", BindingFlags.NonPublic | BindingFlags.Static).SetValue(null, testForceFallbackEmit);
        }

        public static void PrepCwd()
        {
            // Find our data directory
            while (!Directory.Exists("data"))
            {
                Environment.CurrentDirectory = System.IO.Path.GetDirectoryName(Environment.CurrentDirectory);
            }
        }

        protected enum ExpectationType
        {
            Disallow,
            Tolerate,
            Expect,
        }
        [ThreadStatic] private static bool withinExpect;
        // Validators and ExpectationType interaction:
        // - Disallow: validator is ignored (must be null; no error/warning is expected at all).
        // - Tolerate: if an error/warning fires, it must match the validator; if none fires, fine.
        // - Expect: at least one error/warning must fire, and every fired one must match the validator.
        // [ThreadStatic] means the validator only covers the thread that called Expect*. Worker threads a test spawns (e.g. Threading.cs) don't see the test thread's; a test that expects errors on a worker calls Expect* on that worker (StackGuard.cs).
        protected void ExpectGeneral(Action action, string context, ExpectationType warning, Func<string, bool> warningValidator, ExpectationType error, Func<string, bool> errorValidator)
        {
            if (warning != ExpectationType.Disallow)
            {
                Assert.IsNotNull(warningValidator, $"ExpectGeneral in {context}: warningValidator is required when warning is {warning}");
            }

            if (error != ExpectationType.Disallow)
            {
                Assert.IsNotNull(errorValidator, $"ExpectGeneral in {context}: errorValidator is required when error is {error}");
            }

            Assert.IsFalse(withinExpect);
            withinExpect = true;

            // Check initial states based on expectations
            if (warning != ExpectationType.Disallow)
            {
                Assert.IsFalse(handlingWarnings, "Already handling warnings");
                handlingWarnings = true;
                handledWarning = false;
                Base.warningValidator = warningValidator;
            }

            if (error != ExpectationType.Disallow)
            {
                Assert.IsFalse(handlingErrors, "Already handling errors");
                handlingErrors = true;
                handledError = false;
                Base.errorValidator = errorValidator;
            }

            // Execute the action
            action();

            // Check for expected warnings
            if (warning == ExpectationType.Expect)
            {
                Assert.IsTrue(handlingWarnings);
                Assert.IsTrue(handledWarning, $"Expected warning in {context} but did not generate one");
            }

            // Check for expected errors
            if (error == ExpectationType.Expect)
            {
                Assert.IsTrue(handlingErrors);
                Assert.IsTrue(handledError, $"Expected error in {context} but did not generate one");
            }

            // Reset state for warnings
            if (warning != ExpectationType.Disallow)
            {
                handlingWarnings = false;
                handledWarning = false;
                Base.warningValidator = null;
            }

            // Reset state for errors
            if (error != ExpectationType.Disallow)
            {
                handlingErrors = false;
                handledError = false;
                Base.errorValidator = null;
            }

            withinExpect = false;
        }

        protected void ExpectWarnings(Action action, Func<string, bool> warningValidator, string context = "unlabeled context")
        {
            ExpectGeneral(action, context, ExpectationType.Expect, warningValidator, ExpectationType.Disallow, null);
        }

        protected void ExpectErrors(Action action, Func<string, bool> errorValidator, string context = "unlabeled context")
        {
            ExpectGeneral(action, context, ExpectationType.Disallow, null, ExpectationType.Expect, errorValidator);
        }

        // GC.GetAllocatedBytesForCurrentThread now and then counts a few KB of the thread's allocation buffer that nothing was allocated in, so a measurement at or over the limit is taken again, up to three times in all; a real allocation shows up on every attempt.
        protected static void AssertAllocatesLess(Func<long> measure, long limit, string message)
        {
            long extra = measure();
            for (int attempt = 1; attempt < 3 && extra >= limit; ++attempt)
            {
                extra = Math.Min(extra, measure());
            }

            Assert.Less(extra, limit, message);
        }

        protected void ExpectWarningsAndErrors(Action action,
            Func<string, bool> warningValidator, Func<string, bool> errorValidator, string context = "unlabeled context")
        {
            ExpectGeneral(action, context, ExpectationType.Expect, warningValidator, ExpectationType.Expect, errorValidator);
        }


        // Some stubs and universally-useful tools

        public class Stub { }
        public class StubDec : Dec.Dec { }
        public class StubRecordable : Dec.IRecordable
        {
            public void Record(Dec.Recorder record)
            {
                // lol
            }
        }
        public class StubRecordableInt : Dec.IRecordable
        {
            public int data;

            public void Record(Dec.Recorder record)
            {
                // different label to verify that it's going through the record system
                record.Record(ref data, "dataRecorded");
            }
        }
        // Every instance equals every other, so anything that tracks objects by equality instead of identity merges them.
        public class StubRecordableEqualsAlways : Dec.IRecordable
        {
            public int data;

            public void Record(Dec.Recorder record)
            {
                record.Record(ref data, "data");
            }

            public override bool Equals(object obj)
            {
                return obj is StubRecordableEqualsAlways;
            }

            public override int GetHashCode()
            {
                return 0;
            }
        }
        public struct StubStruct
        {
            public int data;
        }
        public struct StubStructRecordable : Dec.IRecordable
        {
            public int data;

            public void Record(Dec.Recorder record)
            {
                // different label to verify that it's going through the record system
                record.Record(ref data, "dataRecorded");
            }
        }

        public enum GenericEnum
        {
            Alpha,
            Beta,
            Gamma,
            Delta,
        }

        public static object CompileAndRun(string code, Assembly[] assemblies, string functionName, params object[] param)
        {
            string source = @"
                    using DecTest.AssertWrapper;

                    public static class TestClass
                    {
                        " + code + @"
                    }";

            var assembly = DecUtilLib.Compilation.Compile(source, assemblies);
            var t = assembly.GetType("TestClass");
            var m = t.GetMethod(functionName);

            return m.Invoke(null, param);
        }

        // Everything after here is designed for the Behavior tests, where we run tests in a variety of ways to test serialization.

        public enum ParserMode
        {
             // Don't do anything special; just let it pass through.
            Bare,

            // Write it to .xml, clear the database, and reload it.
            RewrittenPretty,

            // Same as above, but without nice tab indents.
            RewrittenBare,

            // Run it through the Validation writer, compile that code at runtime, make sure it matches.
            Validation,

            // Enumerate every Dec through Reflection.Enumerate, rewrite and reload as RewrittenBare does, and check each reloaded Dec enumerates to the same tree.
            Reflection,

            // Enumerate every Dec, write every writable position through Reflection.SetByPath with a distinct value wherever one can be made, verify those landed, restore the originals, and verify the tree is back.
            ReflectionSet,
        }

        public void DoParserTests(ParserMode mode,
            bool rewrite_expectWriteErrors = false,
            bool rewrite_expectParseErrors = false,
            bool validation_expectWriteErrors = false,
            Assembly[] validation_assemblies = null,
            Func<string, bool> errorValidator = null,
            Func<string, bool> xmlValidator = null)
        {
            if (rewrite_expectWriteErrors || rewrite_expectParseErrors || validation_expectWriteErrors)
            {
                Assert.IsNotNull(errorValidator, "DoParserTests: errorValidator is required when any expect-error flag is set");
            }

            string ComposeDatabase(bool pretty)
            {
                string data = null;
                void RunComposer()
                {
                    var composer = new Dec.Composer();
                    data = composer.ComposeXml(pretty);
                }

                if (rewrite_expectWriteErrors)
                {
                    ExpectErrors(() => RunComposer(), errorValidator, "DoParserTests.Write");
                }
                else
                {
                    RunComposer();
                }

                Assert.IsTrue(xmlValidator == null || xmlValidator(data));
                return data;
            }

            void ReparseDatabase(string data)
            {
                Dec.Database.Clear();

                // This is a janky hack; it resets the type caches so we also generate errors again properly.
                Dec.Config.UsingNamespaces = Dec.Config.UsingNamespaces;

                void RunParser()
                {
                    var parser = new Dec.Parser();
                    parser.AddString(Dec.Parser.FileType.Xml, data);
                    parser.Finish();
                }

                if (rewrite_expectParseErrors)
                {
                    ExpectErrors(() => RunParser(), errorValidator, "DoParserTests.Read");
                }
                else
                {
                    RunParser();
                }
            }

            // The Reflection modes' enumerations and writes replay the compose pipeline, so they run under the write-phase expectations.
            void UnderWriteExpectations(Action action)
            {
                ExpectGeneral(action, "DoParserTests.Reflection", ExpectationType.Disallow, null, rewrite_expectWriteErrors ? ExpectationType.Tolerate : ExpectationType.Disallow, errorValidator);
            }

            if (mode == ParserMode.Bare)
            {
                // we actually have nothing to do here, we're good
            }
            else if (mode == ParserMode.RewrittenBare || mode == ParserMode.RewrittenPretty)
            {
                ReparseDatabase(ComposeDatabase(mode == ParserMode.RewrittenPretty));
            }
            else if (mode == ParserMode.Reflection)
            {
                // The composer runs first so it stays the first consumer of every once-per-type diagnostic.
                string data = ComposeDatabase(false);
                var before = ReflectionEnumerateDatabase(UnderWriteExpectations);
                ReparseDatabase(data);

                // Only a clean rewrite is expected to reproduce every tree.
                if (!rewrite_expectWriteErrors && !rewrite_expectParseErrors)
                {
                    ReflectionAfterReparse(before, UnderWriteExpectations);
                }
            }
            else if (mode == ParserMode.ReflectionSet)
            {
                // Nothing composes first here, so the enumeration is the first consumer of any once-per-type diagnostic; no test currently depends on which pass raises one.
                var before = ReflectionEnumerateDatabase(UnderWriteExpectations);

                // A database the test expects the composer to reject is left alone: a sweep proves little on an error shape. A clean one is swept and left restored for the test's own assertions to check.
                if (!rewrite_expectWriteErrors)
                {
                    ReflectionSweepDatabase(before, UnderWriteExpectations);
                }
            }
            else if (mode == ParserMode.Validation)
            {
                string code = null;
                void RunComposer()
                {
                    var composer = new Dec.Composer();
                    code = composer.ComposeValidation();
                }

                if (validation_expectWriteErrors)
                {
                    ExpectErrors(() => RunComposer(), errorValidator);
                }
                else
                {
                    RunComposer();
                }

                var assemblies = new Assembly[] { this.GetType().Assembly };
                if (validation_assemblies != null)
                {
                    assemblies = assemblies.Concat(validation_assemblies).ToArray();
                }

                CompileAndRun($"public static void Test() {{\n{code}\n}}", assemblies, "Test", null);
            }
            else
            {
                Assert.IsTrue(false, "Bad case for behavior mode!");
            }
        }

        // Every report of data nested too deeply, whether the stack ran low or a limit stopped it, shares this wording.
        protected static bool IsGuardError(string err)
        {
            return err.Contains("nested too deeply");
        }

        // For tests that pin the desktop limits' thresholds; the wasm cells otherwise run with the browser limits.
        protected static void StackLimitsDesktop()
        {
            Dec.Config.TestPlatformBrowser = false;
        }

        public System.Reflection.Assembly GetDecAssembly()
        {
            return typeof(Dec.Dec).Assembly;
        }

        // Everything after here is designed for the Recorder tests, where we run tests in a variety of ways to test serialization.

        public enum RecorderMode
        {
            // Write and read in compact form.
            Bare,

            // Write and read in pretty form.
            Pretty,

            // Write and read in simple form.
            Simple,

            // Make everything possible into a ref.
            RefEverything,

            // Use the Clone function instead of a write/read pair.
            Clone,

            // Do the checksum, clone it, do the checksum again, verify they match.
            // this is not a great test honestly
            Checksum,

            // Generate validation code beforehand, then run that code.
            Validation,

            // Enumerate the object through Reflection.Enumerate, do a bare write/read, and check the read-back object enumerates to the same tree.
            Reflection,

            // Reflection, plus: write every writable position through Reflection.SetByPath, with a distinct value wherever one can be made, verify those landed, restore the originals, and verify the tree is back.
            ReflectionSet,
        }

        public T DoRecorderRoundTrip<T>(T input, RecorderMode mode, Action<string> testSerializedResult = null, bool expectWriteErrors = false, bool expectWriteWarnings = false, bool expectReadErrors = false, bool expectReadWarnings = false, Func<string, bool> errorValidator = null, Func<string, bool> warningValidator = null)
        {
            if (expectWriteErrors || expectReadErrors)
            {
                Assert.IsNotNull(errorValidator, "DoRecorderRoundTrip: errorValidator is required when any expect*Errors flag is set");
            }
            if (expectWriteWarnings || expectReadWarnings)
            {
                Assert.IsNotNull(warningValidator, "DoRecorderRoundTrip: warningValidator is required when any expect*Warnings flag is set");
            }

            if (mode == RecorderMode.Clone || mode == RecorderMode.Checksum)
            {
                // this is all its own special thing
                bool expectErrors = expectWriteErrors || expectReadErrors;
                bool expectWarnings = expectWriteWarnings || expectReadWarnings;

                T result = default;
                void DoClone()
                {
                    result = Dec.Recorder.Clone(input);
                }

                if (expectErrors && expectWarnings)
                {
                    ExpectWarningsAndErrors(DoClone, warningValidator, errorValidator, "DoRecorder.Clone");
                }
                else if (expectErrors)
                {
                    ExpectErrors(DoClone, errorValidator, "DoRecorder.Clone");
                }
                else if (expectWarnings)
                {
                    ExpectWarnings(DoClone, warningValidator, "DoRecorder.Clone");
                }
                else
                {
                    DoClone();
                }

                if (mode == RecorderMode.Checksum)
                {
                    // this is a pain because of all the expectations
                    ulong inputChecksum = 0;
                    ulong resultChecksum = 0;

                    ExpectGeneral(() => inputChecksum = Dec.Recorder.Checksum(input), "DoRecorder.Checksum", expectWarnings ? ExpectationType.Tolerate : ExpectationType.Disallow, warningValidator, expectErrors ? ExpectationType.Tolerate : ExpectationType.Disallow, errorValidator);
                    ExpectGeneral(() => resultChecksum = Dec.Recorder.Checksum(result), "DoRecorder.Checksum", expectWarnings ? ExpectationType.Tolerate : ExpectationType.Disallow, warningValidator, expectErrors ? ExpectationType.Tolerate : ExpectationType.Disallow, errorValidator);

                    ExpectGeneral(() => Dec.Recorder.ChecksumDiff(input, result, Assert.Fail), "DoRecorder.ChecksumDiff", expectWarnings ? ExpectationType.Tolerate : ExpectationType.Disallow, warningValidator, expectErrors ? ExpectationType.Tolerate : ExpectationType.Disallow, errorValidator);

                    Assert.AreEqual(inputChecksum, resultChecksum);
                }

                return result;
            }

            UpdateTestRefEverything(mode == RecorderMode.RefEverything);

            // The Reflection modes' enumerations replay the same write-direction pipeline, so they run under the write-phase expectations.
            void UnderWriteExpectations(Action action)
            {
                ExpectGeneral(action, "DoRecorder.Reflection", expectWriteWarnings ? ExpectationType.Tolerate : ExpectationType.Disallow, warningValidator, expectWriteErrors ? ExpectationType.Tolerate : ExpectationType.Disallow, errorValidator);
            }

            Dec.Reflection.Entry reflectionBefore = null;
            if ((mode == RecorderMode.Reflection || mode == RecorderMode.ReflectionSet) && input != null)
            {
                reflectionBefore = ReflectionBeforeWrite(input, sweep: mode == RecorderMode.ReflectionSet && !expectWriteErrors, UnderWriteExpectations);
            }

            if (mode == RecorderMode.Validation)
            {
                string code = "";

                // validation has weird behavior so, if allowed, we tolerate all errors/warnings instead of disallowing them
                ExpectGeneral(() => code = Dec.Recorder.WriteValidation(input), "validationWrite", expectWriteWarnings ? ExpectationType.Tolerate : ExpectationType.Disallow, warningValidator, expectWriteErrors ? ExpectationType.Tolerate : ExpectationType.Disallow, errorValidator);

                var ComposeCSFormatted = Assembly.GetAssembly(typeof(Dec.Dec)).GetType("Dec.UtilType").GetMethod("ComposeCSFormatted", BindingFlags.NonPublic | BindingFlags.Static);

                CompileAndRun($"public static void Test({ComposeCSFormatted.Invoke(null, new object[] { input.GetType() })} input) {{\n{code}\n}}", new Assembly[] { this.GetType().Assembly }, "Test", new object[] { input });
            }

            string serialized = null;
            void DoSerialize()
            {
                if (mode == RecorderMode.Simple)
                {
                    serialized = Dec.Recorder.WriteSimple(input, "simple");
                }
                else
                {
                    serialized = Dec.Recorder.Write(input, pretty: mode == RecorderMode.Pretty);
                }
            }
            Assert.IsFalse(expectWriteErrors && expectWriteWarnings); // nyi
            if (expectWriteErrors)
            {
                ExpectErrors(DoSerialize, errorValidator, "DoRecorder.Write");
            }
            else if (expectWriteWarnings)
            {
                ExpectWarnings(DoSerialize, warningValidator, "DoRecorder.Write");
            }
            else
            {
                DoSerialize();
            }
            Assert.IsNotNull(serialized);

            if (testSerializedResult != null)
            {
                testSerializedResult(serialized);
            }

            T deserialized = default;
            void DoDeserialize()
            {
                if (mode == RecorderMode.Simple)
                {
                    deserialized = Dec.Recorder.ReadSimple<T>(serialized, "simple", stringName: "recorderTestInput");
                }
                else
                {
                    deserialized = Dec.Recorder.Read<T>(serialized, stringName: "recorderTestInput");
                }
            }
            Assert.IsFalse(expectReadErrors && expectReadWarnings); // nyi
            if (expectReadErrors)
            {
                ExpectErrors(DoDeserialize, errorValidator, "DoRecorder.Read");
            }
            else if (expectReadWarnings)
            {
                ExpectWarnings(DoDeserialize, warningValidator, "DoRecorder.Read");
            }
            else
            {
                DoDeserialize();
            }

            // Only a clean round trip is expected to reproduce the tree: an errored write is lossy by definition, and an errored read leaves no object worth comparing. Warnings are advisory and do not gate.
            if (reflectionBefore != null && !expectWriteErrors && !expectReadErrors)
            {
                Assert.IsNotNull(deserialized, "a clean round trip produced no object");
                ReflectionAfterRead(deserialized, reflectionBefore, UnderWriteExpectations);
            }

            // reset
            UpdateTestRefEverything(false);

            return deserialized;
        }
    }
}
