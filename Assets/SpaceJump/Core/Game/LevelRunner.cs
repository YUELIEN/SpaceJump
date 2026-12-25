using System;
using System.Collections.Generic;
using SpaceJump.Motion;

namespace SpaceJump.Game
{
    /// <summary>One event while it is on stage.</summary>
    public sealed class ActiveEvent
    {
        public int Index;
        public LevelEventType Type;
        /// <summary>How many events of the same type came before this one in the level.</summary>
        public int Ordinal;
        /// <summary>The place whose monster or friend this is: the level's own, or the wave's on the endless trip.</summary>
        public string Theme;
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
        /// <summary>How many of them there is time for: all of BeatHit, or fewer for a slow skipper.</summary>
        public int Beats;
        /// <summary>The level time the group is over by, whatever the speed.</summary>
        public double BeatDeadline;

        // Jumps counted and jumps needed. The monster: in all. The alien friend and the ring:
        // in the run going on now. The sprint: in its few seconds.
        public int Progress;
        public int Target;
        /// <summary>The level time of the latest jump counted for this event.</summary>
        public double LastJump = double.NegativeInfinity;
        /// <summary>The satellite: a jump this soon after it arrives is forgiven.</summary>
        public double Grace;
        /// <summary>The beat group: the part of them to hit for the group to count.</summary>
        public double Pass;
        /// <summary>What the coach knew and expected as it came.</summary>
        public EventRecord Record;

        // Dust storm: how long it has been stood still for, and how long it takes.
        public double Held;
        public double HoldNeeded;
        /// <summary>Dust storm: the level time the standing still began again.</summary>
        public double StillSince;
    }

    /// <summary>
    /// Runs a level timeline. Pure logic: call Tick with the level time, pass in motion events,
    /// and listen to the events to draw things.
    ///
    /// Everything is done with a skipping rope, which only says "a jump": jump at the right
    /// moment, jump in a run, jump a number of times, or do not jump.
    /// </summary>
    public sealed class LevelRunner
    {
        readonly LevelDefinition _level;
        readonly GameRules _rules;
        readonly ScoreKeeper _score;
        readonly List<LevelEventDef> _timeline;
        readonly List<ActiveEvent> _active = new List<ActiveEvent>();
        readonly Dictionary<LevelEventType, int> _seen = new Dictionary<LevelEventType, int>();
        int _next;
        double _time;
        bool _started;

        // The endless trip
        readonly Random _random;
        readonly List<EndlessWave> _waves = new List<EndlessWave>();
        int _wavesBegun;

        public event Action<ActiveEvent> EventStarted;
        public event Action<ActiveEvent> EventResolved;
        /// <summary>A beat was hit: the event and the beat index.</summary>
        public event Action<ActiveEvent, int> BeatHit;
        public event Action<ActiveEvent> MonsterProgress;
        /// <summary>A jump was counted in a run (alien friend, ring) or in a sprint.</summary>
        public event Action<ActiveEvent> RunStep;
        /// <summary>A run was broken: its count starts again.</summary>
        public event Action<ActiveEvent> RunBroken;
        /// <summary>The player moved in a dust storm: the standing still starts again.</summary>
        public event Action<ActiveEvent> StillBroken;
        /// <summary>A counted jump and the points it gave.</summary>
        public event Action<int> JumpCounted;
        public event Action Finished;
        /// <summary>The endless trip: a wave begins (1 for the first).</summary>
        public event Action<int> WaveStarted;
        /// <summary>The endless trip: a cell of the battery was lost (true) or given back.</summary>
        public event Action<bool> LivesChanged;

        public IReadOnlyList<ActiveEvent> Active => _active;
        public double Time => _time;
        public double Duration => _level.duration;
        public double BeatInterval => _level.BeatInterval;
        public bool IsFinished { get; private set; }
        /// <summary>True once every event on the timeline has come and gone (never, for a level with none).</summary>
        public bool AllEventsDone => _timeline.Count > 0 && _next >= _timeline.Count && _active.Count == 0 && (!Endless || IsOver);

