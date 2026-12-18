using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using NUnit.Framework;

namespace DecTest
{
    [TestFixture]
    public class StackGuard : Base
    {
        // Deep enough to exhaust the small-stack thread below on every runtime, without being slow to build.
        private const int Depth = 5000;
        private const int SmallStack = 256 * 1024;

        [SetUp]
        public void ChecksumUnsplit()
        {
            // Checksum would otherwise split these chains and never reach the guard.
            Dec.Config.TestChecksumSplitDepth = int.MaxValue;
        }

        public class GuardChain : Dec.IRecordable
        {
            public GuardChain child;
            public int payload;

            public static int SetupRuns;

            public void Record(Dec.Recorder recorder)
            {
                recorder.Record(ref child, "child");
                recorder.Record(ref payload, "payload");
            }

            [Dec.Setup]
            internal void Setup(Action<string> reporter)
            {
                Interlocked.Increment(ref SetupRuns);
            }
        }

        public class GuardChainDec : Dec.Dec
        {
            public GuardReflectionChain chain;
        }

        public class GuardReflectionChain
        {
            public GuardReflectionChain child;
        }

        public class GuardConverted
        {
            public GuardConverted child;
        }

        public class GuardConvertedRecord : Dec.ConverterRecord<GuardConverted>
        {
            public override void Record(ref GuardConverted input, Dec.Recorder recorder)
            {
                recorder.Record(ref input.child, "child");
            }
        }

        public class GuardFactoried
        {
            public GuardFactoried child;
        }

        public class GuardFactoriedFactory : Dec.ConverterFactory<GuardFactoried>
        {
            public override void Write(GuardFactoried input, Dec.Recorder recorder)
            {
                recorder.Record(ref input.child, "child");
            }

            public override GuardFactoried Create(Dec.Recorder recorder)
            {
                return new GuardFactoried();
            }

            public override void Read(ref GuardFactoried input, Dec.Recorder recorder)
            {
                recorder.Record(ref input.child, "child");
            }
        }

        // Swallows whatever recording its child throws, as a careless user Record() might.
        public class GuardSwallower : Dec.IRecordable
        {
            public GuardSwallower child;

            public static int SetupRuns;

            public void Record(Dec.Recorder recorder)
            {
                try
                {
                    recorder.Record(ref child, "child");
                }
                catch (Exception)
                {
                }
            }

            [Dec.Setup]
            internal void Setup(Action<string> reporter)
            {
                Interlocked.Increment(ref SetupRuns);
            }
        }

        public class GuardListNode : Dec.IRecordable
        {
            public List<GuardListNode> children;

            public void Record(Dec.Recorder recorder)
            {
                recorder.Record(ref children, "children");
            }
        }

        public class GuardDictNode : Dec.IRecordable
        {
            public Dictionary<int, GuardDictNode> children;

            public void Record(Dec.Recorder recorder)
            {
                recorder.Record(ref children, "children");
            }
        }

        public class GuardListHolder : Dec.IRecordable
        {
            public GuardListNode list;
            public GuardDictNode dict;

            public void Record(Dec.Recorder recorder)
            {
                recorder.Record(ref list, "list");
                recorder.Record(ref dict, "dict");
            }
        }

        // Runs the action where Depth exhausts the stack: on a thread with a small stack where threads exist, otherwise inline, which only the wasm cells lack and whose stacks are small already. Failures on that thread come back to the test thread.
        private static void RunOnSmallStack(Action action)
        {
            DecUtilLib.Capabilities.Require(DecUtilLib.Capability.GuardReliable);

            if (!DecUtilLib.Capabilities.Present(DecUtilLib.Capability.Threads))
            {
                action();
                return;
            }

            Exception failure = null;
            var culture = Thread.CurrentThread.CurrentCulture;
            var thread = new Thread(() =>
            {
                try
                {
                    // The test thread's deliberately awkward culture (Base.Clean) doesn't follow a new thread.
                    Thread.CurrentThread.CurrentCulture = culture;
                    action();
                }
                catch (Exception e)
                {
                    failure = e;
                }
            }, SmallStack);
            thread.Start();
            thread.Join();

            if (failure != null)
            {
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
            }
        }

        private static string NestedXml(string open, string close, string leaf, int depth)
        {
            var builder = new StringBuilder();
            for (int i = 0; i < depth; ++i)
            {
                builder.Append(open);
            }
            builder.Append(leaf);
            for (int i = 0; i < depth; ++i)
            {
                builder.Append(close);
            }
            return builder.ToString();
        }

        private static GuardChain BuildChain(int depth)
        {
            var root = new GuardChain();
            var current = root;
            for (int i = 1; i < depth; ++i)
            {
                current.child = new GuardChain();
                current = current.child;
            }
            return root;
        }

