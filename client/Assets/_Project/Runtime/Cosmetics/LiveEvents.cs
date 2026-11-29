using System;
using System.Globalization;
using UnityEngine;

namespace Kiy
{
    /// <summary>
    /// The LiveOps events open for this player now ("events" from the server, after login and when the profile's
    /// country changes): the shop shows only these events' bundles, and an event quest carries its event's name.
    /// The server decides (the calendar is economy.json "events", targeted by country); this only displays it.
    /// </summary>
    public static class LiveEvents
    {
        [Serializable] public sealed class Entry { public string id, name, nameEn, nameRu, nameTr, theme; public int left; }
        [Serializable] sealed class List { public Entry[] events; }

        static Entry[] _open = new Entry[0];
        static float _receivedAt;

        public static void Set(string json)
        {
            try { _open = (JsonUtility.FromJson<List>(json) ?? new List()).events ?? new Entry[0]; }
            catch (Exception) { _open = new Entry[0]; }
            _receivedAt = Time.realtimeSinceStartup;
        }

        public static Entry Get(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            foreach (Entry e in _open) if (e.id == id && SecondsLeft(e) > 0) return e;
            return null;
        }

        public static bool IsOpen(string id) { return Get(id) != null; }

        public static int SecondsLeft(Entry e) { return e == null ? 0 : Mathf.Max(0, e.left - (int)(Time.realtimeSinceStartup - _receivedAt)); }

        /// <summary>The event's name in the interface language (the id when the event is not open).</summary>
        public static string Name(string id)
        {
            Entry e = Get(id);
            return e == null ? id : Catalog.LocalName(e.name, e.nameEn, e.nameRu, e.nameTr);
        }

        /// <summary>"Novruz · 4 gün" for a bundle's line in the shop.</summary>
        public static string Label(string id)
        {
            Entry e = Get(id);
            if (e == null) return Loc.T("tədbir bitib");
            int days = Mathf.CeilToInt(SecondsLeft(e) / 86400f);
            return days <= 1 ? Loc.F("{0} · son gün", Name(id)) : Loc.F("{0} · {1} gün qalıb", Name(id), days);
        }

        /// <summary>
        /// Sent at login so country events reach players who have not set a country on their profile: the phone's region
        /// when it has one, else the interface language (Azerbaijani → AZ, Turkish → TR). Empty = only global events.
        /// </summary>
        public static string CountryGuess()
        {
            try
            {
                string name = CultureInfo.CurrentCulture.Name;
                if (!string.IsNullOrEmpty(name) && name.Contains("-"))
                {
                    string region = new RegionInfo(name).TwoLetterISORegionName;
                    if (region != null && region.Length == 2 && region != "IV") return region.ToUpperInvariant();
                }
            }
            catch (Exception) { }
            switch (Loc.Lang)
            {
                case "az": return "AZ";
                case "tr": return "TR";
                default: return "";
            }
        }
    }
}
