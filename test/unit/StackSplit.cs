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
                // Past the split, which doesn't apply inside a hash set.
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
    }
}
