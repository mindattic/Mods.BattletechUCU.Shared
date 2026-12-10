using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Text;

namespace Mods.BattletechUCU.MechCommander.Shared
{
    /// <summary>
    /// Reads mod.json's flat "Settings" object (strings, true/false, numbers) into ModSettings' public fields.
    /// The mod carries its own reader so it depends on no particular Newtonsoft.Json version.
    /// </summary>
    public static class SettingsReader
    {
        /// <summary>Parses a flat JSON object: { "Name": "text" | true | false | 123 | null, ... }. Throws FormatException on anything else.</summary>
        public static Dictionary<string, object> Parse(string json)
        {
            var result = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            int i = 0;
            Skip(json, ref i);
            Expect(json, ref i, '{');
            Skip(json, ref i);
            if (Peek(json, i) == '}') return result;
            while (true)
            {
                Skip(json, ref i);
                string key = ReadString(json, ref i);
                Skip(json, ref i);
                Expect(json, ref i, ':');
                Skip(json, ref i);
                result[key] = ReadValue(json, ref i);
                Skip(json, ref i);
                char c = Peek(json, i);
                i++;
                if (c == '}') return result;
                if (c != ',') throw new FormatException("expected , or } at " + (i - 1));
            }
        }

        /// <summary>Sets each public field of target named in values (case-insensitive). Returns the names it didn't use.</summary>
        public static List<string> Apply(object target, IDictionary<string, object> values)
        {
            var unused = new List<string>();
            foreach (KeyValuePair<string, object> kv in values)
            {
                FieldInfo f = target.GetType().GetField(kv.Key, BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase);
                if (f == null) { unused.Add(kv.Key); continue; }
                object v = kv.Value;
                if (f.FieldType == typeof(bool) && v is bool) f.SetValue(target, v);
                else if (f.FieldType == typeof(int) && v is double d && d == Math.Floor(d)) f.SetValue(target, (int)d);
                else if (f.FieldType == typeof(string) && (v is string || v == null)) f.SetValue(target, v);
                else unused.Add(kv.Key);
            }
            return unused;
        }

        static char Peek(string s, int i) => i < s.Length ? s[i] : '\0';

        static void Skip(string s, ref int i) { while (i < s.Length && char.IsWhiteSpace(s[i])) i++; }

        static void Expect(string s, ref int i, char c)
        {
            if (Peek(s, i) != c) throw new FormatException("expected " + c + " at " + i);
            i++;
        }

        static object ReadValue(string s, ref int i)
        {
            char c = Peek(s, i);
            if (c == '"') return ReadString(s, ref i);
            if (Word(s, ref i, "true")) return true;
            if (Word(s, ref i, "false")) return false;
            if (Word(s, ref i, "null")) return null;
            int start = i;
            while (i < s.Length && "+-0123456789.eE".IndexOf(s[i]) >= 0) i++;
            if (i > start && double.TryParse(s.Substring(start, i - start), NumberStyles.Float, CultureInfo.InvariantCulture, out double n)) return n;
            throw new FormatException("unsupported value at " + start);
        }

        static bool Word(string s, ref int i, string w)
        {
            if (string.CompareOrdinal(s, i, w, 0, w.Length) != 0) return false;
            i += w.Length;
            return true;
        }

        static string ReadString(string s, ref int i)
        {
            Expect(s, ref i, '"');
            var b = new StringBuilder();
            while (true)
            {
                if (i >= s.Length) throw new FormatException("unterminated string");
                char c = s[i++];
                if (c == '"') return b.ToString();
                if (c != '\\') { b.Append(c); continue; }
                char e = s[i++];
                switch (e)
                {
                    case 'n': b.Append('\n'); break;
                    case 't': b.Append('\t'); break;
                    case 'r': b.Append('\r'); break;
                    case 'b': b.Append('\b'); break;
                    case 'f': b.Append('\f'); break;
                    case 'u': b.Append((char)int.Parse(s.Substring(i, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture)); i += 4; break;
                    default: b.Append(e); break;
                }
            }
        }
    }
}
