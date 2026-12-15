using DecUtilLib;
using NUnit.Framework;

namespace DecTest
{
    [TestFixture]
    public class Capabilities : Base
    {
        [Test]
        public void Judge_Probed_FollowsDeclaration()
        {
            Assert.AreEqual(DecUtilLib.Capabilities.Verdict.Present, DecUtilLib.Capabilities.Judge(declaredMissing: false, probed: true));
            Assert.AreEqual(DecUtilLib.Capabilities.Verdict.Missing, DecUtilLib.Capabilities.Judge(declaredMissing: true, probed: false));
        }

        [Test]
        public void Judge_ProbeDisagrees_Fails()
        {
            Assert.AreEqual(DecUtilLib.Capabilities.Verdict.UndeclaredMissing, DecUtilLib.Capabilities.Judge(declaredMissing: false, probed: false));
            Assert.AreEqual(DecUtilLib.Capabilities.Verdict.DeclaredButPresent, DecUtilLib.Capabilities.Judge(declaredMissing: true, probed: true));
        }

        [Test]
        public void Judge_DeclaredOnly_FollowsDeclaration()
        {
            Assert.AreEqual(DecUtilLib.Capabilities.Verdict.Present, DecUtilLib.Capabilities.Judge(declaredMissing: false, probed: null));
            Assert.AreEqual(DecUtilLib.Capabilities.Verdict.Missing, DecUtilLib.Capabilities.Judge(declaredMissing: true, probed: null));
        }

        // Present fails the test when the probe disagrees with the build's declaration; desktop declares nothing, so there every capability must probe present.
        [Test]
        public void Present_AgreesWithDeclaration([Values] Capability capability)
        {
            DecUtilLib.Capabilities.Present(capability);
        }
    }
}
