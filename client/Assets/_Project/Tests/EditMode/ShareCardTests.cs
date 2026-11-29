using NUnit.Framework;
using UnityEngine.UIElements;

namespace Kiy.Tests
{
    /// <summary>The share picture's layout (ShareCard): built without drawing it, so it runs headless.</summary>
    public class ShareCardTests
    {
        [Test]
        public void Card_carries_the_result_and_falls_back_without_a_table()
        {
            var info = new ShareCard.Info { Won = true, Me = "Aysel", Opponent = "Rəşad", Game = "9ball", Shots = 10, Potted = 8, BestRun = 4, Seconds = 168 };
            VisualElement card = ShareCard.Build(info, null);
            Assert.AreEqual("share-card", card.name);
            Assert.AreEqual(Loc.T("Qələbə"), card.Q<Label>("title").text);
            StringAssert.Contains("Rəşad", card.Q<Label>("names").text);
            Assert.AreEqual(3, card.Q("stats").childCount);
            Assert.AreEqual("80%", ShareCard.Accuracy(info));
            Assert.AreEqual("2:48", ShareCard.Duration(info));
            Assert.IsFalse(NativeShare.SupportsImage, "the editor keeps the text-only share");
        }
    }
}
