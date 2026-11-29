using System;
using System.Collections.Generic;
using UnityEngine;

namespace Kiy
{
    /// <summary>
    /// Interface languages: Azerbaijani (the source: designs, code and config are written in it), English,
    /// Russian and Turkish. A translation is looked up by the Azerbaijani text itself, so the designs need no
    /// keys; templates carry {0}, {1}. Tables: Resources/Locale/{en,ru,tr}.json, {"entries":[{"k":"…","v":"…"}]}.
    /// A text with no translation is shown in Azerbaijani rather than as a key.
    /// </summary>
    public static class Loc
    {
        public static readonly string[] Languages = { "az", "en", "ru", "tr" };
        public static readonly string[] Names = { "Azərbaycanca", "English", "Русский", "Türkçe" };

        [Serializable] sealed class Entry { public string k, v; }
        [Serializable] sealed class Table { public Entry[] entries; }

        static string _lang;
        static Dictionary<string, string> _map;
        public static event Action Changed;

        public static string Lang
        {
            get
            {
                if (_lang == null) _lang = PlayerPrefs.GetString("kiy.lang", FromSystem());
                return _lang;
            }
        }

        public static string LangName { get { int i = Array.IndexOf(Languages, Lang); return Names[i < 0 ? 0 : i]; } }

        static string FromSystem()
        {
            if (Application.isEditor) return "az";   // tests and design checks compare against the Azerbaijani design
            switch (Application.systemLanguage)
            {
                case SystemLanguage.Russian: case SystemLanguage.Ukrainian: case SystemLanguage.Belarusian: return "ru";
                case SystemLanguage.Turkish: return "tr";
                case SystemLanguage.English: return "en";
                default: return "az";
            }
        }

        public static void Set(string lang)
        {
            if (Array.IndexOf(Languages, lang) < 0) lang = "az";
            _lang = lang;
            _map = null;
            PlayerPrefs.SetString("kiy.lang", lang);
            PlayerPrefs.Save();
            if (Changed != null) Changed();
        }

        /// <summary>The next language in the list (the settings row cycles through them).</summary>
        public static void Next() { Set(Languages[(Array.IndexOf(Languages, Lang) + 1) % Languages.Length]); }

        static void Load()
        {
            if (_map != null) return;
            _map = new Dictionary<string, string>();
            if (Lang == "az") return;
            var text = Resources.Load<TextAsset>("Locale/" + Lang);
            if (text != null) Add(text, true);
            // a feature's own words in Locale/<lang>/*.json (the main file wins where both have a word)
            foreach (TextAsset extra in Resources.LoadAll<TextAsset>("Locale/" + Lang)) if (extra != text) Add(extra, false);
        }

        static void Add(TextAsset text, bool replace)
        {
            Table t = JsonUtility.FromJson<Table>(text.text);
            if (t != null && t.entries != null)
                foreach (Entry e in t.entries)
                    if (!string.IsNullOrEmpty(e.k) && e.v != null && (replace || !_map.ContainsKey(e.k))) _map[e.k] = e.v;
        }

        /// <summary>The text in the player's language.</summary>
        public static string T(string az)
        {
            if (string.IsNullOrEmpty(az) || Lang == "az") return az;
            Load();
            string v;
            if (_map.TryGetValue(az, out v)) return v;
            // designs keep some words in capitals ("MÖVSÜM 3"): try the table's spelling of the same words
            string upper = az.ToUpperInvariant();
            if (upper == az && _map.TryGetValue(Capitalised(az), out v)) return v.ToUpperInvariant();
            return az;
        }

        /// <summary>A template in the player's language, filled in: F("{0} matç qazan", 3).</summary>
        public static string F(string az, params object[] args)
        {
            try { return string.Format(T(az), args); }
            catch (FormatException) { return string.Format(az, args); }
        }

        static string Capitalised(string s)
        {
            if (s.Length == 0) return s;
            string lower = s.Replace("İ", "i").ToLowerInvariant();
            return char.ToUpperInvariant(lower[0]) + lower.Substring(1);
        }
    }
}
