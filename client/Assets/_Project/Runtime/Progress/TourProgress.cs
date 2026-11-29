using System;
using System.Collections.Generic;
using Kiy.Core;
using UnityEngine;

namespace Kiy
{
    /// <summary>What a venue pays and when it opens (progression.json "tour.venues", as the server has it).</summary>
    [Serializable]
    public sealed class TourVenueDef
    {
        public string id, item;
        public int unlockStars, chalk, threeStarChalk;
    }

    [Serializable] public sealed class TourDef { public TourVenueDef[] venues = new TourVenueDef[0]; }

    [Serializable] sealed class TourFile { public TourDef tour; }

    /// <summary>A finished tour win waiting to be claimed (sent as tour_claim when online).</summary>
    [Serializable]
    public sealed class TourClaim
    {
        public string master, key, shots;
        public int winner, stars;
    }

    [Serializable] public sealed class TourMasterInfo { public string id; public int stars; }

    /// <summary>The rack seed the server issued for the next match against a master (hex).</summary>
    [Serializable] public sealed class TourSeedInfo { public string master, key; }

    /// <summary>The server's "tour" message (TourDto): its stars per master and, after a claim, what it came to.</summary>
    [Serializable]
    public sealed class TourInfo
    {
        public TourMasterInfo[] masters = new TourMasterInfo[0];
        public int stars;
        public string[] open = new string[0];
        public TourSeedInfo[] seeds = new TourSeedInfo[0];
        public string result, key, master, item;
        public int claimStars, reward;
    }

    [Serializable]
    sealed class TourLocal
    {
        public string[] ids = new string[0];
        public int[] stars = new int[0];
        public TourClaim[] pending = new TourClaim[0];
        public TourSeedInfo[] seeds = new TourSeedInfo[0];   // the server's seeds not played to a win yet
        public string[] spent = new string[0];               // seeds a win here used up (the server may still list them until the claim)
    }

    /// <summary>
    /// "Bakı turu" on this phone: each master's best stars, kept on the device so the tour works offline, and the wins not
    /// claimed yet. Stars open venues here at once; the server pays when the claims arrive (it replays each match from
    /// its seed) and its own stars, merged in, keep a reinstalled phone's progress.
    /// </summary>
    public static class TourProgress
    {
        const string Key = "kiy.tour";

        static TourDef _def;
        static TourLocal _local;
        static readonly Dictionary<string, int> _best = new Dictionary<string, int>();

        public static event Action Changed;

        public static TourDef Def
        {
            get
            {
                if (_def == null)
                {
                    var text = Resources.Load<TextAsset>("progression");
                    TourFile f = null;
                    try { f = text != null ? JsonUtility.FromJson<TourFile>(text.text) : null; } catch (ArgumentException) { }
                    _def = f != null && f.tour != null && f.tour.venues != null ? f.tour : new TourDef();
                }
                return _def;
            }
        }

        public static TourVenueDef Venue(string id)
        {
            foreach (TourVenueDef v in Def.venues) if (v.id == id) return v;
            return new TourVenueDef { id = id, unlockStars = 0 };
        }

        static void Load()
        {
            if (_local != null) return;
            string json = PlayerPrefs.GetString(Key, "");
            try { _local = string.IsNullOrEmpty(json) ? new TourLocal() : JsonUtility.FromJson<TourLocal>(json); }
            catch (ArgumentException) { _local = null; }
            if (_local == null) _local = new TourLocal();
            if (_local.pending == null) _local.pending = new TourClaim[0];
            if (_local.seeds == null) _local.seeds = new TourSeedInfo[0];
            if (_local.spent == null) _local.spent = new string[0];
            _best.Clear();
            for (int i = 0; _local.ids != null && i < _local.ids.Length && i < _local.stars.Length; i++) _best[_local.ids[i]] = _local.stars[i];
        }