        private static bool IsGuardError(string err)
        {
            return err.Contains("nested too deeply");
        }

        [Test]
        public void Read_DeepUnshared_ReportsAndAbandons()
        {
            UpdateTestParameters(new Dec.Config.UnitTestParameters { });
            GuardChain.SetupRuns = 0;

            string xml = "<Record><recordFormatVersion>1</recordFormatVersion><data>" + NestedXml("<child>", "</child>", "<payload>1</payload>", Depth) + "</data></Record>";

            GuardChain result = new GuardChain();
            RunOnSmallStack(() => ExpectErrors(() => result = Dec.Recorder.Read<GuardChain>(xml), IsGuardError));

            Assert.IsNull(result);
            Assert.AreEqual(0, GuardChain.SetupRuns);
        }

        [Test]
        public void ReadSimple_DeepUnshared_ReportsAndAbandons()
        {
            UpdateTestParameters(new Dec.Config.UnitTestParameters { });
            GuardChain.SetupRuns = 0;

            string xml = "<root>" + NestedXml("<child>", "</child>", "<payload>1</payload>", Depth) + "</root>";

            GuardChain result = new GuardChain();
            RunOnSmallStack(() => ExpectErrors(() => result = Dec.Recorder.ReadSimple<GuardChain>(xml, "root"), IsGuardError));

            Assert.IsNull(result);
            Assert.AreEqual(0, GuardChain.SetupRuns);
        }

        [Test]
        public void Read_ShallowAfterDeep_StillWorks()
        {
            // The guard leaves no state behind on the thread that tripped it.
            UpdateTestParameters(new Dec.Config.UnitTestParameters { });

            string deep = "<Record><recordFormatVersion>1</recordFormatVersion><data>" + NestedXml("<child>", "</child>", "<payload>1</payload>", Depth) + "</data></Record>";
            string shallow = "<Record><recordFormatVersion>1</recordFormatVersion><data>" + NestedXml("<child>", "</child>", "<payload>7</payload>", 3) + "</data></Record>";

            GuardChain result = null;
            RunOnSmallStack(() =>
            {
                ExpectErrors(() => Dec.Recorder.Read<GuardChain>(deep), IsGuardError);
                result = Dec.Recorder.Read<GuardChain>(shallow);
            });

            Assert.AreEqual(7, result.child.child.child.payload);
        }

        [Test]
        public void Checksum_DeepUnshared_SplitsInsteadOfTripping()
        {
            Dec.Config.TestChecksumSplitDepth = null;

            var chain = BuildChain(Depth);
            ulong lhs = 0;
            ulong rhs = 1;
            RunOnSmallStack(() =>
            {
                lhs = Dec.Recorder.Checksum(chain);
                rhs = Dec.Recorder.Checksum(BuildChain(Depth));
            });

            Assert.AreEqual(lhs, rhs);
        }

        [Test]
        public void Checksum_DeepUnshared_ReportsAndThrows()
        {
            UpdateTestParameters(new Dec.Config.UnitTestParameters { });

            var chain = BuildChain(Depth);

            // The test harness handles the error without throwing, so the throw that arrives is Checksum's own.
            RunOnSmallStack(() => ExpectErrors(() => Assert.Throws<InvalidOperationException>(() => Dec.Recorder.Checksum(chain)), IsGuardError));
        }

        [Test]
        public void ChecksumDiff_DeepUnshared_ReportsAndThrows()
        {
            UpdateTestParameters(new Dec.Config.UnitTestParameters { });

            var lhs = BuildChain(Depth);
            var rhs = BuildChain(Depth);

            RunOnSmallStack(() => ExpectErrors(() => Assert.Throws<InvalidOperationException>(() => Dec.Recorder.ChecksumDiff(lhs, rhs, report => { })), IsGuardError));
        }

        [Test]
        public void Parser_DeepDec_ReportsAndContinues()
        {
            UpdateTestParameters(new Dec.Config.UnitTestParameters { explicitTypes = new Type[] { typeof(GuardChainDec) } });

            string xml = "<Decs><GuardChainDec decName=\"Deep\"><chain>" + NestedXml("<child>", "</child>", "", Depth) + "</chain></GuardChainDec><GuardChainDec decName=\"Shallow\"><chain><child><child /></child></chain></GuardChainDec></Decs>";

            RunOnSmallStack(() =>
            {
                var parser = new Dec.Parser();
                parser.AddString(Dec.Parser.FileType.Xml, xml);
                ExpectErrors(() => parser.Finish(), IsGuardError);
            });

            Assert.IsNotNull(Dec.Database<GuardChainDec>.Get("Deep"));
            Assert.IsNotNull(Dec.Database<GuardChainDec>.Get("Shallow").chain.child.child);
        }

