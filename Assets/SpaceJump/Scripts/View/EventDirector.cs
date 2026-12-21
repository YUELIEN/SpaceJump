using System.Collections.Generic;
using SpaceJump.Audio;
using SpaceJump.Data;
using SpaceJump.Game;
using UnityEngine;

namespace SpaceJump.View
{
    /// <summary>
    /// Draws the level's events around the mecha. Everything is positioned from the level clock,
    /// so pausing the clock freezes it all, and nothing here decides success: it only shows what
    /// LevelRunner decided.
    /// </summary>
    public sealed class EventDirector : MonoBehaviour
    {
        GameFlow _flow;
        AstronautView _astronaut;
        MechaView _mecha;
        Transform _stage;
        LevelRunner _runner;

        readonly Dictionary<ActiveEvent, EventActor> _actors = new Dictionary<ActiveEvent, EventActor>();
        readonly List<EventActor> _leaving = new List<EventActor>();
        readonly List<LineRenderer> _beatRings = new List<LineRenderer>();
        ActiveEvent _beatGroup;
        readonly AlienActor.Fleet _fleet = new AlienActor.Fleet();
        int _meteors;
        // Which side each lone meteor comes from, in turn: never the same side more than twice running.
        static readonly float[] MeteorSides = { 1f, -1f, -1f, 1f, -1f, 1f, 1f, -1f };

        public static EventDirector Create(Transform stage, GameFlow flow, AstronautView astronaut, MechaView mecha)
        {
            var go = new GameObject("Events");
            go.transform.SetParent(stage, false);
            var d = go.AddComponent<EventDirector>();
            d._stage = stage;
            d._flow = flow;
            d._astronaut = astronaut;
            d._mecha = mecha;
            flow.RunCreated += d.OnRunCreated;
            for (int i = 0; i < 4; i++)
            {
                // The beat rings close on the pilot's feet, on the motion pad inside the cockpit.
                LineRenderer ring = Build.Ring("BeatRing" + i, mecha.Cockpit, "GlowFx", 1f, 0.04f);
                ring.transform.localPosition = new Vector3(0f, 0.03f, 0f);
                ring.gameObject.SetActive(false);
                d._beatRings.Add(ring);
            }
            return d;
        }

        void OnDestroy()
        {
            if (_flow != null) _flow.RunCreated -= OnRunCreated;
        }

        void OnRunCreated()
        {
            _runner = _flow.Runner;
            _runner.EventStarted += OnEventStarted;
            _runner.EventResolved += OnEventResolved;
            _runner.BeatHit += OnBeatHit;
            _runner.MonsterProgress += OnMonsterProgress;
            _runner.ComboStep += OnComboStep;
            _runner.StillBroken += OnStillBroken;
            _runner.RunStep += OnRunStep;
            _runner.RunBroken += OnRunBroken;
            _runner.JumpCounted += OnJumpCounted;
            _flow.Score.BoostStarted += OnBoostStarted;
        }

        void OnEventStarted(ActiveEvent e)
        {
            EventActor actor = null;
            switch (e.Type)
            {
                case LevelEventType.Meteor: actor = MeteorActor.Create(_stage, e, _mecha, MeteorSides[_meteors++ % MeteorSides.Length]); break;
                case LevelEventType.Satellite: actor = SatelliteActor.Create(_stage, e); break;
                // Each place has its own friends and its own monster.
                case LevelEventType.Alien: actor = AlienActor.Create(_stage, e, _mecha, Rewards.AlienOf(e.Theme, e.Ordinal)); break;
                case LevelEventType.BlackHoleMonster: actor = MonsterActor.Create(_stage, e, Rewards.MonsterOf(e.Theme, e.Ordinal)); break;
                case LevelEventType.Sandstorm: actor = SandstormActor.Create(_stage, e); break;
                case LevelEventType.RingDive: actor = RingDiveActor.Create(_stage, e); break;
                case LevelEventType.Combo: actor = ComboActor.Create(_stage, e); break;
                case LevelEventType.BeatGroup:
                    _beatGroup = e;
                    _flow.Audio.SetDrums(true);
                    actor = MeteorShowerActor.Create(_stage, e, _mecha);
                    break;
            }
            if (actor != null) _actors[e] = actor;
        }

        void OnEventResolved(ActiveEvent e)
        {
            if (e.Type == LevelEventType.BeatGroup)
            {
                _beatGroup = null;
                _flow.Audio.SetDrums(false);
                foreach (LineRenderer ring in _beatRings) ring.gameObject.SetActive(false);
            }

            _actors.TryGetValue(e, out EventActor actor);
            if (e.Success)
            {
                _flow.Audio.Play(Sfx.Success);
                _astronaut.Cheer();
                Build.Burst(_astronaut.HeadPosition + Vector3.up * 0.5f, Palette.Glow, 22);
                // The machine finishes the move the pilot started, so the near miss can be seen.
                if (actor is MeteorActor meteor) _mecha.Punch(meteor.Side);
                else _mecha.Cheer();
                // A rescued friend joins the ring of saucers round the mecha.
                if (actor is AlienActor alien) alien.Join(_fleet);
            }
            else
            {
                _flow.Audio.Play(Sfx.Fail);
                if (e.Type == LevelEventType.Meteor || e.Type == LevelEventType.Satellite
                    || e.Type == LevelEventType.Sandstorm || e.Type == LevelEventType.RingDive)
                {
                    _astronaut.Bump();
                    _mecha.Bump();
                }
            }

            if (actor != null)
            {
                _actors.Remove(e);
                actor.Resolve(e.Success, _flow.LevelTime);
                _leaving.Add(actor);
            }
        }

        void OnBeatHit(ActiveEvent e, int beat)
        {
            _flow.Audio.Play(Sfx.BeatHit, 0.8f);
            Build.Burst(_mecha.Cockpit.position + Vector3.up * 0.15f, Palette.Glow, 10, 1.8f, 0.09f);
            // On the beat: the fist on that beat's side goes out and its meteor is smashed.
            _mecha.Punch(MeteorShowerActor.SideOf(beat));
            if (_actors.TryGetValue(e, out EventActor actor) && actor is MeteorShowerActor shower) shower.Hit(beat, _flow.LevelTime);
        }

        void OnMonsterProgress(ActiveEvent e)
        {
            if (_actors.TryGetValue(e, out EventActor actor)) Build.Burst(actor.transform.position, Palette.Copper, 6, 1.5f, 0.08f);
        }

        void OnComboStep(ActiveEvent e)
        {
            _flow.Audio.Play(Sfx.BeatHit);
            if (_actors.TryGetValue(e, out EventActor actor) && actor is ComboActor combo) combo.Step();
        }

