using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace DecTest
{
    [TestFixture]
    public class StackSplit : Base
    {
        public class Link : Dec.IRecordable
        {
            public Link next;
            public int payload;

            public void Record(Dec.Recorder recorder)
            {
                recorder.Record(ref next, "next");
                recorder.Record(ref payload, "payload");
            }
        }

        private static Link LinkChain(int depth)
        {
            var root = new Link { payload = 0 };
            var current = root;
            for (int i = 1; i < depth; ++i)
            {
                current.next = new Link { payload = i };
                current = current.next;
            }
            return root;
        }

        private static Link LinkAt(Link root, int index)
        {
            for (int i = 0; i < index; ++i)
            {
                root = root.next;
            }
            return root;
        }

        // Shaped like a scene graph: children in a shared list, a shared backlink to the parent, and unshared fields between them.
        public class SceneNode : Dec.IRecordable
        {
            public SceneNode parent;
            public List<SceneNode> children;
            public List<int> tags;
            public string name;

            public void Record(Dec.Recorder recorder)
            {
                recorder.Shared().Record(ref parent, "parent");
                recorder.Shared().Record(ref children, "children");
                recorder.Record(ref tags, "tags");
                recorder.Record(ref name, "name");
            }
        }

        private static SceneNode SceneChain(int depth)
        {
            var root = new SceneNode { name = "n0", children = new List<SceneNode>(), tags = new List<int> { 0 } };
            var current = root;
            for (int i = 1; i < depth; ++i)
            {
                var child = new SceneNode { parent = current, name = $"n{i}", children = new List<SceneNode>(), tags = new List<int> { i, i + 1 } };
                current.children.Add(child);
                current = child;
            }
            return root;
        }

        private static void AssertSceneChain(SceneNode root, int depth)
        {
            var current = root;
            for (int i = 0; i < depth; ++i)
            {
                Assert.AreEqual($"n{i}", current.name);
                if (i > 0)
                {
                    Assert.AreEqual(new[] { i, i + 1 }, current.tags);
                }

                if (i < depth - 1)
                {
                    Assert.AreEqual(1, current.children.Count);
                    Assert.AreSame(current, current.children[0].parent);
                    current = current.children[0];
                }
                else
                {
                    Assert.AreEqual(0, current.children.Count);
                }
            }
        }

        [Test]
        public void Checksum_DeepChain_EqualDataEqualChecksum()
        {
            Assert.AreEqual(Dec.Recorder.Checksum(LinkChain(500)), Dec.Recorder.Checksum(LinkChain(500)));
        }

        [Test]
        public void Checksum_DeepChain_LeafPastSplitsChangesChecksum()
        {
            var changed = LinkChain(500);
            LinkAt(changed, 450).payload = -1;

            Assert.AreNotEqual(Dec.Recorder.Checksum(LinkChain(500)), Dec.Recorder.Checksum(changed));
        }

        [Test]
        public void Checksum_SplitDepth_DoesNotFollowConfig()
        {
            // Checksum splits at its own fixed depth, so a platform's split depth can't make it disagree with another platform's.
            ulong before = Dec.Recorder.Checksum(SceneChain(100));
            Dec.Config.TestStackSplitDepth = 3;
            Assert.AreEqual(before, Dec.Recorder.Checksum(SceneChain(100)));
        }

        [Test]
        public void ChecksumDiff_DeepChain_ReportsPathPastSplits()
        {
            var changed = LinkChain(200);
            LinkAt(changed, 150).payload = -1;

            var reports = new List<string>();
            Dec.Recorder.ChecksumDiff(LinkChain(200), changed, reports.Add);

            Assert.AreEqual(1, reports.Count);
            string expected = string.Concat(Enumerable.Repeat(".next", 150)) + ".payload";
            StringAssert.Contains(expected + "`", reports[0]);
        }

        public class LinksInSet : Dec.IRecordable
        {
            public HashSet<Link> set = new HashSet<Link>();

            public void Record(Dec.Recorder recorder)
            {
                recorder.Record(ref set, "set");
            }
        }

        [Test]
        public void Checksum_DeepChainsInHashSet_EqualDataEqualChecksum()
        {
            LinksInSet Build()
            {
                var holder = new LinksInSet();
                // Past the split, which doesn't apply inside a hash set, and inside the browser ceiling, which does.
                holder.set.Add(LinkChain(26));
                holder.set.Add(LinkChain(27));
                return holder;
            }

            Assert.AreEqual(Dec.Recorder.Checksum(Build()), Dec.Recorder.Checksum(Build()));
        }

        public class SharedLink : Dec.IRecordable
        {
            public SharedLink next;

            public void Record(Dec.Recorder recorder)
            {
                recorder.Shared().Record(ref next, "next");
            }
        }

        public class TreeAndSelection : Dec.IRecordable
        {
            public SharedLink root;
            public HashSet<SharedLink> selected = new HashSet<SharedLink>();

            public void Record(Dec.Recorder recorder)
            {
                recorder.Shared().Record(ref root, "root");
                recorder.Shared().Record(ref selected, "selected");
            }
        }

        [Test]
        public void Checksum_DeferredNodeLaterInHashSet_NoErrors()
        {
            // The selected node sits below the split, so its first sighting is in a deferred body; that body has to run before the set is walked, or the node is first seen in an unordered context.
            TreeAndSelection Build()
            {
                var data = new TreeAndSelection { root = new SharedLink() };
                var current = data.root;
                for (int i = 1; i < 100; ++i)
                {
                    current.next = new SharedLink();
                    current = current.next;
                    if (i == 80)
                    {
                        data.selected.Add(current);
                    }
                }
                return data;
            }

            Assert.AreEqual(Dec.Recorder.Checksum(Build()), Dec.Recorder.Checksum(Build()));
        }

        [Test]
        public void Write_LowSplit_RoundTrips([Values(100, Dec.Config.StackSplitDepthBrowser)] int split, [ValuesExcept(RecorderMode.Validation, RecorderMode.Checksum, RecorderMode.Simple)] RecorderMode mode)
        {
            UpdateTestParameters(new Dec.Config.UnitTestParameters { });
            StackLimitsDesktop();
            Dec.Config.TestStackSplitDepth = split;

            var result = DoRecorderRoundTrip(SceneChain(150), mode);

            AssertSceneChain(result, 150);
        }

        [Test]
        public void Write_BrowserDefaults_SceneRoundTrips([ValuesExcept(RecorderMode.Validation, RecorderMode.Checksum, RecorderMode.Simple)] RecorderMode mode)
        {
            // A scene graph deeper than any browser's stack reads back under the browser ceiling: Write hoists its shared levels into refs, so reading never nests deeply.
            UpdateTestParameters(new Dec.Config.UnitTestParameters { });
            Dec.Config.TestStackSplitDepth = Dec.Config.StackSplitDepthBrowser;
            Dec.Config.TestStackCeilingDepth = Dec.Config.StackCeilingDepthBrowser;

            var result = DoRecorderRoundTrip(SceneChain(300), mode);

            AssertSceneChain(result, 300);
        }

        [Test]
        public void Write_LowCeiling_SharedRoundTrips([Values(RecorderMode.Bare, RecorderMode.Pretty)] RecorderMode mode)
        {
            // Hoisting has to happen below the ceiling, or a deep shared structure could never be saved.
            UpdateTestParameters(new Dec.Config.UnitTestParameters { });
            Dec.Config.TestStackSplitDepth = 4;
            Dec.Config.TestStackCeilingDepth = 10;

            // Each link is referenced once, so only depth-based hoisting keeps the file shallow.
            var root = new SharedLink();
            var current = root;
            for (int i = 1; i < 100; ++i)
            {
                current.next = new SharedLink();
                current = current.next;
            }

            var result = DoRecorderRoundTrip(root, mode);

            int count = 0;
            for (var link = result; link != null; link = link.next)
            {
                ++count;
            }
            Assert.AreEqual(100, count);
        }

        [Test]
        public void Write_SplitAtCeiling_SceneRoundTrips([Values(RecorderMode.Bare, RecorderMode.Pretty)] RecorderMode mode)
        {
            // Write splits by half the ceiling at most, so a split set up against it can't push records past the ceiling before they split.
            UpdateTestParameters(new Dec.Config.UnitTestParameters { });
            Dec.Config.TestStackCeilingDepth = Dec.Config.StackCeilingDepthBrowser;
            Dec.Config.TestStackSplitDepth = Dec.Config.StackCeilingDepthBrowser;

            var result = DoRecorderRoundTrip(SceneChain(150), mode);

            AssertSceneChain(result, 150);
        }

        public class NodeWithNeighbors : Dec.IRecordable
        {
            public List<NodeWithNeighbors> children = new List<NodeWithNeighbors>();
            public HashSet<NodeWithNeighbors> neighbors = new HashSet<NodeWithNeighbors>();

            public void Record(Dec.Recorder recorder)
            {
                recorder.Shared().Record(ref children, "children");
                recorder.Shared().Record(ref neighbors, "neighbors");
            }
        }

        [Test]
        public void Checksum_SharedHashSetEveryLevel_StopsSplitting()
        {
            // A hash set that could hold a shared object makes checksum run its deferred bodies first, on the stack, so this shape nests as deep as the tree. Pinned so a fix shows up here.
            var root = new NodeWithNeighbors();
            var current = root;
            for (int i = 1; i < 100; ++i)
            {
                var child = new NodeWithNeighbors();
                current.children.Add(child);
                current = child;
            }

            Dec.Config.TestStackCeilingDepth = Dec.Config.StackCeilingDepthBrowser;

            ExpectErrors(() => Assert.Throws<InvalidOperationException>(() => Dec.Recorder.Checksum(root)), IsGuardError);
        }

        [Test]
        public void Clone_BrowserSplit_UnsharedFieldsNoWarnings()
        {
            Dec.Config.TestStackSplitDepth = Dec.Config.StackSplitDepthBrowser;

            AssertSceneChain(Dec.Recorder.Clone(SceneChain(150)), 150);
        }

        [Test]
        public void Clone_LowSplit_UnsharedChainErrors()
        {
            Dec.Config.TestStackSplitDepth = 8;

            Link clone = null;
            ExpectWarningsAndErrors(() => clone = Dec.Recorder.Clone(LinkChain(20)), warningValidator: wrn => wrn.Contains("unshareable node stack"), errorValidator: err => err.Contains("unshareable node stack"));

            Assert.AreEqual(19, LinkAt(clone, 19).payload);
        }

        [Test]
        public void Read_PastCeiling_ReportsAndAbandons()
        {
            UpdateTestParameters(new Dec.Config.UnitTestParameters { });
            string xml = Dec.Recorder.Write(LinkChain(20));

            Dec.Config.TestStackCeilingDepth = 10;

            Link result = new Link();
            ExpectErrors(() => result = Dec.Recorder.Read<Link>(xml), IsGuardError);
            Assert.IsNull(result);
        }

        public class NestedLists : Dec.IRecordable
        {
            public List<object> outer;

            public void Record(Dec.Recorder recorder)
            {
                recorder.Record(ref outer, "outer");
            }
        }

        [Test]
        public void Checksum_PastCeiling_ReportsAndThrows()
        {
            // Nested lists never pass a record, so checksum can't split them.
            var root = new NestedLists { outer = new List<object>() };
            var current = root.outer;
            for (int i = 0; i < 20; ++i)
            {
                var inner = new List<object>();
                current.Add(inner);
                current = inner;
            }

            Dec.Config.TestStackCeilingDepth = 10;

            ExpectErrors(() => Assert.Throws<InvalidOperationException>(() => Dec.Recorder.Checksum(root)), IsGuardError);
        }

        [Test]
        public void Enumerate_PastCeiling_Stops()
        {
            Dec.Config.TestStackCeilingDepth = 10;

            Dec.Reflection.Entry root = null;
            ExpectErrors(() => root = Dec.Reflection.Enumerate(LinkChain(20)), err => err.Contains("Depth limiter"));

            // The root entry and each `next` take one node apiece, and the entry at the ceiling is where enumeration stops.
            int depth = 0;
            for (var entry = root; entry != null; entry = entry.Children.FirstOrDefault(child => child.Label == "next"))
            {
                ++depth;
            }
            Assert.AreEqual(11, depth);
        }

        public class NodeWithComponents : Dec.IRecordable
        {
            public List<NodeWithComponents> children = new List<NodeWithComponents>();
            public Dictionary<string, int> components = new Dictionary<string, int> { { "a", 1 } };
            public HashSet<string> tags = new HashSet<string> { "t" };

            public void Record(Dec.Recorder recorder)
            {
                recorder.Shared().Record(ref children, "children");
                recorder.Record(ref components, "components");
                recorder.Record(ref tags, "tags");
            }
        }

        [Test]
        public void Checksum_UnorderedFieldsAfterChildren_StillSplits()
        {
            // Dictionaries and hash sets that can't hold a reference don't run deferred bodies first, which would put every level back on the stack.
            var root = new NodeWithComponents();
            var current = root;
            for (int i = 1; i < 200; ++i)
            {
                var child = new NodeWithComponents();
                current.children.Add(child);
                current = child;
            }

            Dec.Config.TestStackCeilingDepth = Dec.Config.StackCeilingDepthBrowser;
            ulong browser = Dec.Recorder.Checksum(root);

            Dec.Config.TestStackCeilingDepth = Dec.Config.StackCeilingDepthDesktop;
            Assert.AreEqual(browser, Dec.Recorder.Checksum(root));
        }

        [Test]
        public void Write_PastCeiling_RefusesWhatReadRefuses([Values(RecorderMode.Bare, RecorderMode.Simple)] RecorderMode mode, [Range(30, 50)] int depth)
        {
            // Whatever the writer accepts, the reader has to read back.
            UpdateTestParameters(new Dec.Config.UnitTestParameters { });
            Dec.Config.TestStackSplitDepth = Dec.Config.StackSplitDepthBrowser;
            Dec.Config.TestStackCeilingDepth = Dec.Config.StackCeilingDepthBrowser;

            var chain = LinkChain(depth);

            string xml = null;
            bool writeErrored = false;
            ExpectGeneral(() => xml = mode == RecorderMode.Simple ? Dec.Recorder.WriteSimple(chain, "root") : Dec.Recorder.Write(chain), "write", ExpectationType.Disallow, null, ExpectationType.Tolerate, err => writeErrored = err.Contains("too deep"));
            if (writeErrored)
            {
                // The writer mustn't refuse what the reader would take, either.
                Assert.Greater(depth, 28);
                return;
            }

            Link result = mode == RecorderMode.Simple ? Dec.Recorder.ReadSimple<Link>(xml, "root") : Dec.Recorder.Read<Link>(xml);
            Assert.AreEqual(depth - 1, LinkAt(result, depth - 1).payload);
        }

        [Test]
        public void Write_NestedListsPastCeiling_Refuses()
        {
            UpdateTestParameters(new Dec.Config.UnitTestParameters { });
            var root = new NestedLists { outer = new List<object>() };
            var current = root.outer;
            for (int i = 0; i < 20; ++i)
            {
                var inner = new List<object>();
                current.Add(inner);
                current = inner;
            }

            Dec.Config.TestStackCeilingDepth = 10;

            ExpectErrors(() => Dec.Recorder.Write(root), err => err.Contains("too deep"));
        }
    }
}