        // Converters run inside Dec's converter catch sites; the guard has to pass through them unreported, so the only error is its own.
        [Test]
        public void Read_DeepConverterRecord_ReportsOnlyTheGuard()
        {
            UpdateTestParameters(new Dec.Config.UnitTestParameters { explicitConverters = new Type[] { typeof(GuardConvertedRecord) } });

            string xml = "<Record><recordFormatVersion>1</recordFormatVersion><data>" + NestedXml("<child>", "</child>", "", Depth) + "</data></Record>";

            GuardConverted result = new GuardConverted();
            RunOnSmallStack(() => ExpectErrors(() => result = Dec.Recorder.Read<GuardConverted>(xml), IsGuardError));

            Assert.IsNull(result);
        }

        [Test]
        public void Read_DeepConverterFactory_ReportsOnlyTheGuard()
        {
            UpdateTestParameters(new Dec.Config.UnitTestParameters { explicitConverters = new Type[] { typeof(GuardFactoriedFactory) } });

            string xml = "<Record><recordFormatVersion>1</recordFormatVersion><data>" + NestedXml("<child>", "</child>", "", Depth) + "</data></Record>";

            GuardFactoried result = new GuardFactoried();
            RunOnSmallStack(() => ExpectErrors(() => result = Dec.Recorder.Read<GuardFactoried>(xml), IsGuardError));

            Assert.IsNull(result);
        }

        [Test]
        public void Checksum_DeepConverterRecord_ReportsOnlyTheGuard()
        {
            UpdateTestParameters(new Dec.Config.UnitTestParameters { explicitConverters = new Type[] { typeof(GuardConvertedRecord) } });

            var root = new GuardConverted();
            var current = root;
            for (int i = 1; i < Depth; ++i)
            {
                current.child = new GuardConverted();
                current = current.child;
            }

            RunOnSmallStack(() => ExpectErrors(() => Assert.Throws<InvalidOperationException>(() => Dec.Recorder.Checksum(root)), IsGuardError));
        }

        // User code that catches the guard's exception can't turn an abandoned read into a silently truncated one.
        [Test]
        public void Read_UserSwallowsGuard_StillAbandons()
        {
            UpdateTestParameters(new Dec.Config.UnitTestParameters { });
            GuardSwallower.SetupRuns = 0;

            string xml = "<Record><recordFormatVersion>1</recordFormatVersion><data>" + NestedXml("<child>", "</child>", "", Depth) + "</data></Record>";

            GuardSwallower result = new GuardSwallower();
            RunOnSmallStack(() => ExpectErrors(() => result = Dec.Recorder.Read<GuardSwallower>(xml), IsGuardError));

            Assert.IsNull(result);
            Assert.AreEqual(0, GuardSwallower.SetupRuns);
        }

        [Test]
        public void Checksum_UserSwallowsGuard_StillThrows()
        {
            UpdateTestParameters(new Dec.Config.UnitTestParameters { });

            var root = new GuardSwallower();
            var current = root;
            for (int i = 1; i < Depth; ++i)
            {
                current.child = new GuardSwallower();
                current = current.child;
            }

            RunOnSmallStack(() => ExpectErrors(() => Assert.Throws<InvalidOperationException>(() => Dec.Recorder.Checksum(root)), IsGuardError));
        }

        [Test]
        public void Parser_UserSwallowsGuard_StillReports()
        {
            UpdateTestParameters(new Dec.Config.UnitTestParameters { explicitTypes = new Type[] { typeof(GuardSwallowerDec) } });

            string xml = "<Decs><GuardSwallowerDec decName=\"Deep\"><chain>" + NestedXml("<child>", "</child>", "", Depth) + "</chain></GuardSwallowerDec></Decs>";

            RunOnSmallStack(() =>
            {
                var parser = new Dec.Parser();
                parser.AddString(Dec.Parser.FileType.Xml, xml);
                ExpectErrors(() => parser.Finish(), IsGuardError);
            });
        }

        public class GuardSwallowerDec : Dec.Dec
        {
            public GuardSwallower chain;
        }

        // Collections add frames of their own between two checks; deep nesting through them still trips the guard rather than the stack.
        [Test]
        public void Read_DeepLists_ReportsAndAbandons()
        {
            UpdateTestParameters(new Dec.Config.UnitTestParameters { });

            string xml = "<Record><recordFormatVersion>1</recordFormatVersion><data><list>" + NestedXml("<children><li>", "</li></children>", "", Depth) + "</list></data></Record>";

            GuardListHolder result = new GuardListHolder();
            RunOnSmallStack(() => ExpectErrors(() => result = Dec.Recorder.Read<GuardListHolder>(xml), IsGuardError));

            Assert.IsNull(result);
        }