        public bool Endless => _level.endless;
        /// <summary>The endless trip: cells of the battery left. A missed event costs one.</summary>
        public int Lives { get; private set; }
        public int LivesMax => _rules.endlessLives;
        /// <summary>The endless trip: the battery is flat, and nothing more comes.</summary>
        public bool IsOver { get; private set; }
        /// <summary>The endless trip: the wave being played, 1 for the first; 0 before it.</summary>
        public int Wave => _wavesBegun;
        /// <summary>The endless trip: waves played through to their breather.</summary>
        public int WavesCleared { get; private set; }
        /// <summary>The level time at which the latest event was resolved.</summary>
        public double LastResolveTime { get; private set; }
        public ScoreKeeper Score => _score;

        // Level times of the last few take-offs, for the speed being skipped at.
        readonly List<double> _takeOffs = new List<double>();
        readonly List<double> _gaps = new List<double>();
        double _usualGap;

        // For looking at the run afterwards: every take-off, and every event with what was expected of it.
        readonly Coach _coach;
        readonly List<double> _allTakeOffs = new List<double>();
        readonly List<EventRecord> _records = new List<EventRecord>();
        readonly List<double[]> _quiet = new List<double[]>();
        readonly List<double[]> _push = new List<double[]>();
        public IReadOnlyList<EventRecord> Records => _records;

        /// <summary>The run in numbers, so far.</summary>
        public SessionStats Measure()
        {
            var quiet = new List<double[]>(_quiet);
            foreach (float rest in _level.rests) quiet.Add(new double[] { rest, rest + _level.restSeconds });
            SessionStats stats = Analysis.Measure(_allTakeOffs, quiet, _push, _records, _rules.runGap);
            stats.level = _level.levelId;
            stats.jumps = _score.JumpCount;
            stats.score = _score.Score;
            return stats;
        }

        /// <summary>coach: sets each event as easy or as hard as suits the child, and learns from how it went. Without one, everything is as the rules say.</summary>
        public LevelRunner(LevelDefinition level, GameRules rules, ScoreKeeper score, int seed = 0, Coach coach = null)
        {
            _coach = coach;
            _level = level ?? throw new ArgumentNullException(nameof(level));
            _rules = rules ?? throw new ArgumentNullException(nameof(rules));
            _score = score ?? throw new ArgumentNullException(nameof(score));
            _timeline = new List<LevelEventDef>(level.events);
            _timeline.Sort((a, b) => a.time.CompareTo(b.time));
            _score.EventsTotal = _timeline.Count;
            _random = new Random(seed);
            if (level.endless)
            {
                Lives = rules.endlessLives;
                level.rests.Clear();
            }
        }

        // The endless trip: keep the timeline a little ahead of the clock, and follow the waves.
        void TickWaves(double levelTime)
        {
            if (IsOver) return;
            while (_waves.Count == 0 || _waves[_waves.Count - 1].End <= levelTime + 3.0)
            {
                float start = _waves.Count == 0 ? EndlessWaves.FirstStart : _waves[_waves.Count - 1].End;
                EndlessWave wave = EndlessWaves.Build(_waves.Count, start, _level.bpm, _rules, _random);
                _waves.Add(wave);
                _timeline.AddRange(wave.Events);
                _level.rests.Add(wave.RestAt);
            }
            while (WavesCleared < _waves.Count && _waves[WavesCleared].RestAt <= levelTime)
            {
                WavesCleared++;
                if (Lives < LivesMax)
                {
                    Lives++;
                    LivesChanged?.Invoke(false);
                }
            }
            while (_wavesBegun < _waves.Count && _waves[_wavesBegun].Start <= levelTime)
            {
                _wavesBegun++;
                WaveStarted?.Invoke(_wavesBegun);
            }
        }

