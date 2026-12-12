using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace ContextStage
{
    // Script.txt: one stable cue ID per authored beat, including S04-01a.
    // Existing ScriptableObjects remain the entry points and fallback for custom scenes.
    internal sealed class DialogueBeat
    {
        public const string Root = "Dialogue/Performance/";
        public readonly DialogueLine Line;
        public readonly string Id, Face, Motion, Emote, Burst, Insert, English;

        DialogueBeat(string[] f, string original)
        {
            Id = f[1];
            Face = f[5];
            Motion = f[6];
            Emote = f[7];
            Burst = f[8];
            Insert = f[9];
            Line = new DialogueLine
            {
                speakerId = f[2],
                speakerName = f[3],
                side = f[2] == "raccoon" ? DialogueSpeakerSide.Left : DialogueSpeakerSide.Right,
                emotionId = f[4],
                sfxId = f[10],
                presentationCue = f[11],
                text = original
            };
            English = f[12].Replace("\\n", "\n");
        }

        public static List<DialogueBeat> Read(string key)
        {
            var script = Resources.Load<TextAsset>(Root + "Script");
            var directions = Resources.Load<TextAsset>(Root + "Direction");
            return script == null || directions == null ? null : Parse(key, script.text, directions.text);
        }

        internal static List<DialogueBeat> Parse(string key, string script, string directions)
        {
            var result = new List<DialogueBeat>();
            var cues = new Dictionary<string, string[]>(StringComparer.Ordinal);
            using var table = new StringReader(directions);
            string prefix = key + "\t";
            while (table.ReadLine() is string record)
            {
                if (!record.StartsWith(prefix, StringComparison.Ordinal)) continue;
                string[] fields = record.Split('\t');
                if (fields.Length != 13 || cues.ContainsKey(fields[1])) return null;
                cues.Add(fields[1], fields);
            }
            if (cues.Count == 0) return null;
            bool active = false;
            using var reader = new StringReader(script);
            while (reader.ReadLine() is string row)
            {
                if (row.StartsWith("시퀀스:", StringComparison.Ordinal))
                {
                    active = row.Contains("`" + key + "`");
                    continue;
                }
                if (!active || !row.StartsWith("| ", StringComparison.Ordinal) || row.StartsWith("| 줄 |", StringComparison.Ordinal)) continue;
                string[] cells = row.Split('|');
                string id = cells[1].Trim();
                if (cells.Length < 5 || !cues.TryGetValue(id, out var f) ||
                    string.IsNullOrWhiteSpace(cells[3]) || string.IsNullOrWhiteSpace(f[12]) ||
                    cells[2].Trim().Split(' ')[0] != (f[3].Length == 0 ? "지문" : f[3]))
                {
                    Debug.LogWarning($"[Dialogue] Invalid performance cue {key}/{id}; using original.");
                    return null;
                }
                cues.Remove(id);
                // Only Markdown layout is decoded. Never normalize spelling or punctuation.
                string text = cells[3].Trim();
                if (text.Length >= 2 && text[0] == '*' && text[text.Length - 1] == '*')
                    text = text.Substring(1, text.Length - 2);
                result.Add(new DialogueBeat(f, text.Replace("<br>", "\n")));
            }
            return result.Count == 0 || cues.Count != 0 ? null : result;
        }

        // Keep the authored line intact. Splitting the long interview at authored breaks
        // must not replay the entrance animation, SFX or the first frame of the TV.
        public readonly struct Page
        {
            public readonly string Speaker, Text;
            public Page(string speaker, string text) => (Speaker, Text) = (speaker, text);
        }

        public Page[] Pages(bool english)
        {
            string value = (english ? English : Line.text)
                .Replace("😊", "<sprite=\"EmojiOne\" index=0>")
                .Replace("😎", "<sprite=\"EmojiOne\" index=3>")
                .Replace("😂", "<sprite=\"EmojiOne\" index=6>");
            // The duo shares a portrait, but not a nameplate. A turn may span several pages.
            bool interview = Id == "S04-01";
            bool duo = Line.speakerId == "rival";
            string speaker = StoryEnglish.Speaker(Line);
            if (!interview && !duo)
            {
                if (value.Length > (english ? 115 : 68) && value.Contains('\n'))
                    return Array.ConvertAll(value.Split('\n'), part => new Page(speaker, part));
                return new[] { new Page(speaker, value) };
            }

            var parts = value.Split('\n');
            var pages = new Page[parts.Length];
            for (int i = 0; i < parts.Length; i++)
            {
                string part = parts[i];
                // Remove only the interview's outer quotation marks, not quoted dialogue.
                if (interview && i == 1) part = part.TrimStart('\'', '“');
                if (interview && i == parts.Length - 1) part = part.TrimEnd('\'', '”');
                if (part.StartsWith("LUX:", StringComparison.Ordinal) ||
                    part.StartsWith("FAUNA:", StringComparison.Ordinal))
                {
                    int colon = part.IndexOf(':');
                    speaker = part.Substring(0, colon);
                    part = part.Substring(colon + 1).TrimStart();
                }
                pages[i] = new Page(speaker, part);
            }
            return pages;
        }
    }
}
