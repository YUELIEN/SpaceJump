using System;
using System.Collections.Generic;
using UnityEngine;

namespace SpaceJump.Game
{
    public enum LevelEventType
    {
        Meteor,
        Satellite,
        Alien,
        BeatGroup,
        BlackHoleMonster,
        /// <summary>Mars: a dust storm. Stand still until it has blown past.</summary>
        Sandstorm,
        /// <summary>Saturn: a stretch of the ring to get under. Stay down in a squat.</summary>
        RingDive,
        /// <summary>The black hole: a lock that opens to three moves done in the order shown.</summary>
        Combo,
    }

    /// <summary>One move of a combo. The numbers are the digits a level writes its combos with.</summary>
    public enum ComboMove { Jump = 1, Squat = 2, Hand = 3 }

    [Serializable]
    public struct LevelEventDef
    {
        [Tooltip("Seconds from the end of the countdown.")]
        public float time;
        public LevelEventType type;
        [Tooltip("For a monster: how many jumps it takes (0 uses the rules' number). For a combo: its moves as digits, 1 jump, 2 squat, 3 hand (0 is 123).")]
        public int amount;
        [Tooltip("The place whose monster and friends come with this event. Empty for the level's own.")]
        public string theme;

        public LevelEventDef(float time, LevelEventType type, int amount = 0)
        {
            this.time = time;
            this.type = type;
            this.amount = amount;
            theme = null;
        }
    }

    /// <summary>What the menus and the texts need to know about a level, without building it.</summary>
    public readonly struct LevelInfo
    {
        public readonly string Id;
        /// <summary>The name on the planet card and the badge.</summary>
        public readonly string Title;
        /// <summary>The picture in Resources/Sky for the card and the end of the journey bar.</summary>
        public readonly string Picture;
        /// <summary>What is said as the landing begins, and when the feet are down.</summary>
        public readonly string DepartText, ArriveText;

        public LevelInfo(string id, string title, string picture, string departText, string arriveText)
        {
            Id = id;
            Title = title;
            Picture = picture;
            DepartText = departText;
            ArriveText = arriveText;
        }
    }

    /// <summary>A level is a timeline of events. Edit the timeline to change the pacing; no other code needed.</summary>
    [CreateAssetMenu(menuName = "SpaceJump/Level Definition", fileName = "Level")]
    public sealed class LevelDefinition : ScriptableObject
    {
        public string levelId = "moon";
        public float duration = 240f;
        public float bpm = 110f;
        [Tooltip("When the breather in the middle starts: a stretch with nothing to do. Negative for none.")]
        public float restAt = -1f;
        public float restSeconds = 10f;
        public List<LevelEventDef> events = new List<LevelEventDef>();
        [Tooltip("The endless trip: no timeline of its own. Waves are made as it goes (EndlessWaves).")]
        public bool endless;
        /// <summary>More breathers, by their start times: the endless trip adds one after every wave.</summary>
        [NonSerialized] public readonly List<float> rests = new List<float>();

        /// <summary>True during a breather: nothing comes, and nobody has to jump.</summary>
        public bool IsResting(double levelTime)
        {
            return RestLeft(levelTime) > 0.0;
        }

        /// <summary>Seconds of the breather still to go, or 0 outside one.</summary>
        public double RestLeft(double levelTime)
        {
            if (restAt >= 0f && levelTime >= restAt && levelTime < restAt + restSeconds) return restAt + restSeconds - levelTime;
            for (int i = rests.Count - 1; i >= 0; i--)
            {
                if (levelTime >= rests[i]) return Math.Max(0.0, rests[i] + restSeconds - levelTime);
            }
            return 0.0;
        }

        /// <summary>The moves of a combo written as digits (123: jump, squat, hand).</summary>
        public static ComboMove[] MovesOf(int digits)
        {
            if (digits <= 0) digits = 123;
            var moves = new List<ComboMove>();
            for (; digits > 0; digits /= 10)
            {
                int d = digits % 10;
                if (d >= 1 && d <= 3) moves.Insert(0, (ComboMove)d);
            }
            if (moves.Count == 0) moves.Add(ComboMove.Jump);
            return moves.ToArray();
        }

        public double BeatInterval => 60.0 / Math.Max(1f, bpm);
        public LevelInfo Info => InfoOf(levelId);

        /// <summary>
        /// Every level, in the order they open: each one is unlocked by finishing the one before.
        /// The music gets a little faster each time, always inside the 100 to 130 jumps a minute
        /// that primary-school children skip at. A level is about two and a half minutes, with a
        /// breather in the middle, and each of the later three has one thing only it has.
        /// </summary>
        public static readonly LevelInfo[] Catalogue =
        {
            new LevelInfo("moon", "月球", "PlanetMoon", "前往月球！", "抵達月球！"),
            new LevelInfo("mars", "火星", "PlanetSmall", "前往火星！", "抵達火星！"),
            new LevelInfo("saturn", "土星環", "PlanetSaturn", "前往土星環！", "抵達土星環！"),
            // Through the black hole and out the other side: the last trip ends at home.
            new LevelInfo("blackhole", "黑洞", "CardBlackHole", "穿過黑洞回家！", "回到地球！"),
        };