        [Test]
        public void Read_DeepDictionaries_ReportsAndAbandons()
        {
            UpdateTestParameters(new Dec.Config.UnitTestParameters { });

            string xml = "<Record><recordFormatVersion>1</recordFormatVersion><data><dict>" + NestedXml("<children><li><key>1</key><value>", "</value></li></children>", "", Depth) + "</dict></data></Record>";

            GuardListHolder result = new GuardListHolder();
            RunOnSmallStack(() => ExpectErrors(() => result = Dec.Recorder.Read<GuardListHolder>(xml), IsGuardError));

            Assert.IsNull(result);
        }

        [Test]
        public void Checksum_DeepLists_ReportsAndThrows()
        {
            UpdateTestParameters(new Dec.Config.UnitTestParameters { });

            var root = new GuardListHolder { list = new GuardListNode() };
            var current = root.list;
            for (int i = 1; i < Depth; ++i)
            {
                var next = new GuardListNode();
                current.children = new List<GuardListNode> { next };
                current = next;
            }

            RunOnSmallStack(() => ExpectErrors(() => Assert.Throws<InvalidOperationException>(() => Dec.Recorder.Checksum(root)), IsGuardError));
        }

        [Test]
        public void Checksum_DeepConverterFactory_ReportsOnlyTheGuard()
        {
            UpdateTestParameters(new Dec.Config.UnitTestParameters { explicitConverters = new Type[] { typeof(GuardFactoriedFactory) } });

            var root = new GuardFactoried();
            var current = root;
            for (int i = 1; i < Depth; ++i)
            {
                current.child = new GuardFactoried();
                current = current.child;
            }

            RunOnSmallStack(() => ExpectErrors(() => Assert.Throws<InvalidOperationException>(() => Dec.Recorder.Checksum(root)), IsGuardError));
        }

        // An abandoned checksum leaves its thread's reference tables fit for the next one.
        [Test]
        public void Checksum_ShallowAfterDeep_MatchesFresh()
        {
            UpdateTestParameters(new Dec.Config.UnitTestParameters { });

            var deep = BuildChain(Depth);
            var shallow = BuildChain(3);
            shallow.child.payload = 7;
            ulong fresh = Dec.Recorder.Checksum(shallow);

            ulong after = 0;
            RunOnSmallStack(() =>
            {
                ExpectErrors(() => Assert.Throws<InvalidOperationException>(() => Dec.Recorder.Checksum(deep)), IsGuardError);
                after = Dec.Recorder.Checksum(shallow);
            });

            Assert.AreEqual(fresh, after);
        }

        // A catch-all that reports or swallows the guard's exception would run a handler on the nearly exhausted stack it was thrown to escape; see ARCHITECTURE.md "Stack Exhaustion".
        [Test]
        public void CatchAllSites_LetTheGuardThrough()
        {
            DecUtilLib.Capabilities.Require(DecUtilLib.Capability.SourceTree);
            var srcDir = new DirectoryInfo(DecUtilLib.Capabilities.RepoRoot);

            var catchAll = new Regex(@"\bcatch\s*(\(\s*(System\.)?Exception(\s+\w+)?\s*\)|$|(?=\{))(?<rest>.*)$");
            var files = Directory.GetFiles(System.IO.Path.Combine(srcDir.FullName, "src"), "*.cs", SearchOption.AllDirectories).Where(file => !file.Contains($"{System.IO.Path.DirectorySeparatorChar}obj{System.IO.Path.DirectorySeparatorChar}") && !file.Contains($"{System.IO.Path.DirectorySeparatorChar}bin{System.IO.Path.DirectorySeparatorChar}")).OrderBy(file => file, StringComparer.Ordinal);

            var offenders = new StringBuilder();
            int sites = 0;
            foreach (var file in files)
            {
                var lines = File.ReadAllLines(file);
                for (int i = 0; i < lines.Length; ++i)
                {
                    var code = lines[i].Split(new[] { "//" }, StringSplitOptions.None)[0];
                    var match = catchAll.Match(code);
                    if (!match.Success)
                    {
                        continue;
                    }

                    ++sites;
                    if (!Regex.IsMatch(match.Groups["rest"].Value, @"^\s*when\s*\(\s*!\s*\(\s*\w+\s+is\s+StackGuardException\s*\)\s*\)"))
                    {
                        offenders.AppendLine($"{System.IO.Path.GetFileName(file)}:{i + 1}: {lines[i].Trim()}");
                    }
                }
            }

            // Zero sites means the scan broke, not that the code is clean.
            Assert.Greater(sites, 0);
            Assert.IsEmpty(offenders.ToString(), "catch-all sites without `when (!(e is StackGuardException))`:\n" + offenders);
        }
    }
}
