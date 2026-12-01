using Kiy;
using NUnit.Framework;

namespace Kiy.Tests
{
    /// <summary>The inviter's handle in Google Play's install referrer (the invite page's Play link carries "kiy_ref=&lt;handle&gt;").</summary>
    public class InstallReferrerTests
    {
        [Test]
        public void The_handle_is_read_from_the_referrer_alone_or_among_other_parameters()
        {
            Assert.AreEqual("0123456789ab", InstallReferrer.HandleFrom("kiy_ref=0123456789ab"));
            Assert.AreEqual("0123456789ab", InstallReferrer.HandleFrom("utm_source=x&kiy_ref=0123456789AB&utm_medium=y"));
            Assert.AreEqual("0123456789ab", InstallReferrer.HandleFrom("kiy_ref%3D0123456789ab"), "still URL-encoded");
        }

        [Test]
        public void An_organic_install_or_a_bad_handle_gives_nothing()
        {
            Assert.IsNull(InstallReferrer.HandleFrom(null));
            Assert.IsNull(InstallReferrer.HandleFrom("utm_source=google-play&utm_medium=organic"));
            Assert.IsNull(InstallReferrer.HandleFrom("kiy_ref=0123"));
            Assert.IsNull(InstallReferrer.HandleFrom("kiy_ref=0123456789xz"));
        }

        [Test]
        public void In_the_editor_nothing_is_asked_and_nothing_comes()
        {
            InstallReferrer.Start();
            Assert.IsFalse(InstallReferrer.Pending);
            Assert.IsNull(InstallReferrer.Poll());
        }
    }
}