        // The endless trip: a miss costs a cell, and the last cell ends the trip. What had not
        // come yet never does.
        void LoseLife()
        {
            if (IsOver) return;
            Lives--;
            LivesChanged?.Invoke(true);
            if (Lives > 0) return;
            IsOver = true;
            _timeline.RemoveRange(_next, _timeline.Count - _next);
            _level.rests.RemoveAll(r => r > _time);
        }

        /// <summary>Advance to the given level time (seconds since the countdown ended).</summary>
        public void Tick(double levelTime)
        {
            if (IsFinished) return;
            double dt = _started ? Math.Max(0.0, levelTime - _time) : 0.0;
            _started = true;
            _time = levelTime;
            _score.Tick((float)dt);
            if (Endless) TickWaves(levelTime);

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
                        // Nobody jumped while it went over: it has passed.
                        if (levelTime > e.WindowEnd) { Resolve(e, true); continue; }
                        break;
                    case LevelEventType.Alien:
                    case LevelEventType.RingDive:
                        if (levelTime < e.WindowStart || levelTime > e.WindowEnd) break;
                        // Too long since the last jump: the run is broken and starts again.
                        if (e.Progress > 0 && levelTime - e.LastJump > _rules.runGap)
                        {
                            e.Progress = 0;
                            RunBroken?.Invoke(e);
                        }
                        break;
                    case LevelEventType.BeatGroup:
                        if (levelTime > e.WindowEnd)
                        {
                            int need = (int)Math.Ceiling(e.Beats * e.Pass - 1e-6);
                            Resolve(e, e.BeatsHit >= need);
                            continue;
                        }
                        break;
                    case LevelEventType.Sandstorm:
                        if (levelTime < e.WindowStart || levelTime > e.WindowEnd) break;
                        e.Held = Math.Min(e.HoldNeeded, levelTime - e.StillSince);
                        if (e.Held >= e.HoldNeeded) { Resolve(e, true); continue; }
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
                    NoteUsualSpeed(levelTime);
                    _takeOffs.Add(levelTime);
                    _allTakeOffs.Add(levelTime);
                    if (_takeOffs.Count > 8) _takeOffs.RemoveAt(0);
                    for (int i = _active.Count - 1; i >= 0; i--)
                    {
                        ActiveEvent e = _active[i];
                        if (e.Type == LevelEventType.BeatGroup) JudgeBeat(e, levelTime);
                        else if (e.Type == LevelEventType.Sandstorm) BreakStill(e, levelTime);
                        // A jump under the satellite: it hits.
                        else if (e.Type == LevelEventType.Satellite && !e.Resolved
                            && levelTime >= e.WindowStart + e.Grace && levelTime <= e.WindowEnd) Resolve(e, false);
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
                        else if ((e.Type == LevelEventType.Alien || e.Type == LevelEventType.RingDive) && InWindow(e, levelTime))
                        {
                            e.Progress++;
                            e.LastJump = levelTime;
                            RunStep?.Invoke(e);
                            if (e.Progress >= e.Target) Resolve(e, true);
                        }
                        else if (e.Type == LevelEventType.Sprint && InWindow(e, levelTime))
                        {
                            e.Progress++;
                            e.LastJump = levelTime;
                            RunStep?.Invoke(e);
                            if (e.Progress >= e.Target) Resolve(e, true);
                        }
                    }
                    break;
            }
        }