        void OnStillBroken(ActiveEvent e)
        {
            _flow.Audio.Play(Sfx.Tick);
            if (_actors.TryGetValue(e, out EventActor actor) && actor is SandstormActor storm) storm.Broken();
        }

        // A jump counted in a run: a spark where the run is being made.
        void OnRunStep(ActiveEvent e)
        {
            if (!_actors.TryGetValue(e, out EventActor actor)) return;
            if (actor is RingDiveActor) Build.Burst(_mecha.Feet, Palette.LemonDark, 8, 2.4f, 0.1f);
            else if (actor is AlienActor) Build.Burst(actor.transform.position, Palette.Glow, 6, 1.6f, 0.08f);
        }

        void OnRunBroken(ActiveEvent e)
        {
            _flow.Audio.Play(Sfx.Tick);
            if (!_actors.TryGetValue(e, out EventActor actor)) return;
            if (actor is RingDiveActor ring) ring.Broken(_mecha.Feet);
            else if (actor is ComboActor combo) combo.Broken();
        }

        void OnJumpCounted(int points)
        {
            _flow.Audio.Play(Sfx.Land, 0.7f);
        }

        void OnBoostStarted()
        {
            _flow.Audio.Play(Sfx.Boost);
            Build.Burst(_mecha.Feet + Vector3.up * 1.2f, Palette.Copper, 60, 6f, 0.2f);
        }

        void Update()
        {
            if (_runner == null) return;
            double now = _flow.LevelTime;
            _fleet.Angle += AlienActor.OrbitSpeed * Time.deltaTime;
            // In the landing the saucers leave the ring and set down beside the mecha.
            float settle = _flow.State == FlowState.Landing ? (_flow.LandingTime - 4.6f) / 2.4f : _flow.State == FlowState.Result ? 1f : 0f;
            settle = Mathf.Clamp01(settle);
            _fleet.Landing = settle * settle * (3f - 2f * settle);
            // A satellite about to go over: the machine keeps its head down until it has gone.
            bool under = false;
            foreach (ActiveEvent e in _actors.Keys)
                if (e.Type == LevelEventType.Satellite && now >= e.WindowStart - 0.35) under = true;
            _mecha.Ducking = under && _flow.State == FlowState.Playing;
            foreach (EventActor actor in _actors.Values) actor.Tick(now);
            for (int i = _leaving.Count - 1; i >= 0; i--)
            {
                if (_leaving[i] == null) { _leaving.RemoveAt(i); continue; }
                _leaving[i].Tick(now);
                if (_leaving[i].IsGone(now))
                {
                    Destroy(_leaving[i].gameObject);
                    _leaving.RemoveAt(i);
                }
            }
            UpdateBeatRings(now);
            UpdateRest(now);
        }

        float _nextStar;
        int _stars;

        // In the breather there is nothing to do: coloured shooting stars go by to be watched.
        void UpdateRest(double now)
        {
            if (_flow.State != FlowState.Playing || !_flow.Level.IsResting(now)) return;
            _nextStar -= Time.deltaTime;
            if (_nextStar > 0f) return;
            _nextStar = Random.Range(0.3f, 0.6f);
            Color[] colours = { Palette.LemonDark, Palette.MintDark, Palette.RoseDark, Palette.LilacDark, Palette.Copper };
            ShootingStar.Launch(_stage, colours[_stars++ % colours.Length]);
        }

        // One ring per upcoming beat, closing in on the astronaut's feet and arriving on the beat.
        void UpdateBeatRings(double now)
        {
            if (_beatGroup == null) return;
            ActiveEvent g = _beatGroup;
            double leadInStart = g.StartTime;
            int totalBeats = g.Beats;
            double lookAhead = g.BeatInterval * 2.0;
            int ringIndex = 0;
            int firstBeat = Mathf.FloorToInt((float)((now - g.FirstBeatTime) / g.BeatInterval));
            for (int b = firstBeat; b <= firstBeat + 3 && ringIndex < _beatRings.Count; b++)
            {
                double beatTime = g.FirstBeatTime + b * g.BeatInterval;
                double until = beatTime - now;
                bool judged = b >= 0 && b < totalBeats;
                bool leadIn = b < 0 && beatTime >= leadInStart - 1e-6;
                if (until < -0.05 || until > lookAhead || (!judged && !leadIn)) continue;
                LineRenderer ring = _beatRings[ringIndex++];
                ring.gameObject.SetActive(true);
                float k = Mathf.Clamp01((float)(until / lookAhead));
                ring.transform.localScale = Vector3.one * Mathf.Lerp(0.6f, 1.4f, k);
                float alpha = judged ? Mathf.Lerp(1f, 0.15f, k) : Mathf.Lerp(0.35f, 0.08f, k);
                Color c = Palette.WithAlpha(judged ? Palette.Glow : Palette.Copper, alpha);
                ring.startColor = c;
                ring.endColor = c;
            }
            for (; ringIndex < _beatRings.Count; ringIndex++) _beatRings[ringIndex].gameObject.SetActive(false);
        }
    }

    /// <summary>Base class for the things that come at the mecha during an event.</summary>
    public abstract class EventActor : MonoBehaviour
    {
        protected ActiveEvent Event;
        protected bool Resolved;
        protected bool Success;
        protected double ResolvedAt;
        protected Vector3 ResolvedPos;

        public abstract void Tick(double now);
        public virtual bool IsGone(double now) { return Resolved && now - ResolvedAt > 1.6; }

        public void Resolve(bool success, double now)
        {
            Resolved = true;
            Success = success;
            ResolvedAt = now;
            ResolvedPos = transform.localPosition;
            OnResolved();
        }

        protected virtual void OnResolved() { }

        protected static T Make<T>(Transform stage, string name, ActiveEvent e) where T : EventActor
        {
            var go = new GameObject(name);
            go.transform.SetParent(stage, false);
            T actor = go.AddComponent<T>();
            actor.Event = e;
            return actor;
        }
    }

    /// <summary>
    /// A meteor: a rock that falls out of the sky with a tail of fire and comes straight at the
    /// mecha, from the right or from the left. Jump when the warning ring closes: the mecha throws its fist and the meteor is
    /// smashed to pieces. Miss, and it bumps the mecha's shoulder and bounces away.
    /// </summary>
    public sealed class MeteorActor : EventActor
    {
        Transform _ball;
        TrailRenderer _trail;
        LineRenderer _warning;
        MechaView _mecha;
        Transform _stage;
        bool _struck, _smashed;
        double _struckAt;
        const float Radius = 0.85f;
        const float StartAcross = 12.5f;   // off the side of the screen
        const float Reach = 6.1f;          // as far out as the fist reaches: it gets here as the window closes
        const float Shoulder = 3.75f;      // where it bumps the mecha if nothing stops it
        const float FallHeight = 5f;
        const float FallPart = 0.45f;      // the share of the run spent coming down
        static readonly string[] Shapes = { "MeteorA", "MeteorB", "MeteorC" };

