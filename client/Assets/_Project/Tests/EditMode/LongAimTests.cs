using Kiy;
using Kiy.Core;
using NUnit.Framework;
using UnityEngine;

namespace Kiy.Tests
{
    /// <summary>The long aim line is an offline-practice aid only: the gate refuses it everywhere else, whatever the switch says.</summary>
    public class LongAimTests
    {
        [Test]
        public void Only_offline_practice_on_the_players_turn_allows_it()
        {
            Assert.IsTrue(LongAim.Allowed(online: false, offlinePractice: true, dailyShot: false, tutorial: false, watching: false, myTurn: true));
            Assert.IsFalse(LongAim.Allowed(online: false, offlinePractice: true, dailyShot: false, tutorial: false, watching: false, myTurn: false), "the bot's turn");
        }

        [Test]
        public void Never_online_ranked_cup_daily_shot_tutorial_or_replay()
        {
            Assert.IsFalse(LongAim.Allowed(true, false, false, false, false, true), "online (ranked, friend duel, cup)");
            Assert.IsFalse(LongAim.Allowed(true, true, false, false, false, true), "online even if a practice flag lingers");
            Assert.IsFalse(LongAim.Allowed(false, true, true, false, false, true), "daily shot");
            Assert.IsFalse(LongAim.Allowed(false, false, true, false, false, true), "daily shot");
            Assert.IsFalse(LongAim.Allowed(false, false, false, true, false, true), "tutorial");
            Assert.IsFalse(LongAim.Allowed(false, true, false, true, false, true), "tutorial");
            Assert.IsFalse(LongAim.Allowed(false, true, false, false, true, true), "watching a replay");
        }

        [Test]
        public void The_long_line_draws_more_than_the_short_one()
        {
            var parent = new GameObject("aim-test");
            try
            {
                var art = parent.AddComponent<GameArt>();   // no materials: only the mesh is looked at
                var guide = new AimGuide(art, parent.transform);
                TableSpec spec = TableSpec.Game();
                Ball[] balls = Rack.EightBall(spec, PhysicsParams.Pool());
                float r = PhysicsParams.Pool().BallRadius.ToFloat();
                // aim at the rack, slightly off full so both balls leave at an angle
                Vector2 cue = new Vector2(balls[Rack.CueBall].Pos.X.ToFloat(), balls[Rack.CueBall].Pos.Y.ToFloat());
                Vector2 apex = new Vector2(balls[1].Pos.X.ToFloat(), balls[1].Pos.Y.ToFloat());
                float aim = Mathf.Atan2(apex.y - cue.y, apex.x - cue.x) + 0.02f;
                Mesh mesh = parent.GetComponentInChildren<MeshFilter>().sharedMesh;
                guide.Rebuild(balls, spec, r, aim);
                int shortVerts = mesh.vertexCount;
                guide.Long = true;
                guide.Rebuild(balls, spec, r, aim);
                Assert.Greater(mesh.vertexCount, shortVerts);
            }
            finally { Object.DestroyImmediate(parent); }
        }
    }
}
