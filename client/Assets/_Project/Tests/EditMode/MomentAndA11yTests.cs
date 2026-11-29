using Kiy.Core;
using NUnit.Framework;
using UnityEngine;

namespace Kiy.Tests
{
    /// <summary>The post-match moment's data from the server, and the accessibility markers' choice of ball.</summary>
    public class MomentAndA11yTests
    {
        [Test]
        public void The_match_report_reads_the_moment_and_an_older_report_has_none()
        {
            const string json = "{\"kind\":\"match\",\"won\":true,\"chalk\":75,\"moment\":{\"xpFrom\":190,\"xpTo\":290,\"levelFrom\":1,\"levelTo\":2,"
                + "\"intoFrom\":190,\"needFrom\":200,\"intoTo\":90,\"needTo\":240,\"passFrom\":0,\"passTo\":0,\"passIntoFrom\":190,\"passIntoTo\":290,\"passPer\":600,"
                + "\"quests\":[{\"idx\":0,\"text\":\"{0} qələbə qazan\",\"target\":3,\"from\":2,\"to\":3,\"chalk\":80,\"done\":true}],"
                + "\"cue\":\"cue_klassik_qoz\",\"cueWinsFrom\":9,\"cueWinsTo\":10,\"cueLevelFrom\":0,\"cueLevelTo\":1,\"cueNextAt\":30,\"cueChalk\":100,"
                + "\"rated\":true,\"game\":\"8ball\",\"ratingFrom\":1490,\"ratingTo\":1512,\"streakFrom\":2,\"streakTo\":3,\"multFrom\":1,\"multTo\":1.25,\"streakCounts\":true,\"chalk\":75}}";
            ReportInfo r = JsonUtility.FromJson<ReportInfo>(json);
            Assert.IsTrue(r.moment.Valid);
            Assert.AreEqual(2, r.moment.levelTo);
            Assert.AreEqual(1, r.moment.quests.Length);
            Assert.IsTrue(r.moment.quests[0].done);
            Assert.AreEqual(1.25f, r.moment.multTo);
            Assert.AreEqual(1512, r.moment.ratingTo);

            ReportInfo old = JsonUtility.FromJson<ReportInfo>("{\"kind\":\"match\",\"won\":true,\"chalk\":40}");
            Assert.IsTrue(old.moment == null || !old.moment.Valid, "a report without a moment falls back to the old result rows");
        }

        [Test]
        public void Markers_number_pool_and_pyramid_balls_and_letter_only_the_snooker_colours()
        {
            Assert.AreEqual(0, BallMarkers.Cell(GameMode.EightBall, Rack.CueBall));
            Assert.AreEqual(8, BallMarkers.Cell(GameMode.EightBall, 8));
            Assert.AreEqual(15, BallMarkers.Cell(GameMode.EightBall, 15));
            Assert.AreEqual(9, BallMarkers.Cell(GameMode.NineBall, 9));
            Assert.AreEqual(0, BallMarkers.Cell(GameMode.Snooker, 5), "reds carry no letter");
            Assert.AreEqual(SnookerRules.Yellow, BallMarkers.Cell(GameMode.Snooker, SnookerRules.Yellow));
            Assert.AreEqual(SnookerRules.Black, BallMarkers.Cell(GameMode.Snooker, SnookerRules.Black));
            Assert.IsNotNull(Resources.Load<Texture2D>("A11y/ball-markers"), "tools/gen_ball_markers.py draws the atlas");
        }

        [Test]
        public void Left_hand_mode_flips_the_side_and_is_remembered()
        {
            bool was = A11y.LeftHand;
            int changes = 0;
            System.Action count = () => changes++;
            A11y.Changed += count;
            try
            {
                A11y.LeftHand = true;
                Assert.AreEqual(-1f, A11y.HandSign);
                A11y.LeftHand = false;
                Assert.AreEqual(1f, A11y.HandSign);
                Assert.AreEqual(2, changes);
            }
            finally
            {
                A11y.Changed -= count;
                A11y.LeftHand = was;
            }
        }
    }
}