        static void Save()
        {
            var ids = new List<string>(_best.Keys);
            ids.Sort(StringComparer.Ordinal);
            _local.ids = ids.ToArray();
            _local.stars = new int[ids.Count];
            for (int i = 0; i < ids.Count; i++) _local.stars[i] = _best[ids[i]];
            PlayerPrefs.SetString(Key, JsonUtility.ToJson(_local));
            PlayerPrefs.Save();
            if (Changed != null) Changed();
        }

        public static int Best(string master) { Load(); int s; return _best.TryGetValue(master, out s) ? s : 0; }

        public static int Total { get { Load(); int n = 0; foreach (int s in _best.Values) n += s; return n; } }

        public static int VenueStars(TourVenue v) { int n = 0; foreach (TourMaster m in v.Masters) n += Best(m.Id); return n; }

        public static bool IsOpen(TourVenue v) { return Total >= Venue(v.Id).unlockStars; }

        public static bool Cleared(TourVenue v) { foreach (TourMaster m in v.Masters) if (Best(m.Id) == 0) return false; return true; }

        /// <summary>The first venue still to clear (the last one when all are).</summary>
        public static TourVenue Current
        {
            get
            {
                TourVenue last = TourCatalog.Venues[0];
                foreach (TourVenue v in TourCatalog.Venues)
                {
                    if (!IsOpen(v)) break;
                    last = v;
                    if (!Cleared(v)) return v;
                }
                return last;
            }
        }

        public static TourClaim[] Pending { get { Load(); return _local.pending; } }

        /// <summary>The server's seed for the next match against this master (null: none here yet, the match cannot be claimed).</summary>
        public static string SeedFor(string master)
        {
            Load();
            foreach (TourSeedInfo s in _local.seeds) if (s != null && s.master == master && Array.IndexOf(_local.spent, s.key) < 0) return s.key;
            return null;
        }

        static void Spend(string key)
        {
            var spent = new List<string>(_local.spent) { key };
            if (spent.Count > 64) spent.RemoveRange(0, spent.Count - 64);
            _local.spent = spent.ToArray();
            var seeds = new List<TourSeedInfo>();
            foreach (TourSeedInfo s in _local.seeds) if (s != null && s.key != key) seeds.Add(s);
            _local.seeds = seeds.ToArray();
        }

        /// <summary>A finished match: its stars count at once; a win is kept to be claimed.</summary>
        public static void Record(TourMaster master, int stars, TourClaim claim)
        {
            Load();
            if (stars > Best(master.Id)) _best[master.Id] = stars;
            if (claim != null)
            {
                var list = new List<TourClaim>(_local.pending) { claim };
                _local.pending = list.ToArray();
                Spend(claim.key);   // the next match against this master waits for the server's next seed
            }
            Save();
        }

        /// <summary>The server's state: its stars merged in (the better of the two), the answered claim dropped.</summary>
        public static void FromServer(TourInfo info)
        {
            Load();
            if (info.masters != null)
                foreach (TourMasterInfo m in info.masters)
                    if (m != null && !string.IsNullOrEmpty(m.id) && m.stars > Best(m.id)) _best[m.id] = m.stars;
            // the server's seeds (a seed a win here already used is not played again)
            if (info.seeds != null && info.seeds.Length > 0)
            {
                var seeds = new List<TourSeedInfo>();
                foreach (TourSeedInfo s in info.seeds) if (s != null && !string.IsNullOrEmpty(s.key) && Array.IndexOf(_local.spent, s.key) < 0) seeds.Add(s);
                _local.seeds = seeds.ToArray();
            }
            // every answer is final (paid, already paid, refused or not open on the server): it is not sent again
            if (!string.IsNullOrEmpty(info.result) && info.result != "" && !string.IsNullOrEmpty(info.key))
            {
                var list = new List<TourClaim>();
                foreach (TourClaim c in _local.pending) if (!(c.key == info.key && c.master == info.master)) list.Add(c);
                _local.pending = list.ToArray();
            }
            Save();
        }
    }
}
