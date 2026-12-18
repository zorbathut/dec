using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace DecTest
{
    [TestFixture]
    public class EnvironmentLimits : Base
    {
        public class Holder : Dec.IRecordable
        {
            public int value;

            public void Record(Dec.Recorder recorder)
            {
                recorder.Record(ref value, "value");
            }
        }

        public class StubDec : Dec.Dec
        {
        }

        public class Link : Dec.IRecordable
        {
            public Link next;

            public void Record(Dec.Recorder recorder)
            {
                recorder.Record(ref next, "next");
            }
        }

        private static Link LinkChain(int depth)
        {
            var root = new Link();
            var current = root;
            for (int i = 1; i < depth; ++i)
            {
                current.next = new Link();
                current = current.next;
            }
            return root;
        }

        public enum EntryPoint
        {
            Write,
            WriteSimple,
            Read,
            ReadSimple,
            Clone,
            Checksum,
            ChecksumDiff,
            Enumerate,
            SetByPath,
            ComposeXml,
            Parser,
            ParserModular,
        }

        // Every public operation that can recurse; each must refuse before doing anything.
        private Action EntryPointAction(EntryPoint entryPoint)
        {
            var holder = new Holder { value = 3 };
            string xml = Dec.Recorder.Write(holder);
            string xmlSimple = Dec.Recorder.WriteSimple(holder, "root");
            var valuePath = Dec.Reflection.Enumerate(holder).Children.Single(child => child.Label == "value").Path;

            if (entryPoint == EntryPoint.ComposeXml)
            {
                // Something to compose, which the parser cases mustn't have loaded already.
                var parser = new Dec.Parser();
                parser.AddString(Dec.Parser.FileType.Xml, "<Decs><StubDec decName=\"Stub\" /></Decs>");
                parser.Finish();
            }

            switch (entryPoint)
            {
                case EntryPoint.Write: return () => Dec.Recorder.Write(holder);
                case EntryPoint.WriteSimple: return () => Dec.Recorder.WriteSimple(holder, "root");
                case EntryPoint.Read: return () => Dec.Recorder.Read<Holder>(xml);
                case EntryPoint.ReadSimple: return () => Dec.Recorder.ReadSimple<Holder>(xmlSimple, "root");
                case EntryPoint.Clone: return () => Dec.Recorder.Clone(holder);
                case EntryPoint.Checksum: return () => Dec.Recorder.Checksum(holder);
                case EntryPoint.ChecksumDiff: return () => Dec.Recorder.ChecksumDiff(holder, holder, report => { });
                case EntryPoint.Enumerate: return () => Dec.Reflection.Enumerate(holder);
                case EntryPoint.SetByPath: return () => Dec.Reflection.SetByPath(holder, valuePath, 4);
                case EntryPoint.ComposeXml: return () => new Dec.Composer().ComposeXml(false);
                case EntryPoint.Parser: return () => new Dec.Parser().Finish();
                case EntryPoint.ParserModular: return () => new Dec.ParserModular().Finish();
                default: throw new ArgumentException($"unknown entry point {entryPoint}");
            }
        }

        [Test]
        public void EntryPoints_CoverEveryPublicOperation()
        {
            // A public operation missing from EntryPoint goes untested for refusing; add it there, calling Config.EnvironmentLimitsRequire() first if it can recurse.
            var flags = System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.DeclaredOnly;
            var operations = typeof(Dec.Recorder).GetMethods(flags | System.Reflection.BindingFlags.Static).Select(method => method.Name)
                .Concat(typeof(Dec.Reflection).GetMethods(flags | System.Reflection.BindingFlags.Static).Select(method => method.Name))
                .Concat(typeof(Dec.Composer).GetMethods(flags | System.Reflection.BindingFlags.Instance).Select(method => method.Name))
                .Concat(typeof(Dec.Parser).GetConstructors().Select(constructor => nameof(EntryPoint.Parser)))
                .Concat(typeof(Dec.ParserModular).GetConstructors().Select(constructor => nameof(EntryPoint.ParserModular)))
                .Distinct()
                .OrderBy(name => name);

            CollectionAssert.AreEqual(Enum.GetNames(typeof(EntryPoint)).OrderBy(name => name), operations);
        }

        [Test]
        public void Unspecified_Browser_EntryPointRefusesUntilChosen([Values] EntryPoint entryPoint)
        {
            UpdateTestParameters(new Dec.Config.UnitTestParameters { explicitTypes = new[] { typeof(StubDec) } });
            var action = EntryPointAction(entryPoint);

            Dec.Config.TestPlatformBrowser = true;
            Dec.Config.SetEnvironmentLimits(Dec.Config.EnvironmentLimits.Unspecified);
            ExpectErrors(() => Assert.Throws<InvalidOperationException>(() => action()), err => err.Contains("SetEnvironmentLimits"));

            // A refused parser leaves nothing behind, so the retry starts clean.
            Dec.Config.SetEnvironmentLimits(Dec.Config.EnvironmentLimits.BrowserLimitsForced);
            action();
        }

        [Test]
        public void Limits_ByChoiceAndPlatform([Values] Dec.Config.EnvironmentLimits limits, [Values] bool browser)
        {
            Dec.Config.TestPlatformBrowser = browser;
            Dec.Config.SetEnvironmentLimits(limits);

            bool refused = browser && (limits == Dec.Config.EnvironmentLimits.Unspecified || limits == Dec.Config.EnvironmentLimits.BrowserDisallowed);
            if (refused)
            {
                ExpectErrors(() => Assert.Throws<InvalidOperationException>(() => Dec.Config.StackSplitDepth()), err => err.Contains("SetEnvironmentLimits"));
                return;
            }

            bool browserLimits = limits == Dec.Config.EnvironmentLimits.BrowserLimitsForced || (browser && limits == Dec.Config.EnvironmentLimits.PlatformLimitsOptimal);
            Assert.AreEqual(browserLimits ? Dec.Config.StackSplitDepthBrowser : Dec.Config.StackSplitDepthDesktop, Dec.Config.StackSplitDepth());
            Assert.AreEqual(browserLimits ? Dec.Config.StackCeilingDepthBrowser : Dec.Config.StackCeilingDepthDesktop, Dec.Config.StackCeilingDepth());
        }

        [Test]
        public void BrowserDisallowed_Browser_SaysSoRatherThanAskingForAChoice()
        {
            Dec.Config.TestPlatformBrowser = true;

            string unspecified = null;
            Dec.Config.SetEnvironmentLimits(Dec.Config.EnvironmentLimits.Unspecified);
            ExpectErrors(() => Assert.Throws<InvalidOperationException>(() => Dec.Config.StackSplitDepth()), err => (unspecified = err) != null);

            string disallowed = null;
            Dec.Config.SetEnvironmentLimits(Dec.Config.EnvironmentLimits.BrowserDisallowed);
            ExpectErrors(() => Assert.Throws<InvalidOperationException>(() => Dec.Config.StackSplitDepth()), err => (disallowed = err) != null);

            Assert.AreNotEqual(unspecified, disallowed);
        }

        [Test]
        public void BrowserLimitsForced_Desktop_RefusesWhatABrowserWould()
        {
            UpdateTestParameters(new Dec.Config.UnitTestParameters { });
            Dec.Config.TestPlatformBrowser = false;

            Dec.Config.SetEnvironmentLimits(Dec.Config.EnvironmentLimits.PlatformLimitsOptimal);
            string deep = Dec.Recorder.Write(LinkChain(40));

            Dec.Config.SetEnvironmentLimits(Dec.Config.EnvironmentLimits.BrowserLimitsForced);
            ExpectErrors(() => Dec.Recorder.Write(LinkChain(40)), IsGuardError);
            ExpectErrors(() => Assert.IsNull(Dec.Recorder.Read<Link>(deep)), IsGuardError);
        }

        [Test]
        public void SetEnvironmentLimits_Undefined_RefusedAndKept()
        {
            Dec.Config.SetEnvironmentLimits(Dec.Config.EnvironmentLimits.BrowserLimitsForced);
            ExpectErrors(() => Dec.Config.SetEnvironmentLimits((Dec.Config.EnvironmentLimits)77), err => err.Contains("EnvironmentLimits"));
            Assert.AreEqual(Dec.Config.EnvironmentLimits.BrowserLimitsForced, Dec.Config.GetEnvironmentLimits());
        }
    }
}
