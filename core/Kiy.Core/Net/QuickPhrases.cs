namespace Kiy.Core
{
    /// <summary>
    /// The ready-made phrases a player can say in a match ("phrase" message, code = id). There is no free text: the server
    /// relays only an id it knows (at most one per cooldown, like an emote), and each phone shows the phrase in its own
    /// language (the Azerbaijani text is the key of the translation tables). Every phrase is free for everyone.
    /// </summary>
    public static class QuickPhrases
    {
        /// <summary>Ids in the order the phrase tray shows them.</summary>
        public static readonly string[] Ids =
        {
            "nice_shot", "good_luck", "thanks", "oops", "good_game", "rematch", "thinking", "hello", "one_moment",
        };

        /// <summary>The Azerbaijani text of each id (same order as <see cref="Ids"/>).</summary>
        public static readonly string[] Texts =
        {
            "Əla zərbə!", "Uğurlar!", "Təşəkkürlər", "Oops", "Yaxşı oyun", "Revanş?", "Düşünürəm…", "Salam!", "Bir dəqiqə",
        };

        public static bool Known(string id) { return IndexOf(id) >= 0; }

        public static int IndexOf(string id)
        {
            if (string.IsNullOrEmpty(id)) return -1;
            for (int i = 0; i < Ids.Length; i++) if (Ids[i] == id) return i;
            return -1;
        }

        /// <summary>The Azerbaijani text of a phrase id, or null for an unknown one.</summary>
        public static string Text(string id)
        {
            int i = IndexOf(id);
            return i < 0 ? null : Texts[i];
        }
    }
}