        void Spawn(LevelEventDef def, int index)
        {
            var e = new ActiveEvent { Index = index, Type = def.type, StartTime = def.time, Theme = string.IsNullOrEmpty(def.theme) ? _level.levelId : def.theme };
            if (Endless) _score.EventsTotal = index + 1;   // of those that have come
            _seen.TryGetValue(def.type, out int before);
            e.Ordinal = before;
            _seen[def.type] = before + 1;
            // On the endless trip a place's monsters come in turn each time its wave comes round.
            if (Endless && def.type == LevelEventType.BlackHoleMonster) e.Ordinal = Math.Max(0, _wavesBegun - 1) / EndlessWaves.Themes.Length;

            // What is known as it comes, what the coach expects, and how easy it sets it:
            // ease runs from -1 (harder) through 0 (as the rules say) to 1 (easier).
            Skill skill = Coach.SkillOf(def.type);
            float[] inputs = Coach.Inputs((float)(def.time / Math.Max(1.0, Endless ? 150.0 : _level.duration)), Unevenness(), Tempo(_time).HasValue);
            double ease = _coach != null ? _coach.Choose(skill, inputs) : 0.0;
            e.Record = new EventRecord
            {
                Type = def.type, Skill = skill, Time = def.time, Inputs = inputs, Ease = (float)ease,
                Expected = _coach != null ? _coach.Predict(skill, inputs) : 0f,
            };
            _records.Add(e.Record);

            switch (def.type)
            {
                case LevelEventType.Sandstorm:
                    e.WindowStart = def.time + _rules.stillLead;
                    e.WindowEnd = e.WindowStart + _rules.stillWindow;
                    e.HoldNeeded = _rules.stillSeconds - ease;
                    e.StillSince = e.WindowStart;
                    _quiet.Add(new[] { e.StartTime, e.WindowEnd });
                    break;
                case LevelEventType.RingDive:
                    e.WindowStart = def.time + _rules.ringLead;
                    e.WindowEnd = e.WindowStart + _rules.ringWindow;
                    e.Target = Math.Max(1, _rules.ringJumps - (int)Math.Round(3 * ease));
                    break;
                case LevelEventType.Sprint:
                    e.WindowStart = def.time + _rules.sprintLead;
                    e.WindowEnd = e.WindowStart + _rules.sprintSeconds;
                    // About what the usual speed gives in the time: a little faster than usual does it.
                    double usual = _usualGap > 0 ? _usualGap : _rules.usualGap;
                    e.Target = Math.Max(_rules.sprintJumpsMin, Math.Min(_rules.sprintJumpsMax,
                        (int)Math.Round(_rules.sprintSeconds / usual * (_rules.sprintPush - 0.15 * ease))));
                    _push.Add(new[] { e.StartTime, e.WindowEnd });
                    break;
                case LevelEventType.Meteor:
                    e.WindowStart = def.time + _rules.meteorWindowStart;
                    e.WindowEnd = def.time + _rules.meteorWindowEnd;
                    break;
                case LevelEventType.Satellite:
                    // Easier: more warning, and more of the swing already begun is forgiven.
                    e.WindowStart = def.time + _rules.satelliteLead + 0.5 * ease;
                    e.WindowEnd = e.WindowStart + _rules.satelliteWindow;
                    e.Grace = Math.Max(0.15, _rules.stopGrace + 0.25 * ease);
                    _quiet.Add(new[] { e.StartTime, e.WindowEnd });
                    break;
                case LevelEventType.Alien:
                    e.WindowStart = def.time;
                    e.WindowEnd = def.time + _rules.alienWindow;
                    e.Target = Math.Max(1, _rules.alienJumps - (int)Math.Round(2 * ease));
                    break;
                case LevelEventType.BeatGroup:
                {
                    // To the music, whose beats start at level time 0, until the skipper's own
                    // speed is known: the time the group has is what it takes to the music.
                    double music = _level.BeatInterval;
                    double start = Math.Round(def.time / music) * music;
                    double every = music * Math.Max(1, _rules.beatEvery);
                    e.StartTime = start;
                    e.BeatHit = new bool[Math.Max(1, _rules.beatGroupBeats)];
                    e.Pass = _rules.beatGroupPass - 0.15 * ease;
                    e.BeatInterval = every;
                    e.FirstBeatTime = start + _rules.beatLeadIn * music;
                    e.BeatDeadline = e.FirstBeatTime + (e.BeatHit.Length - 1 + _rules.beatSlack) * every;
                    // Already skipping: they come at that speed, in step with the jumps being made.
                    double? tempo = Tempo(_time);
                    if (tempo.HasValue)
                    {
                        double last = _takeOffs[_takeOffs.Count - 1] - _rules.beatLatencyOffset;
                        e.BeatInterval = tempo.Value;
                        e.FirstBeatTime = last + Math.Max(1.0, Math.Round((e.FirstBeatTime - last) / tempo.Value)) * tempo.Value;
                    }
                    FitBeats(e);
                    break;
                }
                case LevelEventType.BlackHoleMonster:
                    e.WindowStart = def.time;
                    e.WindowEnd = def.time + _rules.monsterSeconds;
                    e.Target = def.amount > 0 ? def.amount : _rules.monsterTarget;
                    if (ease != 0)
                    {
                        // Never more than the child's usual speed gives in the time, less a little.
                        int most = (int)(_rules.monsterSeconds / (_usualGap > 0 ? _usualGap : _rules.usualGap) * 0.9);
                        e.Target = Math.Max(10, Math.Min(Math.Max(e.Target, most), (int)Math.Round(e.Target * (1 - 0.2 * ease))));
                    }
                    _push.Add(new[] { e.StartTime, e.WindowEnd });
                    break;
            }
            _active.Add(e);
            EventStarted?.Invoke(e);
        }

