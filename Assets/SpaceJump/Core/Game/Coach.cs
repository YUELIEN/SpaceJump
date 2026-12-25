using System;
using System.Collections.Generic;

namespace SpaceJump.Game
{
    /// <summary>The five things a level asks for with a rope.</summary>
    public enum Skill { Jump, Stop, Run, Sprint, Rhythm }

    /// <summary>What the coach has learnt about one child. It is kept in the save.</summary>
    [Serializable]
    public sealed class CoachModel
    {
        /// <summary>For each skill, a weight for each of Coach.Features. Empty: nothing learnt yet.</summary>
        public float[] weights = new float[0];
        /// <summary>For each skill, how many events it has learnt from.</summary>
        public int[] seen = new int[0];
        /// <summary>For each skill, how much easier (above 0) or harder than the standard its events were last set.</summary>
        public float[] ease = new float[0];
    }

    /// <summary>What was known when an event came, what was expected, and what happened.</summary>
    public sealed class EventRecord
    {
        public LevelEventType Type;
        public Skill Skill;
        public double Time;
        public float[] Inputs;
        public float Ease;
        /// <summary>The chance of success the model gave it before it was played.</summary>
        public float Expected;
        public bool Success;
    }

    /// <summary>
    /// A small model that learns one child while they play. For each skill it is a logistic
    /// regression: from how easy the event is set, how far into the level it comes, how unevenly
    /// the child is skipping and whether they are skipping at all, it gives the chance that the
    /// child will manage the event. Every event played is one more example to learn from
    /// (a step of gradient descent, pulled a little toward where it started so that a few odd
    /// events do not carry it off). The game then sets each event as easy or as hard as gives
    /// about the chance aimed for: hard enough to be a game, easy enough to keep going.
    /// Nothing leaves the computer, and nothing was trained beforehand.
    /// </summary>
    public sealed class Coach
    {
        public const int Skills = 5;
        /// <summary>Always 1; ease (-1 harder to 1 easier); part of the level gone (0 to 1); unevenness of the skipping (0 to 1); skipping just now (0 or 1).</summary>
        public const int Features = 5;
        const int Ease = 1;

        /// <summary>The chance of success the events are set for.</summary>
        public const float Aim = 0.75f;
        /// <summary>Events of a skill played at the standard before it is set easier or harder.</summary>
        public const int Warmup = 3;
        /// <summary>The most the ease of a skill moves from one event to the next.</summary>
        public const float EaseStep = 0.3f;

        // Where each skill starts, before anything is known about the child: what seems likely
        // for a child of six to nine with a rope. Stopping a rope is the hard one, more so from
        // full swing; everything gets harder late in a level and when the skipping is uneven.
        static readonly float[][] Start =
        {
            new[] { 1.4f, 1.2f, -0.3f, -0.4f, 0.5f },    // Jump
            new[] { 0.6f, 1.2f, -0.2f, -0.2f, -0.5f },   // Stop
            new[] { 1.0f, 1.2f, -0.5f, -0.6f, 0.2f },    // Run
            new[] { 0.6f, 1.2f, -0.6f, -0.4f, 0.2f },    // Sprint
            new[] { 0.8f, 1.2f, -0.4f, -0.8f, 0.3f },    // Rhythm
        };

        readonly CoachModel _model;
        /// <summary>False: it watches and learns, and every event stays as the rules say.</summary>
        public bool Sets = true;

        public Coach(CoachModel model)
        {
            _model = model ?? new CoachModel();
            if (_model.weights == null || _model.weights.Length != Skills * Features)
            {
                _model.weights = new float[Skills * Features];
                for (int s = 0; s < Skills; s++)
                    for (int f = 0; f < Features; f++) _model.weights[s * Features + f] = Start[s][f];
                _model.seen = new int[Skills];
                _model.ease = new float[Skills];
            }
            if (_model.seen == null || _model.seen.Length != Skills) _model.seen = new int[Skills];
            if (_model.ease == null || _model.ease.Length != Skills) _model.ease = new float[Skills];
        }

        public CoachModel Model => _model;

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

        /// <summary>A meteor is one jump at one moment: there is nothing about it to set easier or harder.</summary>
        public static bool CanBeSet(Skill skill) { return skill != Skill.Jump; }

        public static float[] Inputs(float levelPart, float unevenness, bool skipping)
        {
            return new[] { 1f, 0f, Clamp(levelPart, 0f, 1f), Clamp(unevenness, 0f, 1f), skipping ? 1f : 0f };
        }

