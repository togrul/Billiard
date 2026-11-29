using System.Collections.Generic;
using Kiy.Design;
using UnityEngine.UIElements;

namespace Kiy
{
    /// <summary>The post-match progress moment on the result screen (MatchMoment): what it shows and where its buttons lead.</summary>
    public sealed partial class MatchGame
    {
        bool _vsBot;   // the last online match was against a bot (match_start.bot)

        /// <summary>The result screen's first button: back to the cup bracket, another game against the bot, or a rematch.</summary>
        string AgainLabel()
        {
            if (_lastWasCup && _mode == Mode.Online) return Loc.T("Kubok cədvəli");
            return Loc.T(_lastWasPractice || _vsBot ? "Yenə oyna" : "Revanş");
        }

        /// <summary>
        /// The result screen as it opens: a moment left from the last match goes; an offline practice game earns
        /// nothing on the server, so its reward row is hidden and no moment follows (only the stats show).
        /// </summary>
        void PrepareResult(DesignView v)
        {
            MatchMoment.Close(v);
            if (_mode != Mode.Online)
            {
                VisualElement chalk = v.Around("Təbaşir", "well");
                if (chalk != null) chalk.style.display = DisplayStyle.None;
            }
        }

        /// <summary>A match report with the server's before/after numbers plays the moment; an older server's report falls back to the counted rows.</summary>
        bool PlayMoment(DesignView v, ReportInfo r)
        {
            if (v == null || r == null || r.kind != "match" || r.moment == null || !r.moment.Valid) return false;
            MatchMoment.Show(v, r.moment, AgainLabel(),
                () => OnLink("Netice", "", "Revanş"),
                () => OnLink("Netice", "", "Lobbiyə qayıt"),
                () => Celebrate.Queue(Leftovers(r)));
            return true;
        }

        /// <summary>
        /// What the moment does not show itself, for the banners after it: achievements and a new stage of the road
        /// (its own full-screen moment). Levels, quests, mastery and the streak were in the moment already.
        /// </summary>
        static ReportInfo Leftovers(ReportInfo r)
        {
            var stages = new List<RewardInfo>();
            if (r.levelRewards != null)
                foreach (RewardInfo lv in r.levelRewards)
                {
                    StageDef stage = Prog.StageAt(lv.level);
                    if (stage != null && stage.from == lv.level && lv.level > 1) stages.Add(lv);
                }
            return new ReportInfo { kind = "match", won = false, unlocked = r.unlocked ?? new UnlockInfo[0], levelRewards = stages.ToArray() };
        }
    }
}
