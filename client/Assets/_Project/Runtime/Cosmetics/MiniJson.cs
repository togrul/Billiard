using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Kiy
{
    /// <summary>
    /// A small JSON reader for the parts of the config JsonUtility cannot read: objects keyed by id
    /// (economy.json "prices"). Objects become Dictionary&lt;string, object&gt;, arrays List&lt;object&gt;,
    /// numbers double, and true/false/null themselves.
    /// </summary>
    public static class MiniJson
    {
        public static object Parse(string text)
        {
            int i = 0;
            return Value(text, ref i);
        }

        static void Space(string s, ref int i) { while (i < s.Length && char.IsWhiteSpace(s[i])) i++; }

        static object Value(string s, ref int i)
        {
            Space(s, ref i);
            if (i >= s.Length) return null;
            char c = s[i];
            if (c == '{')
            {
                var d = new Dictionary<string, object>();
                i++;
                for (;;)
                {
                    Space(s, ref i);
                    if (s[i] == '}') { i++; return d; }
                    string key = Str(s, ref i);
                    Space(s, ref i); i++;   // ':'
                    d[key] = Value(s, ref i);
                    Space(s, ref i);
                    if (s[i] == ',') i++;
                }
            }
            if (c == '[')
            {
                var l = new List<object>();
                i++;
                for (;;)
                {
                    Space(s, ref i);
                    if (s[i] == ']') { i++; return l; }
                    l.Add(Value(s, ref i));
                    Space(s, ref i);
                    if (s[i] == ',') i++;
                }
            }
            if (c == '"') return Str(s, ref i);
            if (s.Substring(i).StartsWith("true")) { i += 4; return true; }
            if (s.Substring(i).StartsWith("false")) { i += 5; return false; }
            if (s.Substring(i).StartsWith("null")) { i += 4; return null; }
            int start = i;
            while (i < s.Length && "+-0123456789.eE".IndexOf(s[i]) >= 0) i++;
            return double.Parse(s.Substring(start, i - start), CultureInfo.InvariantCulture);
        }

        static string Str(string s, ref int i)
        {
            var b = new StringBuilder();
            i++;   // opening quote
            while (s[i] != '"')
            {
                if (s[i] == '\\')
                {
                    i++;
                    char e = s[i];
                    if (e == 'u') { b.Append((char)int.Parse(s.Substring(i + 1, 4), NumberStyles.HexNumber)); i += 4; }
                    else b.Append(e == 'n' ? '\n' : e == 't' ? '\t' : e == 'r' ? '\r' : e == 'b' ? '\b' : e == 'f' ? '\f' : e);
                }
                else b.Append(s[i]);
                i++;
            }
            i++;
            return b.ToString();
        }

        public static Dictionary<string, object> Obj(object o) { return o as Dictionary<string, object>; }

        public static int Int(Dictionary<string, object> d, string key)
        {
            object v;
            return d != null && d.TryGetValue(key, out v) && v is double ? (int)(double)v : 0;
        }
    }
}
