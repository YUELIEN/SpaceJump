using System;
using System.Collections.Generic;
using SpaceJump.Motion;

namespace SpaceJump.Game
{
    /// <summary>What the level needs to know about the player right now.</summary>
    public interface IMotionState
    {
        bool IsSquatting { get; }
        bool IsHandRaised { get; }
    }

    /// <summary>One event while it is on stage.</summary>
    public sealed class ActiveEvent
    {
        public int Index;
        public LevelEventType Type;
        /// <summary>How many events of the same type came before this one in the level.</summary>
        public int Ordinal;
        /// <summary>Level time when the event appears.</summary>
        public double StartTime;
        /// <summary>The player's action only counts between WindowStart and WindowEnd.</summary>
        public double WindowStart;
        public double WindowEnd;
        public bool Resolved;
        public bool Success;
        public int PointsGained;

        // Beat group
        public double FirstBeatTime;
        public double BeatInterval;
        public bool[] BeatHit;
        public int BeatsHit;

        // Black hole monster
        public int Progress;
        public int Target;

        // Dust storm and ring dive: how long it has been kept up, and how long it takes.
        public double Held;
        public double HoldNeeded;
        /// <summary>Dust storm: the level time the standing still began again.</summary>
        public double StillSince;

        // Combo
        public ComboMove[] Moves;
        public int MovesDone;
    }

    /// <summary>
    /// Runs a level timeline. Pure logic: call Tick with the level time, pass in motion events,
    /// and listen to the events to draw things.
    /// </summary>
    public sealed class LevelRunner
    {
        readonly LevelDefinition _level;
        readonly GameRules _rules;
        readonly ScoreKeeper _score;
        readonly IMotionState _motion;
        readonly List<LevelEventDef> _timeline;
        readonly List<ActiveEvent> _active = new List<ActiveEvent>();
        readonly Dictionary<LevelEventType, int> _seen = new Dictionary<LevelEventType, int>();
        int _next;
        double _time;
        bool _started;

        public event Action<ActiveEvent> EventStarted;
        public event Action<ActiveEvent> EventResolved;
        /// <summary>A beat was hit: the event and the beat index.</summary>
        public event Action<ActiveEvent, int> BeatHit;
        public event Action<ActiveEvent> MonsterProgress;
        /// <summary>A move of a combo was done.</summary>
        public event Action<ActiveEvent> ComboStep;
        /// <summary>The player moved in a dust storm: the standing still starts again.</summary>
        public event Action<ActiveEvent> StillBroken;
        /// <summary>A counted jump and the points it gave.</summary>
        public event Action<int> JumpCounted;
        public event Action Finished;

        public IReadOnlyList<ActiveEvent> Active => _active;
        public double Time => _time;
        public double Duration => _level.duration;
        public double BeatInterval => _level.BeatInterval;
        public bool IsFinished { get; private set; }
        /// <summary>True once every event on the timeline has come and gone (never, for a level with none).</summary>
        public bool AllEventsDone => _timeline.Count > 0 && _next >= _timeline.Count && _active.Count == 0;
        /// <summary>The level time at which the latest event was resolved.</summary>
        public double LastResolveTime { get; private set; }
        public ScoreKeeper Score => _score;

        public LevelRunner(LevelDefinition level, GameRules rules, ScoreKeeper score, IMotionState motion)
        {
            _level = level ?? throw new ArgumentNullException(nameof(level));
            _rules = rules ?? throw new ArgumentNullException(nameof(rules));
            _score = score ?? throw new ArgumentNullException(nameof(score));
            _motion = motion;
            _timeline = new List<LevelEventDef>(level.events);
            _timeline.Sort((a, b) => a.time.CompareTo(b.time));
            _score.EventsTotal = _timeline.Count;
        }

