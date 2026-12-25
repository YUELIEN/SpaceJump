using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace SpaceJump.Game
{
    /// <summary>The five things a level asks for with a rope.</summary>
    public enum Skill { Jump, Stop, Run, Sprint, Rhythm }

    /// <summary>One event of a run, for looking at afterwards: what it asked for, how the child was skipping as it came, and how it went.</summary>
    public sealed class EventRecord
    {
        public LevelEventType Type;
        public Skill Skill;
        /// <summary>Level time it appeared, and the times between which the child's action counted.</summary>
        public double Time, WindowStart, WindowEnd;
        /// <summary>Jumps asked for and jumps made (runs, sprint, monster); things to hit and things hit (beat group).</summary>
        public int Target, Progress, Beats, BeatsHit;
        /// <summary>The part of the level gone as it came (0 to 1).</summary>
        public float LevelPart;
        /// <summary>How unevenly the last few jumps came (0 like a clock, to 1).</summary>
        public float Unevenness;
        /// <summary>Whether the child was skipping as it came.</summary>
        public bool Skipping;
        /// <summary>False when the run was left before the event was over.</summary>
        public bool Resolved;
        public bool Success;
    }

    /// <summary>One run of a level in numbers. Everything comes from when each jump was, and how the events went.</summary>
    [Serializable]
    public sealed class SessionStats
    {
        public string date = "";
        public string level = "";
        public int jumps;
        public int stars;
        public int score;
        /// <summary>Jumps a minute while skipping (from the mean gap between jumps of a run). 0: too few jumps to say.</summary>
        public float pace;
        /// <summary>How even the skipping was, 0 to 100. -1: too few jumps to say.</summary>
        public float steady = -1f;
        /// <summary>The most jumps one after another without a break.</summary>
        public int longest;
        /// <summary>Times the skipping broke off when nothing asked for it.</summary>
        public int breaks;
        /// <summary>The speed in the last third against the first, in percent: -8 is 8% slower. Only when fadeKnown.</summary>
        public float fade;
        public bool fadeKnown;
        /// <summary>For each skill, events tried and events managed.</summary>
        public int[] tries = new int[Analysis.Skills];
        public int[] wins = new int[Analysis.Skills];
    }

    /// <summary>Turns the times of the jumps into the numbers of a run, and the numbers into a few words.</summary>
    public static class Analysis
    {
        public const int Skills = 5;

        public static Skill SkillOf(LevelEventType type)
        {
            switch (type)
            {
                case LevelEventType.Satellite:
                case LevelEventType.Sandstorm: return Skill.Stop;
                case LevelEventType.Alien:
                case LevelEventType.RingDive:
                case LevelEventType.BlackHoleMonster: return Skill.Run;
                case LevelEventType.Sprint: return Skill.Sprint;
                case LevelEventType.BeatGroup: return Skill.Rhythm;
                default: return Skill.Jump;
            }
        }

        public static readonly string[] SkillNames = { "跳準", "停住", "連跳", "衝刺", "節奏" };

        /// <summary>
        /// takeOffs: level time of every jump, in order. quiet: spans (start, end) in which not
        /// jumping was asked for or allowed: a break in them is not counted against the child.
        /// push: spans in which going faster than usual was asked for: they say nothing about tiring.
        /// runGap: a longer time between two jumps than this is a break.
        /// </summary>
        public static SessionStats Measure(IReadOnlyList<double> takeOffs, IReadOnlyList<double[]> quiet, IReadOnlyList<double[]> push,
            IReadOnlyList<EventRecord> events, double runGap)
        {
            var stats = new SessionStats { jumps = takeOffs.Count };
            foreach (EventRecord e in events)
            {
                stats.tries[(int)e.Skill]++;
                if (e.Success) stats.wins[(int)e.Skill]++;
            }
            if (takeOffs.Count == 0) return stats;

            var gaps = new List<double>();        // between two jumps of one run
            var gapTimes = new List<double>();
            var fours = new List<double>();       // the time four jumps took, run by run
            int run = 1, runStart = 0;
            stats.longest = 1;
            for (int i = 1; i <= takeOffs.Count; i++)
            {
                bool broken = i == takeOffs.Count || takeOffs[i] - takeOffs[i - 1] > runGap;
                if (!broken)
                {
                    gaps.Add(takeOffs[i] - takeOffs[i - 1]);
                    gapTimes.Add(takeOffs[i]);
                    run++;
                    continue;
                }
                stats.longest = Math.Max(stats.longest, run);
                for (int k = runStart; k + 4 < runStart + run; k += 4) fours.Add(takeOffs[k + 4] - takeOffs[k]);
                // A break that nothing asked for. Only one that follows some skipping and is
                // followed by more: standing about between things is not a break.
                if (i < takeOffs.Count && run >= 3 && !Overlaps(quiet, takeOffs[i - 1], takeOffs[i])) stats.breaks++;
                run = 1;
                runStart = i;
            }

            if (gaps.Count >= 5) stats.pace = (float)(60.0 / Mean(gaps));
            // Evenness from the time four jumps take: the rope reports about ten times a second,
            // which shakes a single gap far more than it shakes four.
            if (fours.Count >= 4)
            {
                double mean = 0, var = 0;
                foreach (double d in fours) mean += d;
                mean /= fours.Count;
                foreach (double d in fours) var += (d - mean) * (d - mean);
                double spread = Math.Sqrt(var / fours.Count) / mean;
                stats.steady = (float)Math.Round(100.0 * (1.0 - Math.Min(1.0, spread / 0.3)));
            }
            // Tiring: the speed while skipping late in the run against early in it.
            double first = takeOffs[0], span = takeOffs[takeOffs.Count - 1] - first;
            var early = new List<double>();
            var late = new List<double>();
            for (int i = 0; i < gaps.Count; i++)
            {
                if (Overlaps(push, gapTimes[i] - gaps[i], gapTimes[i])) continue;
                if (gapTimes[i] < first + span / 3) early.Add(gaps[i]);
                else if (gapTimes[i] > first + span * 2 / 3) late.Add(gaps[i]);
            }
            if (early.Count >= 8 && late.Count >= 8)
            {
                stats.fadeKnown = true;
                stats.fade = (float)Math.Round(100.0 * (Mean(early) / Mean(late) - 1.0));
            }
            return stats;
        }

        static bool Overlaps(IReadOnlyList<double[]> spans, double from, double to)
        {
            foreach (double[] s in spans) if (s[0] < to && s[1] > from) return true;
            return false;
        }

        // The mean and not the middle one: the rope reports about ten times a second, so single
        // gaps come in steps, and the middle one jumps from step to step.
        static double Mean(List<double> values)
        {
            double sum = 0;
            foreach (double v in values) sum += v;
            return sum / values.Count;
        }

        /// <summary>
        /// Two short lines for the child after a run: something that went well, and one thing to
        /// try next time. before: the runs before this one, oldest first.
        /// </summary>
        public static void ChildWords(SessionStats now, IReadOnlyList<SessionStats> before, out string praise, out string next)
        {
            int bestRun = 0;
            float lastSteady = -1f;
            foreach (SessionStats s in before)
            {
                bestRun = Math.Max(bestRun, s.longest);
                if (s.steady >= 0) lastSteady = s.steady;
            }
            int strong = -1, weak = -1;
            float strongRate = 0f, weakRate = 1f;
            for (int s = 0; s < Analysis.Skills; s++)
            {
                if (now.tries[s] < 2) continue;
                float rate = (float)now.wins[s] / now.tries[s];
                if (rate > strongRate) { strong = s; strongRate = rate; }
                if (rate < weakRate) { weak = s; weakRate = rate; }
            }

            if (before.Count > 0 && now.longest > bestRun && now.longest >= 10) praise = "連跳 " + now.longest + " 下，新紀錄！";
            else if (now.steady >= 0 && lastSteady >= 0 && now.steady >= lastSteady + 5) praise = "這次跳得比上次更穩！";
            else if (strong >= 0 && strongRate >= 0.8f) praise = StrongWords[strong];
            else if (now.longest >= 10) praise = "一口氣連跳了 " + now.longest + " 下！";
            else praise = "跳了 " + now.jumps + " 下，好棒！";

            if (weak >= 0 && weakRate < 0.6f) next = WeakWords[weak];
            else if (now.fadeKnown && now.fade <= -10) next = "下次後半段也用一樣的速度跳";
            else next = "下次目標：連跳 " + (Math.Max(now.longest, 5) / 5 * 5 + 5) + " 下不中斷";
        }

        static readonly string[] StrongWords =
        {
            "隕石都被你打碎了！", "說停就停，停得真好！", "連跳一下都沒斷！", "衝刺好快！", "節奏抓得好準！",
        };

        static readonly string[] WeakWords =
        {
            "下次看到隕石飛來就跳", "下次看到「停」，先把繩子停住", "下次連跳的時候不要停下來",
            "下次衝刺再快一點點", "下次用一樣的速度一直跳",
        };
    }

    /// <summary>
    /// A run written out as rows of three tables, for whoever studies the children's skipping:
    /// one row for the run, one for each event, one for each jump. Every row starts with the
    /// run, the computer and the child's number, so files from many computers can be put together.
    /// </summary>
    public static class DataRows
    {
        public const string RunsHeader = "run_id,station,player,date,level,input,finished,seconds,jumps,score,stars,waves,events_total,events_ok,"
            + "pace_per_min,steadiness,longest_run,breaks,fade_percent,fade_known,"
            + "jump_tries,jump_ok,stop_tries,stop_ok,run_tries,run_ok,sprint_tries,sprint_ok,rhythm_tries,rhythm_ok,version";
        public const string EventsHeader = "run_id,station,player,index,type,skill,start_s,window_start_s,window_end_s,target,progress,beats,beats_hit,"
            + "level_part,unevenness,skipping,resolved,success";
        public const string JumpsHeader = "run_id,station,player,n,time_s";

        static string F(double v, string format = "0.###") { return v.ToString(format, CultureInfo.InvariantCulture); }
        static string B(bool v) { return v ? "1" : "0"; }

        public static string Run(string key, string input, bool finished, double seconds, int waves, int eventsTotal, int eventsOk, SessionStats s, string version)
        {
            var sb = new StringBuilder(key);
            sb.Append(',').Append(s.date).Append(',').Append(s.level).Append(',').Append(input).Append(',').Append(B(finished))
              .Append(',').Append(F(seconds, "0.#")).Append(',').Append(s.jumps).Append(',').Append(s.score).Append(',').Append(s.stars)
              .Append(',').Append(waves).Append(',').Append(eventsTotal).Append(',').Append(eventsOk)
              .Append(',').Append(s.pace > 0 ? F(s.pace, "0.#") : "").Append(',').Append(s.steady >= 0 ? F(s.steady, "0") : "")
              .Append(',').Append(s.longest).Append(',').Append(s.breaks)
              .Append(',').Append(s.fadeKnown ? F(s.fade, "0") : "").Append(',').Append(B(s.fadeKnown));
            for (int i = 0; i < Analysis.Skills; i++) sb.Append(',').Append(s.tries[i]).Append(',').Append(s.wins[i]);
            return sb.Append(',').Append(version).ToString();
        }

        public static List<string> Events(string key, IReadOnlyList<EventRecord> events)
        {
            var rows = new List<string>();
            for (int i = 0; i < events.Count; i++)
            {
                EventRecord e = events[i];
                rows.Add(key + "," + i + "," + e.Type + "," + e.Skill + "," + F(e.Time) + "," + F(e.WindowStart) + "," + F(e.WindowEnd)
                    + "," + e.Target + "," + e.Progress + "," + e.Beats + "," + e.BeatsHit
                    + "," + F(e.LevelPart) + "," + F(e.Unevenness) + "," + B(e.Skipping) + "," + B(e.Resolved) + "," + B(e.Success));
            }
            return rows;
        }

        public static List<string> Jumps(string key, IReadOnlyList<double> takeOffs)
        {
            var rows = new List<string>();
            for (int i = 0; i < takeOffs.Count; i++) rows.Add(key + "," + (i + 1) + "," + F(takeOffs[i]));
            return rows;
        }
    }
}