        // How far from its moment a take-off still counts. Never as much as half the gap between
        // two of them, so that each take-off can only belong to one.
        double BeatTolerance(ActiveEvent e)
        {
            return Math.Min(_rules.beatTolerance, _rules.beatTolerancePart * e.BeatInterval);
        }

        // The speed usually skipped at, over the whole run: a slow average of the gaps between
        // take-offs. Not while being asked to go flat out, which is not usual.
        void NoteUsualSpeed(double levelTime)
        {
            if (_takeOffs.Count == 0) return;
            double gap = levelTime - _takeOffs[_takeOffs.Count - 1];
            if (gap < _rules.beatFastest * 0.8 || gap > _rules.beatSlowest * 1.25) return;
            foreach (ActiveEvent e in _active)
                if (e.Type == LevelEventType.Sprint || e.Type == LevelEventType.BlackHoleMonster) return;
            _usualGap = _usualGap > 0 ? _usualGap + (gap - _usualGap) * 0.1 : gap;
        }

        // How unevenly the last few jumps came, 0 (like a clock) to 1: the spread of the gaps
        // between them against their mean. 0.5 when there are too few to say.
        float Unevenness()
        {
            int n = 0;
            double sum = 0, squares = 0;
            for (int i = 1; i < _takeOffs.Count; i++)
            {
                double gap = _takeOffs[i] - _takeOffs[i - 1];
                if (gap > _rules.runGap) continue;
                n++;
                sum += gap;
                squares += gap * gap;
            }
            if (n < 3) return 0.5f;
            double mean = sum / n;
            double spread = Math.Sqrt(Math.Max(0.0, squares / n - mean * mean)) / mean;
            return (float)Math.Min(1.0, spread / 0.3);
        }

        // The speed being skipped at: the middle one of the last few gaps between take-offs, if
        // they were just now and one after another. Nothing when nobody is skipping.
        double? Tempo(double now)
        {
            _gaps.Clear();
            for (int i = _takeOffs.Count - 1; i > 0 && _gaps.Count < 4; i--)
            {
                if (now - _takeOffs[i] > 2.5) break;
                double gap = _takeOffs[i] - _takeOffs[i - 1];
                if (gap > _rules.beatSlowest * 1.25) break;    // a stop: what came before it was another run
                if (gap >= _rules.beatFastest * 0.8) _gaps.Add(gap);
            }
            if (_gaps.Count < 2) return null;
            _gaps.Sort();
            int mid = _gaps.Count / 2;
            double middle = _gaps.Count % 2 == 1 ? _gaps[mid] : 0.5 * (_gaps[mid - 1] + _gaps[mid]);
            return Math.Min(_rules.beatSlowest, Math.Max(_rules.beatFastest, middle));
        }

