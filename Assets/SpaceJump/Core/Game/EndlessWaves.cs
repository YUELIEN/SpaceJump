using System;
using System.Collections.Generic;

namespace SpaceJump.Game
{
    /// <summary>One wave of the endless trip: its events, its breather, and when the next begins.</summary>
    public sealed class EndlessWave
    {
        /// <summary>0 for the first.</summary>
        public int Index;
        /// <summary>The place whose monster, friends and own event this wave has.</summary>
        public string Theme;
        public float Start;
        /// <summary>When the breather after the wave starts: the wave is cleared then.</summary>
        public float RestAt;
        /// <summary>When the next wave starts.</summary>
        public float End;
        public readonly List<LevelEventDef> Events = new List<LevelEventDef>();
    }

    /// <summary>
    /// The endless trip, open once every place has been visited: wave after wave, each a short
    /// level in the manner of one of the four places in turn, with a breather after it. Later
    /// waves leave less time between things and their monsters take more jumps. Pure logic.
    /// </summary>
    public static class EndlessWaves
    {
        /// <summary>Free jumping before the first wave.</summary>
        public const float FirstStart = 8f;
        public const float RestSeconds = 10f;
        /// <summary>From a wave being announced to its first event: time to read which wave it is.</summary>
        public const float Announce = 2.5f;

        public static readonly string[] Themes = { "moon", "mars", "saturn", "blackhole" };

        /// <summary>How long after it appears an event of this kind can still be going on.</summary>
        public static float Length(LevelEventType type, GameRules rules, float bpm)
        {
            float beat = 60f / Math.Max(1f, bpm);
            switch (type)
            {
                case LevelEventType.Meteor: return rules.meteorWindowEnd;
                case LevelEventType.Satellite: return rules.satelliteLead + rules.satelliteWindow;
                case LevelEventType.Alien: return rules.alienWindow;
                // Half a beat more: a group starts on the beat nearest to its time.
                case LevelEventType.BeatGroup:
                    return (rules.beatLeadIn + (rules.beatGroupBeats - 1) * Math.Max(1, rules.beatEvery) + 0.5f + rules.beatSlack) * beat + rules.beatTolerance;
                case LevelEventType.BlackHoleMonster: return rules.monsterSeconds;
                case LevelEventType.Sandstorm: return rules.stillLead + rules.stillWindow;
                case LevelEventType.RingDive: return rules.ringLead + rules.ringWindow;
                case LevelEventType.Combo: return rules.comboLead + rules.comboWindow;
                default: return 0f;
            }
        }

        /// <summary>The pause from the end of one thing to the start of the next: shorter as the waves go on.</summary>
        public static float Gap(int wave, GameRules rules)
        {
            return Math.Max(rules.endlessGapMin, rules.endlessGap - rules.endlessGapStep * wave);
        }

        public static int MonsterJumps(int wave, GameRules rules)
        {
            return Math.Min(rules.endlessMonsterMax, rules.endlessMonsterBase + rules.endlessMonsterStep * wave);
        }

        public static EndlessWave Build(int index, float start, float bpm, GameRules rules, Random random)
        {
            var wave = new EndlessWave { Index = index, Theme = Themes[index % Themes.Length], Start = start };
            float gap = Gap(index, rules);
            float t = start + Announce;
            float lastEnd = t;

            void Add(LevelEventType type, int amount = 0)
            {
                wave.Events.Add(new LevelEventDef(t, type, amount) { theme = wave.Theme });
                lastEnd = t + Length(type, rules, bpm);
                t = lastEnd + gap;
            }

            // Meteors and satellites to warm up: more of them in later waves, never three the same running.
            int small = 3 + Math.Min(2, index / 2);
            LevelEventType before = LevelEventType.Alien;
            int run = 0;
            for (int i = 0; i < small; i++)
            {
                LevelEventType type = random.Next(5) < 3 ? LevelEventType.Meteor : LevelEventType.Satellite;
                if (type == before && run >= 2) type = type == LevelEventType.Meteor ? LevelEventType.Satellite : LevelEventType.Meteor;
                run = type == before ? run + 1 : 1;
                before = type;
                Add(type);
            }
            Add(LevelEventType.Alien);

            // What only this place has. The Moon has nothing of its own: two more meteors.
            switch (wave.Theme)
            {
                case "mars": Add(LevelEventType.Sandstorm); break;
                case "saturn": Add(LevelEventType.RingDive); break;
                case "blackhole": Add(LevelEventType.Combo, Orders[random.Next(Orders.Length)]); break;
                default: Add(LevelEventType.Meteor); Add(LevelEventType.Meteor); break;
            }

            Add(LevelEventType.BeatGroup);
            Add(LevelEventType.Alien);
            Add(LevelEventType.BlackHoleMonster, MonsterJumps(index, rules));

            wave.RestAt = lastEnd + 1f;
            wave.End = wave.RestAt + RestSeconds + 1.5f;
            return wave;
        }

        // Every order of one, two and three jumps.
        static readonly int[] Orders = { 123, 132, 213, 231, 312, 321 };
    }
}