        public int Seen(Skill skill) { return _model.seen[(int)skill]; }
        public float EaseOf(Skill skill) { return _model.ease[(int)skill]; }

        /// <summary>The chance that the child manages an event of this skill, given what is known as it comes.</summary>
        public float Predict(Skill skill, float[] inputs)
        {
            double z = 0;
            for (int f = 0; f < Features; f++) z += _model.weights[(int)skill * Features + f] * inputs[f];
            return (float)(1.0 / (1.0 + Math.Exp(-z)));
        }

        /// <summary>The chance at the standard setting, in the middle of a level, skipping evenly: the skill as one number.</summary>
        public float Standing(Skill skill)
        {
            return Predict(skill, Inputs(0.5f, 0.2f, true));
        }

        /// <summary>
        /// Set how easy the event coming is to be, so that the chance of managing it is about Aim.
        /// It is written into the inputs. The first few of a skill are played at the standard.
        /// </summary>
        public float Choose(Skill skill, float[] inputs)
        {
            int s = (int)skill;
            inputs[Ease] = 0f;
            if (!Sets || !CanBeSet(skill) || _model.seen[s] < Warmup) return _model.ease[s] = 0f;
            double z = 0;
            for (int f = 0; f < Features; f++) z += _model.weights[s * Features + f] * inputs[f];
            double wanted = (Math.Log(Aim / (1.0 - Aim)) - z) / _model.weights[s * Features + Ease];
            float last = _model.ease[s];
            float ease = Clamp((float)wanted, Math.Max(-1f, last - EaseStep), Math.Min(1f, last + EaseStep));
            inputs[Ease] = _model.ease[s] = ease;
            return ease;
        }

        /// <summary>Learn from one event played: what was known as it came, and whether it was managed.</summary>
        public void Learn(Skill skill, float[] inputs, bool success)
        {
            int s = (int)skill;
            float error = (success ? 1f : 0f) - Predict(skill, inputs);
            // Big steps at first, when little is known; smaller ones later.
            float rate = Math.Max(0.06f, 0.5f / (1f + _model.seen[s] / 6f));
            for (int f = 0; f < Features; f++)
            {
                int i = s * Features + f;
                _model.weights[i] += rate * (error * inputs[f] - 0.02f * (_model.weights[i] - Start[s][f]));
            }
            // Easier is never taken to be harder, whatever a run of luck says.
            int e = s * Features + Ease;
            if (_model.weights[e] < 0.4f) _model.weights[e] = 0.4f;
            _model.seen[s]++;
        }

        static float Clamp(float v, float min, float max) { return v < min ? min : v > max ? max : v; }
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
        /// <summary>Jumps a minute while skipping (from the middle gap between jumps). 0: too few jumps to say.</summary>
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
        public int[] tries = new int[Coach.Skills];
        public int[] wins = new int[Coach.Skills];
    }

    /// <summary>Turns the times of the jumps into the numbers of a run, and the numbers into a few words.</summary>
    public static class Analysis
    {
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

            if (gaps.Count >= 5) stats.pace = (float)(60.0 / Median(gaps));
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
                stats.fade = (float)Math.Round(100.0 * (Median(early) / Median(late) - 1.0));
            }
            return stats;
        }

        static bool Overlaps(IReadOnlyList<double[]> spans, double from, double to)
        {
            foreach (double[] s in spans) if (s[0] < to && s[1] > from) return true;
            return false;
        }

        static double Median(List<double> values)
        {
            var sorted = new List<double>(values);
            sorted.Sort();
            int mid = sorted.Count / 2;
            return sorted.Count % 2 == 1 ? sorted[mid] : 0.5 * (sorted[mid - 1] + sorted[mid]);
        }

        /// <summary>The skill with the lowest standing among those the model has seen enough of; -1 when none has been.</summary>
        public static int Weakest(Coach coach, bool strongest = false)
        {
            int pick = -1;
            float value = 0;
            for (int s = 0; s < Coach.Skills; s++)
            {
                if (coach.Seen((Skill)s) < Coach.Warmup) continue;
                float standing = coach.Standing((Skill)s);
                if (pick < 0 || (strongest ? standing > value : standing < value)) { pick = s; value = standing; }
            }
            return pick;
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
            for (int s = 0; s < Coach.Skills; s++)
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
}
