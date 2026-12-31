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

        // Only an immediately preceding show from this run can add a backstage pick-up.
        // Script IDs, the authored lines, and the ending selector stay untouched.
        internal static void PrependRecap(List<DialogueBeat> lines, string key, StageResult last)
        {
            if (lines == null || last == null || !last.cleared || last.report == null) return;
            string next = last.stageId switch
            {
                "stage_01" => "intro_stage_02", "stage_02" => "intro_stage_03",
                "stage_03" => "intro_stage_04", "stage_04" => "intro_stage_05_boss", _ => null
            };
            if (next == null || next != key) return;

            bool high = last.rank == "A" || last.rank == "S";
            bool narrow = last.rank == "D";
            var r = last.report;
            bool missed = r.MissionsWon < r.MissionsTotal;
            bool hasCue = r.MissionsTotal > 0;
            if (!hasCue && !high && !narrow) return;
            var words = hasCue
                ? missed
                    ? (narrow ? ("아까 신호 놓쳤을 때, 진짜 끝난 줄 알았어.", "I missed that cue. Thought we were done for.")
                              : ("다들 따라 불러 주는데 나만 신호를 놓쳤네.", "They were all singing along, and I still missed the cue."))
                    : (high ? ("우리, 이제 눈만 봐도 들어갈 타이밍 아네!", "One look and we all came in together!")
                            : ("아까 네가 고개 안 끄덕였으면 나 한 박자 늦었어.", "Without that nod, I’d have come in a beat late."))
                : (high ? ("골목 끝에서도 따라 부르더라. 우리 노래를!", "Even at the end of the alley they were singing our song!")
                        : ("하마터면 저 골목에서 짐 쌀 뻔했네.", "We almost had to pack up in that alley."));
            if (!hasCue && last.stageId != "stage_01")
                words = high ? ("아직도 귀가 울려. 떼창 소리 때문에!", "My ears are still ringing from that chorus!")
                             : ("마지막 소절에 겨우 숨 돌렸다.", "I only caught my breath on the last line.");
            bool smile = high && !missed;
            lines.Insert(0, new DialogueBeat(new[] { key, "recap_" + last.stageId, "raccoon", "너구리",
                smile ? "happy" : "nervous", smile ? "Raccoon_Joy" : "Raccoon_Nervous",
                smile ? "lean" : "tilt", "", "", "", "", "", words.Item2 }, words.Item1));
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