        // How many of a group there is time for, and when the last of them is over.
        void FitBeats(ActiveEvent e)
        {
            int fit = (int)Math.Floor((e.BeatDeadline - e.FirstBeatTime) / e.BeatInterval + 1e-6) + 1;
            int least = 1;
            for (int i = e.BeatHit.Length - 1; i >= 0; i--)
                if (e.BeatHit[i]) { least = i + 1; break; }
            e.Beats = Math.Max(least, Math.Min(e.BeatHit.Length, fit));
            e.WindowStart = e.FirstBeatTime - BeatTolerance(e);
            e.WindowEnd = e.FirstBeatTime + (e.Beats - 1) * e.BeatInterval + BeatTolerance(e);
        }

        // Put one of a group at a time, and the rest so far apart from it.
        void Regrid(ActiveEvent e, int beat, double beatTime, double interval)
        {
            e.BeatInterval = interval;
            e.FirstBeatTime = beatTime - beat * interval;
            FitBeats(e);
        }

        // A take-off during a group. The ones still to come follow the skipper: each jump in
        // step pulls them a little toward itself, so a speed that is not quite theirs never
        // drifts away; a jump out of step misses, and they fall in with it from there.
        void JudgeBeat(ActiveEvent e, double levelTime)
        {
            double t = levelTime - _rules.beatLatencyOffset;
            double? tempo = Tempo(levelTime);
            int i = (int)Math.Round((t - e.FirstBeatTime) / e.BeatInterval);
            if (i < 0)
            {
                // Before the first: it comes at the speed being skipped, as many jumps away as it was.
                double lead = tempo ?? e.BeatInterval;
                Regrid(e, 0, t + Math.Max(1.0, Math.Round((e.FirstBeatTime - t) / lead)) * lead, lead);
                return;
            }
            if (i >= e.Beats) return;
            double beatTime = e.FirstBeatTime + i * e.BeatInterval;
            double error = t - beatTime;
            double interval = tempo.HasValue ? e.BeatInterval + (tempo.Value - e.BeatInterval) * _rules.beatFollow : e.BeatInterval;
            if (e.BeatHit[i])
            {
                // One more jump for one already hit: skipping faster than they come.
                Regrid(e, i, beatTime, interval);
                return;
            }
            if (Math.Abs(error) > BeatTolerance(e))
            {
                // Out of step. Late: this one is lost, and the next is a jump from now. Early: it
                // is this one that is a jump from now.
                Regrid(e, i, error > 0 ? t : t + interval, interval);
                return;
            }
            e.BeatHit[i] = true;
            e.BeatsHit++;
            _score.OnBeatHit();
            Regrid(e, i, beatTime + error * _rules.beatFollow, interval);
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

        static bool InWindow(ActiveEvent e, double t)
        {
            return !e.Resolved && t >= e.WindowStart && t <= e.WindowEnd;
        }

        void Resolve(ActiveEvent e, bool success)
        {
            if (e.Resolved) return;
            e.Resolved = true;
            e.Success = success;
            e.Record.Success = success;
            _coach?.Learn(e.Record.Skill, e.Record.Inputs, success);
            if (success) e.PointsGained = _score.OnEventSuccess(BaseScore(e.Type));
            else _score.OnEventFail();
            _active.Remove(e);
            LastResolveTime = _time;
            if (!success && Endless) LoseLife();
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
                case LevelEventType.Sprint: return _rules.scoreSprint;
                default: return 0; // a beat group scores per beat
            }
        }
    }
}