        /// <summary>The side of the screen it comes from: 1 for the right, -1 for the left.</summary>
        public float Side { get; private set; }

        public static MeteorActor Create(Transform stage, ActiveEvent e, MechaView mecha, float side)
        {
            MeteorActor a = Make<MeteorActor>(stage, "Meteor", e);
            a._mecha = mecha;
            a._stage = stage;
            a.Side = side;
            a.transform.localPosition = SpaceView.Beside(side * StartAcross, StageView.MeteorHeight + FallHeight);
            a._ball = Build.Model(Shapes[Random.Range(0, Shapes.Length)], a.transform, Vector3.zero, 2.5f, new Vector3(Random.Range(0f, 360f), Random.Range(0f, 360f), 0f));

            // The tail: white-hot at the rock, cooling to copper and fading out.
            var trail = a.gameObject.AddComponent<TrailRenderer>();
            trail.sharedMaterial = Mats.Get("GlowFx");
            trail.time = 0.5f;
            trail.minVertexDistance = 0.08f;
            trail.widthCurve = new AnimationCurve(new Keyframe(0f, 1.5f), new Keyframe(1f, 0f));
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Palette.Glow, 0f), new GradientColorKey(Palette.Copper, 0.35f), new GradientColorKey(Palette.CopperDark, 1f) },
                new[] { new GradientAlphaKey(0.95f, 0f), new GradientAlphaKey(0.6f, 0.4f), new GradientAlphaKey(0f, 1f) });
            trail.colorGradient = gradient;
            trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            trail.receiveShadows = false;
            a._trail = trail;

            // A ring under the mecha's feet that closes when it is time to jump.
            a._warning = Build.Ring("Warning", stage, "GlowFx", 1f, 0.1f);
            a._warning.transform.localPosition = new Vector3(0f, MechaView.FeetY - 0.05f, 0f);
            return a;
        }

        void OnDestroy()
        {
            if (_warning != null) Destroy(_warning.gameObject);
        }

        public override void Tick(double now)
        {
            double travel = Event.WindowEnd - Event.StartTime;
            float speed = (StartAcross - Reach) / (float)travel;

            if (!Resolved)
            {
                float u = Mathf.Clamp01((float)((now - Event.StartTime) / travel));
                float across = Mathf.Max(Reach, StartAcross - speed * (float)(now - Event.StartTime));
                // Coming down for the first part of the run, then level at the height of the fist.
                float left = Mathf.Clamp01(1f - u / FallPart);
                float y = StageView.MeteorHeight + FallHeight * left * left;
                transform.localPosition = SpaceView.Beside(Side * across, y);
                float k = Mathf.Clamp01((float)((Event.WindowStart - now) / (Event.WindowStart - Event.StartTime)));
                _warning.transform.localScale = Vector3.one * Mathf.Lerp(1.7f, 5.5f, k);
                Color c = Palette.WithAlpha(Palette.Glow, Mathf.Lerp(1f, 0.3f, k));
                _warning.startColor = c;
                _warning.endColor = c;
            }
            else
            {
                if (_warning != null) _warning.gameObject.SetActive(false);
                float t = (float)(now - ResolvedAt);
                if (Success)
                {
                    // It flies on into the fist that is coming out to meet it, and breaks there.
                    if (_smashed) return;
                    if (!_struck)
                    {
                        transform.position = Vector3.Lerp(ResolvedPos, _mecha.PunchPoint(Side), Mathf.Clamp01(t / MechaView.PunchReach));
                        if (t < MechaView.PunchReach) return;
                        // Contact. The rock goes white-hot and everything holds for an instant.
                        _struck = true;
                        _struckAt = now;
                        Feel.Strike(transform.position - SpaceView.Across * (Side * Radius * 0.7f), SpaceView.Across * Side, 1f);
                        foreach (Renderer r in _ball.GetComponentsInChildren<Renderer>())
                        {
                            var white = new Material[r.sharedMaterials.Length];
                            for (int i = 0; i < white.Length; i++) white[i] = Mats.Get("Glow");
                            r.sharedMaterials = white;
                        }
                        _ball.localScale *= 1.14f;
                        return;
                    }
                    if (now - _struckAt >= Feel.StopTime(1f)) Smash();
                    return;
                }
                else
                {
                    // On into the shoulder, then a soft bounce back the way it came.
                    const float hit = 0.28f;
                    if (t < hit)
                    {
                        transform.localPosition = ResolvedPos - SpaceView.Across * (Side * (Reach - Shoulder) * t / hit);
                    }
                    else
                    {
                        float b = t - hit;
                        transform.localPosition = ResolvedPos - SpaceView.Across * (Side * (Reach - Shoulder))
                            + SpaceView.Across * (Side * 4f * b) + Vector3.up * Mathf.Max(-2f, 3.2f * b - 3.6f * b * b);
                        transform.localScale = Vector3.one * Mathf.Clamp01(1.3f - b);
                    }
                }
            }
            _ball.Rotate(Vector3.Cross(SpaceView.Across, Vector3.up), speed / Radius * Mathf.Rad2Deg * Time.deltaTime, Space.World);
        }

        void Smash()
        {
            _smashed = true;
            _ball.gameObject.SetActive(false);
            _trail.emitting = false;
            Shatter(_stage, transform.position, SpaceView.Across * Side, 13, 1f);
        }

        /// <summary>
        /// A rock goes to pieces: shards thrown the way it came from (away), sparks, and a thump.
        /// </summary>
        public static void Shatter(Transform stage, Vector3 at, Vector3 away, int pieces, float size)
        {
            for (int i = 0; i < pieces; i++)
            {
                Vector3 euler = new Vector3(Random.Range(0f, 360f), Random.Range(0f, 360f), Random.Range(0f, 360f));
                // A few big lumps and a lot of small ones.
                float lump = i < 3 ? Random.Range(1.2f, 1.65f) : Random.Range(0.5f, 1.05f);
                Transform shard = Build.Model(Shapes[Random.Range(0, Shapes.Length)], stage, at + Random.insideUnitSphere * 0.4f * size, lump * size, euler);
                // Thrown hard the way the fist was going, fanned out up and down and a little toward and away from the camera.
                Vector3 dir = away * Random.Range(0.7f, 1.6f) + Vector3.up * Random.Range(-1.1f, 1.3f)
                    + Vector3.Cross(away, Vector3.up) * Random.Range(-0.7f, 0.7f);
                shard.gameObject.AddComponent<Shard>().Throw(dir.normalized * Random.Range(9f, 20f) * Mathf.Lerp(0.8f, 1f, size));
            }
            Build.Burst(at, Palette.Glow, Mathf.RoundToInt(80 * size), 14f, 0.36f * size);
            Build.Burst(at, Palette.Copper, Mathf.RoundToInt(46 * size), 9f, 0.26f);
            Build.Burst(at, Palette.MeteorRock, Mathf.RoundToInt(40 * size), 5f, 0.44f * size);
            Feel.Shock(at, size);
        }
    }

    /// <summary>
    /// A meteor shower at the speed the pilot is skipping at: one meteor a jump, from the right and the left in turn,
    /// each timed to reach the target ring on its side exactly on its beat. Jump on the beat and
    /// the mecha throws the fist on that side and smashes it; miss the beat and that meteor
    /// knocks on the mecha's shoulder and tumbles away.
    /// </summary>
    public sealed class MeteorShowerActor : EventActor
    {
        const float Start = 13f;         // off the side of the screen
        const float Reach = 6.1f;        // as far out as a fist reaches: each meteor is here on its beat
        const float Shoulder = 3.9f;
        const float Size = 1.7f;
        const float FlightSeconds = 2.2f; // how long before its moment a meteor comes into view
        const float Tolerance = 0.32f;   // after this long past its moment, it has been missed
        static readonly string[] Shapes = { "MeteorA", "MeteorB", "MeteorC" };

        enum State { Waiting, Flying, Punched, Struck, Missed, Gone }
        const float Blow = 0.6f;         // how hard each of these lands, next to a lone meteor's 1

        sealed class Rock
        {
            public Transform T, Ball;
            public TrailRenderer Trail;
            public State State;
            public double At;           // when it was punched or missed
            public Vector3 From;
            public float Side, Bob;
        }

        Rock[] _rocks;
        MechaView _mecha;
        Transform _stage;
        readonly LineRenderer[] _targets = new LineRenderer[2];

        /// <summary>Which side of the screen a beat's meteor comes from: right first, then left, in turn.</summary>
        public static float SideOf(int beat) { return beat % 2 == 0 ? 1f : -1f; }

        public static MeteorShowerActor Create(Transform stage, ActiveEvent e, MechaView mecha)
        {
            MeteorShowerActor a = Make<MeteorShowerActor>(stage, "MeteorShower", e);
            a._mecha = mecha;
            a._stage = stage;
            a._rocks = new Rock[e.BeatHit.Length];
            for (int i = 0; i < a._rocks.Length; i++)
            {
                var rock = new Rock { Side = SideOf(i), Bob = Random.Range(0f, 6.28f) };
                rock.T = Build.Group("Rock" + i, a.transform);
                rock.Ball = Build.Model(Shapes[i % Shapes.Length], rock.T, Vector3.zero, Size, new Vector3(Random.Range(0f, 360f), Random.Range(0f, 360f), 0f));
                var trail = rock.T.gameObject.AddComponent<TrailRenderer>();
                trail.sharedMaterial = Mats.Get("GlowFx");
                trail.time = 0.32f;
                trail.minVertexDistance = 0.08f;
                trail.widthCurve = new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 0f));
                var gradient = new Gradient();
                gradient.SetKeys(
                    new[] { new GradientColorKey(Palette.Glow, 0f), new GradientColorKey(Palette.Copper, 0.35f), new GradientColorKey(Palette.CopperDark, 1f) },
                    new[] { new GradientAlphaKey(0.9f, 0f), new GradientAlphaKey(0.5f, 0.4f), new GradientAlphaKey(0f, 1f) });
                trail.colorGradient = gradient;
                trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                trail.receiveShadows = false;
                rock.Trail = trail;
                rock.T.gameObject.SetActive(false);
                a._rocks[i] = rock;
            }

            // A target ring out at each fist's reach: a meteor is on its beat when it is in the ring.
            for (int k = 0; k < 2; k++)
            {
                LineRenderer ring = Build.Ring("Target", a.transform, "GlowFx", 1f, 0.09f);
                ring.transform.rotation = Quaternion.FromToRotation(Vector3.up, SpaceView.TowardCamera);
                a._targets[k] = ring;
            }
            return a;
        }

        /// <summary>The beat was hit: its meteor flies into the fist and is smashed.</summary>
        public void Hit(int beat, double now)
        {
            if (beat < 0 || beat >= _rocks.Length) return;
            Rock rock = _rocks[beat];
            if (rock.State == State.Punched || rock.State == State.Struck || rock.State == State.Gone) return;
            rock.T.gameObject.SetActive(true);
            rock.State = State.Punched;
            rock.At = now;
            rock.From = rock.T.position;
        }

        public override void Tick(double now)
        {
            double interval = Event.BeatInterval;
            float speed = (Start - Reach) / FlightSeconds;
            for (int i = 0; i < _rocks.Length; i++)
            {
                Rock rock = _rocks[i];
                double beatTime = Event.FirstBeatTime + i * interval;
                switch (rock.State)
                {
                    case State.Waiting:
                        if (i >= Event.Beats || now < beatTime - FlightSeconds) break;
                        rock.State = State.Flying;
                        rock.T.gameObject.SetActive(true);
                        rock.T.position = Place(rock, Start);
                        rock.Trail.Clear();
                        goto case State.Flying;
                    case State.Flying:
                        // In at speed, then hanging in the ring for the moment it can still be hit.
                        float still = (float)(beatTime - now);
                        rock.T.position = Place(rock, Reach + speed * (still > 0f ? still : still * 0.3f));
                        if (now > beatTime + Tolerance)
                        {
                            rock.State = State.Missed;
                            rock.At = now;
                            rock.From = rock.T.position;
                        }
                        break;
                    case State.Punched:
                    {
                        float t = (float)(now - rock.At);
                        rock.T.position = Vector3.Lerp(rock.From, _mecha.PunchPoint(rock.Side), Mathf.Clamp01(t / MechaView.PunchReach));
                        if (t >= MechaView.PunchReach)
                        {
                            rock.State = State.Struck;
                            rock.At = now;
                            Feel.Strike(rock.T.position - SpaceView.Across * (rock.Side * 0.4f), SpaceView.Across * rock.Side, Blow);
                            foreach (Renderer r in rock.Ball.GetComponentsInChildren<Renderer>())
                            {
                                var white = new Material[r.sharedMaterials.Length];
                                for (int m = 0; m < white.Length; m++) white[m] = Mats.Get("Glow");
                                r.sharedMaterials = white;
                            }
                        }
                        break;
                    }
                    case State.Struck:
                        if (now - rock.At < Feel.StopTime(Blow)) break;
                        rock.State = State.Gone;
                        rock.Ball.gameObject.SetActive(false);
                        rock.Trail.emitting = false;
                        MeteorActor.Shatter(_stage, rock.T.position, SpaceView.Across * rock.Side, 7, 0.7f);
                        break;
                    case State.Missed:
                    {
                        // On to knock on the shoulder, then tumbling off the way it came.
                        float t = (float)(now - rock.At);
                        const float hit = 0.2f;
                        Vector3 shoulder = SpaceView.Beside(rock.Side * Shoulder, StageView.MeteorHeight);
                        if (t < hit) rock.T.position = Vector3.Lerp(rock.From, shoulder, t / hit);
                        else
                        {
                            float b = t - hit;
                            rock.T.position = shoulder + SpaceView.Across * (rock.Side * 4.5f * b) + Vector3.up * (2.6f * b - 4f * b * b);
                            rock.T.localScale = Vector3.one * Mathf.Clamp01(1f - b * 1.3f);
                            if (b > 0.8f)
                            {
                                rock.State = State.Gone;
                                rock.T.gameObject.SetActive(false);
                            }
                        }
                        break;
                    }
                }
                if (rock.State == State.Flying || rock.State == State.Missed)
                    rock.Ball.Rotate(Vector3.Cross(SpaceView.Across, Vector3.up), -rock.Side * 260f * Time.deltaTime, Space.World);
            }

            // The rings pulse with the music and brighten as their meteor arrives.
            for (int k = 0; k < 2; k++)
            {
                float side = k == 0 ? 1f : -1f;
                float until = 99f;
                for (int i = 0; i < _rocks.Length; i++)
                {
                    if (_rocks[i].Side != side || _rocks[i].State != State.Flying) continue;
                    until = Mathf.Min(until, Mathf.Abs((float)(Event.FirstBeatTime + i * interval - now)));
                }
                float near = 1f - Mathf.Clamp01(until / 0.9f);
                LineRenderer ring = _targets[k];
                ring.gameObject.SetActive(!Resolved);
                ring.transform.position = _mecha.PunchPoint(side);
                ring.transform.localScale = Vector3.one * Mathf.Lerp(1.5f, 1.05f, near);
                Color c = Palette.WithAlpha(near > 0.85f ? Palette.Glow : Palette.Copper, Mathf.Lerp(0.3f, 1f, near));
                ring.startColor = c;
                ring.endColor = c;
            }
        }

        Vector3 Place(Rock rock, float across)
        {
            float wobble = Mathf.Sin(Time.time * 3f + rock.Bob) * 0.12f;
            return SpaceView.Beside(rock.Side * across, StageView.MeteorHeight + wobble);
        }
    }

    /// <summary>A piece of a smashed meteor: thrown hard, slowing, tumbling, shrinking away to nothing.</summary>
    public sealed class Shard : MonoBehaviour
    {
        const float Life = 0.9f;
        Vector3 _velocity, _spin;
        float _age, _size;

        public void Throw(Vector3 velocity)
        {
            _velocity = velocity;
            _spin = Random.insideUnitSphere * 900f;
            _size = transform.localScale.x;
            var trail = gameObject.AddComponent<TrailRenderer>();
            trail.sharedMaterial = Mats.Get("GlowFx");
            trail.time = 0.14f;
            trail.minVertexDistance = 0.06f;
            trail.widthCurve = new AnimationCurve(new Keyframe(0f, 0.34f * _size), new Keyframe(1f, 0f));
            trail.startColor = Palette.WithAlpha(Palette.Glow, 0.9f);
            trail.endColor = Palette.WithAlpha(Palette.Copper, 0f);
            trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            trail.receiveShadows = false;
        }

        void Update()
        {
            float dt = Time.deltaTime;
            _age += dt;
            if (_age >= Life) { Destroy(gameObject); return; }
            _velocity *= Mathf.Exp(-3.2f * dt);
            transform.position += _velocity * dt;
            transform.Rotate(_spin * dt, Space.World);
            float k = _age / Life;
            transform.localScale = Vector3.one * _size * (1f - k * k * k);
        }
    }

    /// <summary>A satellite crossing at the height of the mecha's head. Stop jumping: the machine ducks and it passes over. Jump, and it hits.</summary>
    public sealed class SatelliteActor : EventActor
    {
        const float StartAcross = -12.5f;  // off the left of the screen
        const float Edge = 2.4f;           // over the head between -Edge and +Edge

        public static SatelliteActor Create(Transform stage, ActiveEvent e)
        {
            SatelliteActor a = Make<SatelliteActor>(stage, "Satellite", e);
            a.transform.localPosition = SpaceView.Beside(StartAcross, StageView.SatelliteHeight);
            // Solar wings spread along its path, dish toward the camera.
            Build.Model("Satellite", a.transform, Vector3.zero, 1.9f, new Vector3(0f, 225f, 0f));
            return a;
        }

        public override bool IsGone(double now) { return Resolved && now - ResolvedAt > 2.4; }

        public override void Tick(double now)
        {
            float across;
            if (!Resolved)
            {
                if (now < Event.WindowStart)
                {
                    float k = (float)((now - Event.StartTime) / (Event.WindowStart - Event.StartTime));
                    across = Mathf.Lerp(StartAcross, -Edge, k * k * (3f - 2f * k));
                }
                else
                {
                    float k = (float)((now - Event.WindowStart) / (Event.WindowEnd - Event.WindowStart));
                    across = Mathf.Lerp(-Edge, Edge, Mathf.Clamp01(k));
                }
            }
            else
            {
                float t = (float)(now - ResolvedAt);
                across = Vector3.Dot(ResolvedPos, SpaceView.Across) + 6f * t + 4f * t * t;
            }
            float bob = Mathf.Sin((float)now * 2.4f) * 0.06f;
            transform.localPosition = SpaceView.Beside(across, StageView.SatelliteHeight + bob);
        }
    }

    /// <summary>
    /// A small alien in a wobbling flying saucer, waving for help. A run of jumps pulls it in:
    /// the saucer steadies, swoops down and joins the escort, circling the mecha
    /// for the rest of the trip. Every friend rescued is one more saucer in the ring.
    /// </summary>
    public sealed class AlienActor : EventActor
    {
        /// <summary>The ring of rescued saucers: how many are in it and how far round it has turned, in degrees.</summary>
        public sealed class Fleet
        {
            /// <summary>As many as the ring holds, and as have a place to set down. On the endless trip more than that are waved in: the one longest in the ring then goes home.</summary>
            public const int Most = 8;
            public readonly List<AlienActor> Members = new List<AlienActor>();
            public int Count => Members.Count;
            public float Angle;
            /// <summary>0 in the ring, 1 set down on the ground beside the mecha.</summary>
            public float Landing;
        }

        public const float OrbitSpeed = 62f;   // degrees a second
        const float OrbitRadius = 4.3f;
        const float OrbitHeight = 0.2f;        // round the mecha's waist: under its fists, clear of the cockpit window
        const float Outside = 2.1f;            // its size while it waits to be waved in
        const float InRing = 1.8f;             // and in the ring
        const float JoinTime = 1.4f;
        const float LeaveTime = 1.6f;
        Transform _arm;
        Transform _saucer;
        MechaView _mecha;
        Fleet _fleet;
        int _slot;
        bool _leaving;          // its place in the ring has gone to a newer friend
        double _leftAt = -1;
        Vector3 _leftFrom;
        float _offset;       // where in the ring it is, in degrees ahead of the ring's own turning
        Vector3 _centre, _joinFrom;
        Color _colour;

        public static AlienActor Create(Transform stage, ActiveEvent e, MechaView mecha, Rewards.Alien friend)
        {
            AlienActor a = Make<AlienActor>(stage, "Alien", e);
            a._mecha = mecha;
            a.transform.localPosition = StageView.AlienGate;
            a.transform.localEulerAngles = new Vector3(0f, 225f, 0f);
            Color body = friend.Color;
            Color belly = Color.Lerp(body, Palette.Pencil, 0.35f);
            a._colour = body;
            Paint(Build.Part(PrimitiveType.Sphere, "Body", a.transform, "Copper", Vector3.zero, new Vector3(0.46f, 0.42f, 0.44f)), body);
            Paint(Build.Part(PrimitiveType.Sphere, "Belly", a.transform, "CopperDark", new Vector3(0f, -0.07f, 0.08f), new Vector3(0.34f, 0.26f, 0.32f)), belly);
            // One, two or three eyes, as in the picture book.
            int eyes = Mathf.Clamp(friend.Eyes, 1, 3);
            float eyeSize = eyes == 3 ? 0.8f : eyes == 1 ? 1.35f : 1f;
            for (int i = 0; i < eyes; i++)
            {
                float x = (i - (eyes - 1) * 0.5f) * (eyes == 3 ? 0.13f : 0.18f);
                float z = 0.2f - Mathf.Abs(x) * 0.12f;
                Build.Part(PrimitiveType.Sphere, "Eye" + i, a.transform, "Glow", new Vector3(x, 0.06f, z), new Vector3(0.12f, 0.15f, 0.06f) * eyeSize);
                Build.Part(PrimitiveType.Sphere, "Pupil" + i, a.transform, "Pencil", new Vector3(x, 0.05f, z + 0.025f * eyeSize), new Vector3(0.05f, 0.07f, 0.03f) * eyeSize);
            }
            // What the friends of this place wear on their heads.
            switch (friend.Look)
            {
                case Rewards.Look.Horns:
                    foreach (float side in new[] { -1f, 1f })
                        Paint(Build.Part(PrimitiveType.Capsule, "Horn", a.transform, "CopperDark", new Vector3(0.13f * side, 0.25f, 0f), new Vector3(0.07f, 0.1f, 0.07f), new Vector3(0f, 0f, -28f * side)), belly);
                    break;
                case Rewards.Look.Ring:
                {
                    LineRenderer ring = Build.Ring("Ring", a.transform, "GlowFx", 0.36f, 0.05f, 32);
                    ring.transform.localPosition = new Vector3(0f, 0.04f, 0f);
                    ring.transform.localEulerAngles = new Vector3(18f, 0f, 10f);
                    ring.startColor = ring.endColor = Palette.LemonDark;
                    break;
                }
                case Rewards.Look.Star:
                    Paint(Build.Part(PrimitiveType.Cylinder, "Stalk", a.transform, "CopperDark", new Vector3(0f, 0.25f, 0f), new Vector3(0.03f, 0.06f, 0.03f)), belly);
                    foreach (float turn in new[] { 0f, 45f, 90f, 135f })
                        Paint(Build.Part(PrimitiveType.Cube, "Ray", a.transform, "Copper", new Vector3(0f, 0.38f, 0f), new Vector3(0.22f, 0.05f, 0.05f), new Vector3(0f, 0f, turn)), Palette.Lemon);
                    break;
                default:
                    Paint(Build.Part(PrimitiveType.Cylinder, "Stalk", a.transform, "CopperDark", new Vector3(0f, 0.27f, 0f), new Vector3(0.03f, 0.08f, 0.03f)), belly);
                    Build.Part(PrimitiveType.Sphere, "StalkTip", a.transform, "Glow", new Vector3(0f, 0.37f, 0f), Vector3.one * 0.09f);
                    break;
            }
            a._saucer = Build.Model("Ufo", a.transform, new Vector3(0f, -0.26f, 0f), 0.82f);
            a._arm = Build.Group("Arm", a.transform, new Vector3(0.2f, 0.02f, 0f));
            Paint(Build.Part(PrimitiveType.Capsule, "ArmMesh", a._arm, "Copper", new Vector3(0.1f, 0.08f, 0f), new Vector3(0.08f, 0.12f, 0.08f), new Vector3(0f, 0f, -50f)), body);
            return a;
        }

        static void Paint(Transform part, Color colour)
        {
            Build.SetColor(part.GetComponent<Renderer>(), colour);
        }

        /// <summary>Waved in: it takes the next place in the ring.</summary>
        public void Join(Fleet fleet)
        {
            _fleet = fleet;
            fleet.Members.Add(this);
            if (fleet.Members.Count > Fleet.Most)
            {
                fleet.Members[0]._leaving = true;
                fleet.Members.RemoveAt(0);
            }
            for (int i = 0; i < fleet.Members.Count; i++) fleet.Members[i]._slot = i;
        }

        protected override void OnResolved()
        {
            if (!Success || _fleet == null) return;
            // It enters the ring at the point nearest to where it is, then drifts round to its place.
            _joinFrom = transform.position;
            _centre = _mecha.Place;
            Vector3 from = _joinFrom - _centre;
            _offset = Mathf.Atan2(from.z, from.x) * Mathf.Rad2Deg - _fleet.Angle;

            // A ribbon of its own colour behind it.
            var trail = gameObject.AddComponent<TrailRenderer>();
            trail.sharedMaterial = Mats.Get("GlowFx");
            trail.time = 0.55f;
            trail.minVertexDistance = 0.08f;
            trail.widthCurve = new AnimationCurve(new Keyframe(0f, 0.3f), new Keyframe(1f, 0f));
            trail.startColor = Palette.WithAlpha(_colour, 0.9f);
            trail.endColor = Palette.WithAlpha(_colour, 0f);
            trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            trail.receiveShadows = false;
        }

        public override void Tick(double now)
        {
            float bob = Mathf.Sin(Time.time * 4f) * 0.07f;
            _arm.localEulerAngles = new Vector3(0f, 0f, Mathf.Sin(Time.time * 11f) * 28f);
            _saucer.Rotate(0f, 140f * Time.deltaTime, 0f, Space.Self);

            if (_leaving)
            {
                // Home it goes: up and away, with a last wave.
                if (_leftAt < 0) { _leftAt = now; _leftFrom = transform.position; }
                float away = Mathf.Clamp01((float)(now - _leftAt) / LeaveTime);
                away = away * away;
                transform.position = _leftFrom + (Vector3.up * 11f + SpaceView.Across * -5f) * away;
                transform.localScale = Vector3.one * InRing * Mathf.Lerp(1f, 0.4f, away);
                transform.localEulerAngles = new Vector3(0f, 225f, 14f);
                return;
            }

            if (Resolved && Success && _fleet != null)
            {
                // In the ring, which follows the mecha a moment behind wherever it jumps to.
                float dt = Time.deltaTime;
                _centre = Vector3.Lerp(_centre, _mecha.Place, 1f - Mathf.Exp(-6f * dt));
                _offset = Mathf.MoveTowardsAngle(_offset, 360f * _slot / _fleet.Count, 50f * dt);
                float a = (_fleet.Angle + _offset) * Mathf.Deg2Rad;
                Vector3 place = _centre + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * OrbitRadius
                    + Vector3.up * (OrbitHeight + Mathf.Sin(Time.time * 2.3f + _slot * 2f) * 0.22f);
                float bank = Mathf.Cos(a) * 10f;
                if (_fleet.Landing > 0f)
                {
                    // Down to its own spot on the ground, in front and to one side, and a happy hop once there.
                    Vector3 spot = GroundSpot(_slot);
                    if (_fleet.Landing >= 1f) spot += Vector3.up * (Mathf.Abs(Mathf.Sin(Time.time * 5f + _slot * 1.3f)) * 0.35f);
                    place = Vector3.Lerp(place, spot, _fleet.Landing);
                    bank *= 1f - _fleet.Landing;
                }
                float join = Mathf.Clamp01((float)(now - ResolvedAt) / JoinTime);
                join = join * join * (3f - 2f * join);
                transform.position = Vector3.Lerp(_joinFrom, place, join) + Vector3.up * (Mathf.Sin(join * Mathf.PI) * 0.8f);
                transform.localScale = Vector3.one * Mathf.Lerp(Outside, InRing, join);
                // Banking into the turn.
                transform.localEulerAngles = new Vector3(Mathf.Sin(Time.time * 3f + _slot) * 4f, 225f, bank);
                SpaceView.Warp(transform);   // into the black hole with the ship, and out with it
                return;
            }

            // Out there on its own the saucer wobbles.
            transform.localEulerAngles = new Vector3(Mathf.Sin((float)now * 6f) * 9f, 225f, Mathf.Cos((float)now * 5f) * 9f);
            if (!Resolved)
            {
                float k = Mathf.Clamp01((float)((now - Event.StartTime) / 0.9));
                k = k * k * (3f - 2f * k);
                transform.localPosition = Vector3.Lerp(StageView.AlienGate, StageView.AlienHover, k) + Vector3.up * bob * 2f;
                transform.localScale = Vector3.one * Outside * Mathf.Lerp(0.4f, 1f, k);
                return;
            }

            // Nobody waved: it drifts back the way it came.
            float t = Mathf.Clamp01((float)(now - ResolvedAt) / 1.2f);
            transform.localPosition = Vector3.Lerp(ResolvedPos, StageView.AlienGate, t) + Vector3.up * bob;
            transform.localScale = Vector3.one * Outside * Mathf.Lerp(1f, 0.3f, t);
        }

        // Where a saucer sets down: left and right of the mecha in turn, a little toward the
        // camera, each pair further out. The ground is a ball, so further out is lower.
        static Vector3 GroundSpot(int slot)
        {
            int row = slot / 2;
            float across = (slot % 2 == 0 ? -1f : 1f) * (3.7f + 1.9f * row);
            float toward = 1.9f - 1f * row;
            Vector3 flat = SpaceView.TowardCamera;
            flat.y = 0f;
            float r = SpaceView.WorldRadius;
            float drop = r - Mathf.Sqrt(Mathf.Max(0f, r * r - across * across - toward * toward));
            return SpaceView.Across * across + flat.normalized * toward + Vector3.up * (MechaView.FeetY - drop + SaucerStands);
        }

        const float SaucerStands = 0.7f;   // how far its middle is above the ground when it is down

        // A rescued alien stays in the ring for the rest of the run, unless the ring is full and it goes home.
        public override bool IsGone(double now)
        {
            if (_leaving) return _leftAt >= 0 && now - _leftAt > LeaveTime;
            return Resolved && !Success && now - ResolvedAt > 1.3;
        }
    }

    /// <summary>
    /// The monster at the end of a place: a ball with big eyes and something of that place about
    /// it. The Moon's is a cratered yellow moon with pebbles circling it, Mars's is rust with horns in a
    /// swirl of dust, Saturn's is ice with rings, and the black hole's is a black ball in a disc
    /// of fire, whose king wears a crown. They are funny, not scary: every jump shrinks them,
    /// and at the end they turn into stars or yawn and drift off.
    /// </summary>
    public sealed class MonsterActor : EventActor
    {
        float _big = 2.1f;   // next to the mecha, not the pilot
        Transform _rings;
        BlackHole _hole;

        public static MonsterActor Create(Transform stage, ActiveEvent e, Rewards.Monster kind)
        {
            MonsterActor a = Make<MonsterActor>(stage, kind.Id, e);
            a.transform.localPosition = StageView.MonsterSpot;
            a.transform.localEulerAngles = new Vector3(0f, 225f, 0f);
            a._rings = Build.Group("Rings", a.transform);
            Transform ball;
            switch (kind.Id)
            {
                case "monster_moon":
                    // Yellow like the moon in a picture book, so that it stands out from the grey Moon behind it.
                    ball = Build.Part(PrimitiveType.Sphere, "Ball", a.transform, "MoonRock", Vector3.zero, Vector3.one * 1.5f);
                    Build.SetColor(ball.GetComponent<Renderer>(), kind.Color);
                    foreach (Vector3 at in new[] { new Vector3(-0.5f, 0.42f, 0.36f), new Vector3(0.52f, -0.2f, 0.48f), new Vector3(0.1f, 0.68f, 0.26f), new Vector3(-0.34f, -0.5f, 0.42f), new Vector3(0.56f, 0.4f, 0.26f) })
                    {
                        Transform crater = Build.Part(PrimitiveType.Sphere, "Crater", a.transform, "MoonDark", at, new Vector3(0.3f, 0.3f, 0.1f));
                        crater.localRotation = Quaternion.LookRotation(at.normalized);
                        Build.SetColor(crater.GetComponent<Renderer>(), Palette.LemonDark);
                    }
                    // Pebbles circling it, like little moons of its own.
                    for (int i = 0; i < 3; i++)
                    {
                        float angle = i * 120f * Mathf.Deg2Rad;
                        Build.Model("MeteorB", a._rings, new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * 1.15f, 0.3f, new Vector3(i * 70f, i * 40f, 0f));
                    }
                    a._rings.localEulerAngles = new Vector3(14f, 0f, 10f);
                    break;

                case "monster_mars":
                    ball = Build.Part(PrimitiveType.Sphere, "Ball", a.transform, "MeteorRock", Vector3.zero, Vector3.one * 1.5f);
                    Build.SetColor(ball.GetComponent<Renderer>(), Palette.Rust);
                    foreach (float side in new[] { -1f, 1f })
                        Build.Part(PrimitiveType.Capsule, "Horn", a.transform, "CopperDark", new Vector3(0.4f * side, 0.74f, 0.05f), new Vector3(0.2f, 0.3f, 0.2f), new Vector3(0f, 0f, -26f * side));
                    // A swirl of dust round its middle.
                    for (int i = 0; i < 3; i++)
                    {
                        LineRenderer swirl = Build.Ring("Swirl" + i, a._rings, "GlowFx", 0.95f + 0.16f * i, 0.09f);
                        swirl.transform.localEulerAngles = new Vector3(8f * i - 8f, 0f, 6f * i);
                        swirl.transform.localPosition = new Vector3(0f, -0.25f + 0.18f * i, 0f);
                        swirl.startColor = swirl.endColor = Palette.WithAlpha(i == 1 ? Palette.Copper : Palette.Rust, 0.85f);
                    }
                    break;

                case "monster_saturn":
                    ball = Build.Part(PrimitiveType.Sphere, "Ball", a.transform, "Suit", Vector3.zero, Vector3.one * 1.5f);
                    Build.SetColor(ball.GetComponent<Renderer>(), Palette.Mint);
                    Color[] bands = { Palette.LemonDark, Palette.MintDark, Palette.LemonDark };
                    for (int i = 0; i < bands.Length; i++)
                    {
                        LineRenderer ring = Build.Ring("Ring" + i, a._rings, "GlowFx", 1.08f + 0.15f * i, 0.11f);
                        ring.startColor = ring.endColor = bands[i];
                    }
                    a._rings.localEulerAngles = new Vector3(20f, 0f, 9f);
                    // A crown of ice.
                    foreach (float x in new[] { -0.2f, 0f, 0.2f })
                        Build.Part(PrimitiveType.Cube, "Ice", a.transform, "Glow", new Vector3(x, 0.78f - Mathf.Abs(x) * 0.3f, 0f), Vector3.one * (x == 0f ? 0.24f : 0.17f), new Vector3(45f, 0f, 45f));
                    break;

                default:
                {
                    // A black hole with eyes. Its disc of fire is all behind the ball, which leaves the face clear.
                    a._hole = BlackHole.Create(a.transform, "Hole", 2.2f, true);
                    a._hole.transform.localScale = Vector3.one * 0.75f;
                    ball = a._hole.transform;
                    if (kind.Id == "monster_king")
                    {
                        // The king is bigger, and wears a crown.
                        a._big = 2.6f;
                        Transform band = Build.Part(PrimitiveType.Cylinder, "CrownBand", a.transform, "Copper", new Vector3(0f, 0.72f, 0f), new Vector3(0.66f, 0.06f, 0.66f));
                        Build.SetColor(band.GetComponent<Renderer>(), Palette.Lemon);
                        for (int i = 0; i < 5; i++)
                        {
                            float angle = i * 72f * Mathf.Deg2Rad;
                            Vector3 at = new Vector3(Mathf.Sin(angle) * 0.29f, 0.88f, Mathf.Cos(angle) * 0.29f);
                            Transform point = Build.Part(PrimitiveType.Capsule, "CrownPoint", a.transform, "Copper", at, new Vector3(0.11f, 0.15f, 0.11f));
                            Build.SetColor(point.GetComponent<Renderer>(), Palette.Lemon);
                            Build.Part(PrimitiveType.Sphere, "CrownJewel", a.transform, "Glow", at + Vector3.up * 0.16f, Vector3.one * 0.09f);
                        }
                    }
                    break;
                }
            }
            foreach (float side in new[] { -1f, 1f })
            {
                Build.Part(PrimitiveType.Sphere, "Eye", a.transform, "Glow", new Vector3(0.26f * side, 0.14f, 0.66f), new Vector3(0.36f, 0.42f, 0.14f));
                Build.Part(PrimitiveType.Sphere, "Pupil", a.transform, "Pencil", new Vector3(0.24f * side, 0.1f, 0.73f), new Vector3(0.15f, 0.18f, 0.06f));
            }
            // On the black ball the mouth is drawn in light.
            Build.Part(PrimitiveType.Sphere, "Mouth", a.transform, a._hole != null ? "Glow" : "Pencil", new Vector3(0f, -0.2f, 0.7f), new Vector3(0.2f, 0.09f, 0.08f));
            return a;
        }

        public override bool IsGone(double now) { return Resolved && now - ResolvedAt > 2.0; }

        public override void Tick(double now)
        {
            float appear = Mathf.Clamp01((float)(now - Event.StartTime) / 0.8f);
            float progress = Event.Target > 0 ? Mathf.Clamp01((float)Event.Progress / Event.Target) : 0f;
            float size = Mathf.Lerp(1f, 0.28f, progress) * appear;
            float bob = Mathf.Sin((float)now * 2.2f) * 0.12f;
            _rings.Rotate(0f, 80f * Time.deltaTime, 0f, Space.Self);

            if (!Resolved)
            {
                transform.localPosition = StageView.MonsterSpot + Vector3.up * bob;
                transform.localScale = Vector3.one * size * _big;
                return;
            }

            float t = (float)(now - ResolvedAt);
            if (Success)
            {
                transform.localScale = Vector3.one * Mathf.Max(0f, size * _big * (1f - t * 3f));
                if (t < Time.deltaTime * 1.5f) Build.Burst(transform.position, Palette.Glow, 60, 5f, 0.18f);
            }
            else
            {
                // A big yawn, then it drifts away.
                float yawn = 1f + Mathf.Sin(Mathf.Clamp01(t / 0.6f) * Mathf.PI) * 0.15f;
                transform.localScale = Vector3.one * size * _big * yawn * Mathf.Clamp01(1.6f - t * 0.8f);
                transform.localPosition = ResolvedPos + (SpaceView.Across * 2.4f + Vector3.up * 1.6f) * Mathf.Max(0f, t - 0.6f);
            }
        }
    }
}
