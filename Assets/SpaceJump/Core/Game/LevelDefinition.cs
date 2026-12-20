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

        public LevelEventDef(float time, LevelEventType type)
        {
            this.time = time;
            this.type = type;
        }
    }

    /// <summary>A level is a timeline of events. Edit the asset to change the pacing; no code needed.</summary>
    [CreateAssetMenu(menuName = "SpaceJump/Level Definition", fileName = "Level")]
    public sealed class LevelDefinition : ScriptableObject
    {
        public string levelId = "moon";
        public float duration = 240f;
        public float bpm = 110f;
        public List<LevelEventDef> events = new List<LevelEventDef>();

        public double BeatInterval => 60.0 / Math.Max(1f, bpm);

        /// <summary>The moon level from the spec: 20 events, slow to fast, about 4 minutes.</summary>
        public static LevelDefinition CreateMoon()
        {
            var level = CreateInstance<LevelDefinition>();
            level.name = "Level_Moon";
            level.levelId = "moon";
            level.duration = 240f;
            level.bpm = 110f;
            level.events = new List<LevelEventDef>
            {
                // 1 Lift-off 0:00-0:20: free jumping only.
                // 2 Meteor belt 0:20-1:00
                new LevelEventDef(22f, LevelEventType.Meteor),
                new LevelEventDef(31f, LevelEventType.Meteor),
                new LevelEventDef(40f, LevelEventType.Meteor),
                new LevelEventDef(49f, LevelEventType.Meteor),
                // 3 Satellite orbit 1:00-1:40
                new LevelEventDef(62f, LevelEventType.Satellite),
                new LevelEventDef(69f, LevelEventType.Meteor),
                new LevelEventDef(76f, LevelEventType.Satellite),
                new LevelEventDef(83f, LevelEventType.Meteor),
                new LevelEventDef(90f, LevelEventType.Satellite),
                // 4 Distress call 1:40-1:55 (a breather)
                new LevelEventDef(102f, LevelEventType.Alien),
                // 5 Beat jumping 1:55-2:35
                new LevelEventDef(117f, LevelEventType.BeatGroup),
                new LevelEventDef(136f, LevelEventType.BeatGroup),
                // 6 Mixed 2:35-3:15
                new LevelEventDef(157f, LevelEventType.Meteor),
                new LevelEventDef(163f, LevelEventType.Satellite),
                new LevelEventDef(169f, LevelEventType.Meteor),
                new LevelEventDef(175f, LevelEventType.Alien),
                new LevelEventDef(181f, LevelEventType.Satellite),
                new LevelEventDef(187f, LevelEventType.Meteor),
                // 7 Preview 3:15-3:25 (a breather)
                new LevelEventDef(196f, LevelEventType.Alien),
                // 8 Black hole monster 3:25-3:45
                new LevelEventDef(205f, LevelEventType.BlackHoleMonster),
                // 9 Landing 3:45-4:00
            };
            return level;
        }
    }
}