        /// <summary>Advance to the given level time (seconds since the countdown ended).</summary>
        public void Tick(double levelTime)
        {
            if (IsFinished) return;
            double dt = _started ? Math.Max(0.0, levelTime - _time) : 0.0;
            _started = true;
            _time = levelTime;
            _score.Tick((float)dt);

            while (_next < _timeline.Count && _timeline[_next].time <= levelTime)
            {
                Spawn(_timeline[_next], _next);
                _next++;
            }

            for (int i = _active.Count - 1; i >= 0; i--)
            {
                ActiveEvent e = _active[i];
                switch (e.Type)
                {
                    case LevelEventType.Satellite:
                        if (levelTime >= e.WindowStart && _motion != null && _motion.IsSquatting) { Resolve(e, true); continue; }
                        break;
                    case LevelEventType.Alien:
                        if (levelTime >= e.WindowStart && _motion != null && _motion.IsHandRaised) { Resolve(e, true); continue; }
                        break;
                    case LevelEventType.BeatGroup:
                        if (levelTime > e.WindowEnd)
                        {
                            int need = (int)Math.Ceiling(e.BeatHit.Length * _rules.beatGroupPass - 1e-6);
                            Resolve(e, e.BeatsHit >= need);
                            continue;
                        }
                        break;
                    case LevelEventType.Sandstorm:
                        if (levelTime < e.WindowStart || levelTime > e.WindowEnd) break;
                        if (_motion != null && _motion.IsSquatting) BreakStill(e, levelTime);
                        e.Held = Math.Min(e.HoldNeeded, levelTime - e.StillSince);
                        if (e.Held >= e.HoldNeeded) { Resolve(e, true); continue; }
                        break;
                    case LevelEventType.RingDive:
                        if (levelTime < e.WindowStart || levelTime > e.WindowEnd) break;
                        if (_motion != null && _motion.IsSquatting) e.Held = Math.Min(e.HoldNeeded, e.Held + dt);
                        if (e.Held >= e.HoldNeeded) { Resolve(e, true); continue; }
                        break;
                    case LevelEventType.Combo:
                        if (levelTime < e.WindowStart || levelTime > e.WindowEnd || _motion == null) break;
                        if ((e.Moves[e.MovesDone] == ComboMove.Squat && _motion.IsSquatting)
                            || (e.Moves[e.MovesDone] == ComboMove.Hand && _motion.IsHandRaised))
                        {
                            if (StepCombo(e)) continue;
                        }
                        break;
                }
                if (!e.Resolved && levelTime > e.WindowEnd) Resolve(e, false);
            }

            if (_next >= _timeline.Count && _active.Count == 0 && levelTime >= _level.duration)
            {
                IsFinished = true;
                Finished?.Invoke();
            }
        }

        /// <summary>Feed a motion event. levelTime is the level clock when it arrived.</summary>
        public void OnMotion(MotionType type, double levelTime)
        {
            if (IsFinished) return;
            switch (type)
            {
                case MotionType.JumpStart:
                    foreach (ActiveEvent e in _active)
                    {
                        if (e.Type == LevelEventType.BeatGroup) JudgeBeat(e, levelTime);
                        else if (e.Type == LevelEventType.Sandstorm) BreakStill(e, levelTime);
                    }
                    foreach (ActiveEvent e in _active)
                    {
                        if (e.Type == LevelEventType.Meteor && InWindow(e, levelTime))
                        {
                            Resolve(e, true);
                            break;
                        }
                    }
                    break;

                case MotionType.JumpLand:
                    int jumpPoints = _score.OnJump(); // must run even when nobody listens
                    JumpCounted?.Invoke(jumpPoints);
                    for (int i = _active.Count - 1; i >= 0; i--)
                    {
                        ActiveEvent e = _active[i];
                        if (e.Type == LevelEventType.BlackHoleMonster && InWindow(e, levelTime))
                        {
                            e.Progress++;
                            MonsterProgress?.Invoke(e);
                            if (e.Progress >= e.Target) Resolve(e, true);
                        }
                        else if (e.Type == LevelEventType.Sandstorm) BreakStill(e, levelTime);
                        else if (e.Type == LevelEventType.Combo && InWindow(e, levelTime) && e.Moves[e.MovesDone] == ComboMove.Jump)
                            StepCombo(e);
                    }
                    break;

                case MotionType.SquatHold:
                    ResolveFirst(LevelEventType.Satellite, levelTime);
                    break;

                case MotionType.HandRaise:
                    ResolveFirst(LevelEventType.Alien, levelTime);
                    break;
            }
        }

