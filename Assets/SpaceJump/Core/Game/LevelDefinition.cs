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
    }

    [Serializable]
    public struct LevelEventDef
    {
        [Tooltip("Seconds from the end of the countdown.")]
        public float time;
        public LevelEventType type;
        [Tooltip("For the black hole monster: how many jumps it takes. 0 uses the rules' number.")]
        public int amount;

        public LevelEventDef(float time, LevelEventType type, int amount = 0)
        {
            this.time = time;
            this.type = type;
            this.amount = amount;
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
        public List<LevelEventDef> events = new List<LevelEventDef>();

        public double BeatInterval => 60.0 / Math.Max(1f, bpm);
        public LevelInfo Info => InfoOf(levelId);

        /// <summary>
        /// Every level, in the order they open: each one is unlocked by finishing the one before.
        /// The music gets a little faster each time, always inside the 100 to 130 jumps a minute
        /// that primary-school children skip at.
        /// </summary>
        public static readonly LevelInfo[] Catalogue =
        {
            new LevelInfo("moon", "月球", "PlanetMoon", "前往月球！", "抵達月球！"),
            new LevelInfo("mars", "火星", "PlanetSmall", "前往火星！", "抵達火星！"),
            new LevelInfo("saturn", "土星環", "PlanetSaturn", "前往土星環！", "抵達土星環！"),
            // Through the black hole and out the other side: the last trip ends at home.
            new LevelInfo("blackhole", "黑洞", "CardBlackHole", "穿過黑洞回家！", "回到地球！"),
        };

        public static LevelInfo InfoOf(string id)
        {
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
                default: return CreateMoon();
            }
        }

        static LevelEventDef M(float t) { return new LevelEventDef(t, LevelEventType.Meteor); }
        static LevelEventDef S(float t) { return new LevelEventDef(t, LevelEventType.Satellite); }
        static LevelEventDef A(float t) { return new LevelEventDef(t, LevelEventType.Alien); }
        static LevelEventDef B(float t) { return new LevelEventDef(t, LevelEventType.BeatGroup); }
        static LevelEventDef K(float t, int jumps) { return new LevelEventDef(t, LevelEventType.BlackHoleMonster, jumps); }

        static LevelDefinition Make(string id, float bpm, float duration, params LevelEventDef[] events)
        {
            var level = CreateInstance<LevelDefinition>();
            level.name = "Level_" + id;
            level.levelId = id;
            level.bpm = bpm;
            level.duration = duration;
            level.events = new List<LevelEventDef>(events);
            return level;
        }

        /// <summary>The Moon: 20 events, slow to fast, about 4 minutes. The first trip, and the gentlest.</summary>
        public static LevelDefinition CreateMoon()
        {
            return Make("moon", 110f, 240f,
                // 1 Lift-off 0:00-0:20: free jumping only.
                // 2 Meteor belt 0:20-1:00
                M(22f), M(31f), M(40f), M(49f),
                // 3 Satellite orbit 1:00-1:40
                S(62f), M(69f), S(76f), M(83f), S(90f),
                // 4 Distress call 1:40-1:55 (a breather)
                A(102f),
                // 5 Meteor showers to the beat 1:55-2:35
                B(117f), B(136f),
                // 6 Mixed 2:35-3:15
                M(157f), S(163f), M(169f), A(175f), S(181f), M(187f),
                // 7 A breather 3:15-3:25
                A(196f),
                // 8 Black hole monster 3:25-3:45, then the landing
                K(205f, 30));
        }

        /// <summary>Mars: a storm of rocks. Meteors come thicker; 25 events.</summary>
        public static LevelDefinition CreateMars()
        {
            return Make("mars", 116f, 235f,
                // 1 Lift-off, then straight into the rock storm
                M(18f), M(25f), M(31f), M(37f), M(43f), M(49f),
                // 2 Satellites between the rocks
                S(60f), M(66f), S(72f), M(78f), S(84f), M(89f),
                // 3 A breather
                A(98f),
                // 4 Two showers to the beat
                B(110f), B(126f),
                // 5 Mixed, quicker
                M(144f), S(150f), M(155f), A(161f), S(168f), M(173f), M(178f), S(184f),
                // 6 A breather, then the monster
                A(192f),
                K(200f, 32));
        }

        /// <summary>Saturn's rings: the rocks of the ring come round in time with the music. Four showers; 24 events.</summary>
        public static LevelDefinition CreateSaturn()
        {
            return Make("saturn", 122f, 237f,
                M(16f), M(22f), S(28f),
                B(36f),
                A(52f),
                M(60f), M(65f), M(70f), S(76f), S(82f),
                B(90f),
                A(106f),
                M(114f), S(119f), M(124f), S(129f),
                B(137f),
                M(153f), M(158f), A(164f),
                B(172f),
                S(188f), A(194f),
                K(202f, 34));
        }

        /// <summary>The black hole: the fastest, with a monster halfway and its king at the end; then home. 27 events.</summary>
        public static LevelDefinition CreateBlackHole()
        {
            return Make("blackhole", 128f, 238f,
                M(14f), M(19f), M(24f), M(29f), S(34f), S(39f),
                A(45f),
                B(54f),
                M(68f), S(73f), M(78f), S(83f),
                // The first monster, halfway
                K(90f, 30),
                A(114f),
                B(122f),
                M(136f), M(140f), M(144f), S(149f), S(154f),
                A(160f),
                B(168f),
                M(182f), S(186f), M(191f),
                A(195f),
                // The king
                K(203f, 36));
        }
    }
}