        /// <summary>
        /// The endless trip. It is not one of the places in the catalogue: it opens when all of
        /// them have been visited, and has no end to reach.
        /// </summary>
        public const string EndlessId = "endless";
        public static readonly LevelInfo Endless = new LevelInfo(EndlessId, "無盡宇宙", "CardEndless", "電用完了，回家充電！", "回到地球！");

        public static LevelInfo InfoOf(string id)
        {
            if (id == EndlessId) return Endless;
            foreach (LevelInfo info in Catalogue) if (info.Id == id) return info;
            return Catalogue[0];
        }

        /// <summary>The level that finishing this one opens, or null after the last.</summary>
        public static string NextOf(string id)
        {
            for (int i = 0; i < Catalogue.Length - 1; i++) if (Catalogue[i].Id == id) return Catalogue[i + 1].Id;
            return null;
        }

        /// <summary>The first level is always open; each of the others once the one before it has been finished.</summary>
        public static bool IsOpen(string id, Func<string, bool> completed)
        {
            if (id == EndlessId)
            {
                foreach (LevelInfo info in Catalogue) if (!completed(info.Id)) return false;
                return true;
            }
            for (int i = 0; i < Catalogue.Length; i++)
                if (Catalogue[i].Id == id) return i == 0 || completed(Catalogue[i - 1].Id);
            return false;
        }

        /// <summary>Build a level by its id. An id that is not in the catalogue gives the first level.</summary>
        public static LevelDefinition Create(string id)
        {
            switch (id)
            {
                case "mars": return CreateMars();
                case "saturn": return CreateSaturn();
                case "blackhole": return CreateBlackHole();
                case EndlessId: return CreateEndless();
                default: return CreateMoon();
            }
        }

        static LevelEventDef M(float t) { return new LevelEventDef(t, LevelEventType.Meteor); }
        static LevelEventDef S(float t) { return new LevelEventDef(t, LevelEventType.Satellite); }
        static LevelEventDef A(float t) { return new LevelEventDef(t, LevelEventType.Alien); }
        static LevelEventDef B(float t) { return new LevelEventDef(t, LevelEventType.BeatGroup); }
        static LevelEventDef K(float t, int jumps) { return new LevelEventDef(t, LevelEventType.BlackHoleMonster, jumps); }
        static LevelEventDef D(float t) { return new LevelEventDef(t, LevelEventType.Sandstorm); }
        static LevelEventDef R(float t) { return new LevelEventDef(t, LevelEventType.RingDive); }
        static LevelEventDef C(float t, int moves) { return new LevelEventDef(t, LevelEventType.Combo, moves); }

        static LevelDefinition Make(string id, float bpm, float duration, float restAt, params LevelEventDef[] events)
        {
            var level = CreateInstance<LevelDefinition>();
            level.name = "Level_" + id;
            level.levelId = id;
            level.bpm = bpm;
            level.duration = duration;
            level.restAt = restAt;
            level.events = new List<LevelEventDef>(events);
            return level;
        }

        /// <summary>The endless trip: a steady 120 beats a minute, no timeline and no end.</summary>
        public static LevelDefinition CreateEndless()
        {
            LevelDefinition level = Make(EndlessId, 120f, 1e9f, -1f);
            level.restSeconds = EndlessWaves.RestSeconds;
            level.endless = true;
            return level;
        }

        /// <summary>The Moon: the first trip and the gentlest. Only the three basic moves, the beat and a monster.</summary>
        public static LevelDefinition CreateMoon()
        {
            return Make("moon", 110f, 155f, 76f,
                // Lift-off: free jumping only, then the first meteors
                M(14f), M(21f), M(28f),
                // Satellites
                S(36f), M(42f), S(48f),
                A(55f),
                // A meteor shower to the beat, then the breather
                B(63f),
                M(90f), S(96f), M(102f),
                B(108f),
                A(122f),
                // The Moon monster, then the landing
                K(128f, 30));
        }

        /// <summary>Mars: the most meteors, and its dust storms: stand still until they pass.</summary>
        public static LevelDefinition CreateMars()
        {
            return Make("mars", 116f, 155f, 79f,
                M(12f), M(18f), M(24f), M(29f),
                D(35f),
                S(46f), M(51f), S(56f),
                A(61f),
                B(67f),
                M(92f), M(97f), S(102f),
                D(107f),
                M(118f), A(123f),
                K(128f, 32));
        }

        /// <summary>Saturn's rings: three showers to the beat, and stretches of ring to squat under.</summary>
        public static LevelDefinition CreateSaturn()
        {
            return Make("saturn", 122f, 157f, 78f,
                M(10f), S(16f),
                B(22f),
                R(35f),
                A(46f),
                M(51f), M(56f), S(61f),
                B(66f),
                R(91f),
                M(102f), A(107f),
                B(112f),
                S(125f),
                K(130f, 34));
        }

        /// <summary>The black hole: the fastest, with locks that open to moves done in order, a monster halfway and its king at the end; then home.</summary>
        public static LevelDefinition CreateBlackHole()
        {
            return Make("blackhole", 128f, 158f, 70f,
                M(10f), S(15f),
                C(20f, 123),
                A(31f),
                B(36f),
                // The first monster, halfway; then the breather
                K(48f, 30),
                C(83f, 213),
                M(94f), S(99f),
                B(104f),
                C(116f, 312),
                A(127f),
                // The king
                K(132f, 36));
        }
    }
}