        void Spawn(LevelEventDef def, int index)
        {
            var e = new ActiveEvent { Index = index, Type = def.type, StartTime = def.time };
            _seen.TryGetValue(def.type, out int before);
            e.Ordinal = before;
            _seen[def.type] = before + 1;
            switch (def.type)
            {
                case LevelEventType.Sandstorm:
                    e.WindowStart = def.time + _rules.stillLead;
                    e.WindowEnd = e.WindowStart + _rules.stillWindow;
                    e.HoldNeeded = _rules.stillSeconds;
                    e.StillSince = e.WindowStart;
                    break;
                case LevelEventType.RingDive:
                    e.WindowStart = def.time + _rules.ringLead;
                    e.WindowEnd = e.WindowStart + _rules.ringWindow;
                    e.HoldNeeded = _rules.ringSeconds;
                    break;
                case LevelEventType.Combo:
                    e.WindowStart = def.time;
                    e.WindowEnd = def.time + _rules.comboWindow;
                    e.Moves = LevelDefinition.MovesOf(def.amount);
                    break;
                case LevelEventType.Meteor:
                    e.WindowStart = def.time + _rules.meteorWindowStart;
                    e.WindowEnd = def.time + _rules.meteorWindowEnd;
                    break;
                case LevelEventType.Satellite:
                    e.WindowStart = def.time + _rules.satelliteLead;
                    e.WindowEnd = e.WindowStart + _rules.satelliteWindow;
                    break;
                case LevelEventType.Alien:
                    e.WindowStart = def.time;
                    e.WindowEnd = def.time + _rules.alienWindow;
                    break;
                case LevelEventType.BeatGroup:
                {
                    // Snap to the music's beat grid, which starts at level time 0.
                    double interval = _level.BeatInterval;
                    double start = Math.Round(def.time / interval) * interval;
                    e.StartTime = start;
                    e.BeatInterval = interval * Math.Max(1, _rules.beatEvery);
                    e.FirstBeatTime = start + _rules.beatLeadIn * interval;
                    e.BeatHit = new bool[Math.Max(1, _rules.beatGroupBeats)];
                    e.WindowStart = e.FirstBeatTime - BeatTolerance(e);
                    e.WindowEnd = e.FirstBeatTime + (e.BeatHit.Length - 1) * e.BeatInterval + BeatTolerance(e);
                    break;
                }
                case LevelEventType.BlackHoleMonster:
                    e.WindowStart = def.time;
                    e.WindowEnd = def.time + _rules.monsterSeconds;
                    e.Target = def.amount > 0 ? def.amount : _rules.monsterTarget;
                    break;
            }
            _active.Add(e);
            EventStarted?.Invoke(e);
        }

        // How far from its moment a take-off still counts. Never as much as half the gap between
        // two of them, so that each take-off can only belong to one.
        double BeatTolerance(ActiveEvent e)
        {
            return Math.Min(_rules.beatTolerance, 0.45 * e.BeatInterval);
        }

        void JudgeBeat(ActiveEvent e, double levelTime)
        {
            double t = levelTime - _rules.beatLatencyOffset;
            int i = (int)Math.Round((t - e.FirstBeatTime) / e.BeatInterval);
            if (i < 0 || i >= e.BeatHit.Length || e.BeatHit[i]) return;
            double beatTime = e.FirstBeatTime + i * e.BeatInterval;
            if (Math.Abs(t - beatTime) > BeatTolerance(e)) return;
            e.BeatHit[i] = true;
            e.BeatsHit++;
            _score.OnBeatHit();
            BeatHit?.Invoke(e, i);
        }

        // Moving in a dust storm: the count of standing still starts again from now.
        void BreakStill(ActiveEvent e, double levelTime)
        {
            if (e.Resolved || levelTime < e.WindowStart || levelTime > e.WindowEnd) return;
            bool had = levelTime - e.StillSince > 0.3;
            e.StillSince = levelTime;
            e.Held = 0;
            if (had) StillBroken?.Invoke(e);
        }

        // One move of a combo done. True when that was the last and the event is over.
        bool StepCombo(ActiveEvent e)
        {
            e.MovesDone++;
            ComboStep?.Invoke(e);
            if (e.MovesDone < e.Moves.Length) return false;
            Resolve(e, true);
            return true;
        }

        void ResolveFirst(LevelEventType type, double levelTime)
        {
            foreach (ActiveEvent e in _active)
            {
                if (e.Type == type && InWindow(e, levelTime))
                {
                    Resolve(e, true);
                    return;
                }
            }
        }

        static bool InWindow(ActiveEvent e, double t)
        {
            return !e.Resolved && t >= e.WindowStart && t <= e.WindowEnd;
        }

        void Resolve(ActiveEvent e, bool success)
        {
            if (e.Resolved) return;
            e.Resolved = true;
            e.Success = success;
            if (success) e.PointsGained = _score.OnEventSuccess(BaseScore(e.Type));
            else _score.OnEventFail();
            _active.Remove(e);
            LastResolveTime = _time;
            EventResolved?.Invoke(e);
        }

        /// <summary>End the level now, without waiting for its clock to run out.</summary>
        public void Finish()
        {
            if (IsFinished) return;
            IsFinished = true;
            Finished?.Invoke();
        }

        int BaseScore(LevelEventType type)
        {
            switch (type)
            {
                case LevelEventType.Meteor: return _rules.scoreMeteor;
                case LevelEventType.Satellite: return _rules.scoreSatellite;
                case LevelEventType.Alien: return _rules.scoreAlien;
                case LevelEventType.BlackHoleMonster: return _rules.scoreMonster;
                case LevelEventType.Sandstorm: return _rules.scoreSandstorm;
                case LevelEventType.RingDive: return _rules.scoreRingDive;
                case LevelEventType.Combo: return _rules.scoreCombo;
                default: return 0; // a beat group scores per beat
            }
        }
    }
}
