using System.Collections.Generic;
using SpaceJump.Audio;
using SpaceJump.Game;
using UnityEngine;

namespace SpaceJump.View
{
    /// <summary>
    /// Draws the level's events. Everything is positioned from the level clock, so pausing the
    /// clock freezes the stage, and nothing here decides success: it only shows what LevelRunner decided.
    /// </summary>
    public sealed class EventDirector : MonoBehaviour
    {
        GameFlow _flow;
        AstronautView _astronaut;
        Transform _stage;
        LevelRunner _runner;

        readonly Dictionary<ActiveEvent, EventActor> _actors = new Dictionary<ActiveEvent, EventActor>();
        readonly List<EventActor> _leaving = new List<EventActor>();
        readonly List<LineRenderer> _beatRings = new List<LineRenderer>();
        ActiveEvent _beatGroup;
        int _rescued;

        public static EventDirector Create(Transform stage, GameFlow flow, AstronautView astronaut)
        {
            var go = new GameObject("Events");
            go.transform.SetParent(stage, false);
            var d = go.AddComponent<EventDirector>();
            d._stage = stage;
            d._flow = flow;
            d._astronaut = astronaut;
            flow.RunCreated += d.OnRunCreated;
            for (int i = 0; i < 4; i++)
            {
                LineRenderer ring = Build.Ring("BeatRing" + i, go.transform, "GlowFx", 1f, 0.05f);
                ring.transform.localPosition = new Vector3(0f, 0.07f, 0f);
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
            _runner.JumpCounted += OnJumpCounted;
            _flow.Score.BoostStarted += OnBoostStarted;
        }

        void OnEventStarted(ActiveEvent e)
        {
            EventActor actor = null;
            switch (e.Type)
            {
                case LevelEventType.Meteor: actor = MeteorActor.Create(_stage, e); break;
                case LevelEventType.Satellite: actor = SatelliteActor.Create(_stage, e); break;
                case LevelEventType.Alien: actor = AlienActor.Create(_stage, e); break;
                case LevelEventType.BlackHoleMonster: actor = MonsterActor.Create(_stage, e); break;
                case LevelEventType.BeatGroup:
                    _beatGroup = e;
                    _flow.Audio.SetDrums(true);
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

            if (e.Success)
            {
                _flow.Audio.Play(Sfx.Success);
                _astronaut.Cheer();
                Build.Burst(_astronaut.HeadPosition + Vector3.up * 0.5f, Palette.Glow, 22);
                if (e.Type == LevelEventType.Alien) _rescued++;
            }
            else
            {
                _flow.Audio.Play(Sfx.Fail);
                if (e.Type == LevelEventType.Meteor || e.Type == LevelEventType.Satellite) _astronaut.Bump();
            }

            if (_actors.TryGetValue(e, out EventActor actor))
            {
                _actors.Remove(e);
                actor.Resolve(e.Success, _flow.LevelTime, _rescued);
                _leaving.Add(actor);
            }
        }

        void OnBeatHit(ActiveEvent e, int beat)
        {
            _flow.Audio.Play(Sfx.BeatHit, 0.8f);
            Build.Burst(new Vector3(0f, 0.15f, 0f), Palette.Glow, 10, 1.8f, 0.09f);
        }

        void OnMonsterProgress(ActiveEvent e)
        {
            if (_actors.TryGetValue(e, out EventActor actor)) Build.Burst(actor.transform.position, Palette.Copper, 6, 1.5f, 0.08f);
        }

        void OnJumpCounted(int points)
        {
            _flow.Audio.Play(Sfx.Land, 0.7f);
        }

        void OnBoostStarted()
        {
            _flow.Audio.Play(Sfx.Boost);
            Build.Burst(new Vector3(0f, 0.6f, 0f), Palette.Copper, 40, 4f, 0.14f);
        }

        void Update()
        {
            if (_runner == null) return;
            double now = _flow.LevelTime;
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
        }

        // One ring per upcoming beat, closing in on the astronaut's feet and arriving on the beat.
        void UpdateBeatRings(double now)
        {
            if (_beatGroup == null) return;
            ActiveEvent g = _beatGroup;
            double leadInStart = g.StartTime;
            int totalBeats = g.BeatHit.Length;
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
                ring.transform.localScale = Vector3.one * Mathf.Lerp(0.62f, 2.3f, k);
                float alpha = judged ? Mathf.Lerp(1f, 0.15f, k) : Mathf.Lerp(0.35f, 0.08f, k);
                Color c = Palette.WithAlpha(judged ? Palette.Glow : Palette.Copper, alpha);
                ring.startColor = c;
                ring.endColor = c;
            }
            for (; ringIndex < _beatRings.Count; ringIndex++) _beatRings[ringIndex].gameObject.SetActive(false);
        }
    }

    /// <summary>Base class for the things that appear on stage during an event.</summary>
    public abstract class EventActor : MonoBehaviour
    {
        protected ActiveEvent Event;
        protected bool Resolved;
        protected bool Success;
        protected double ResolvedAt;
        protected Vector3 ResolvedPos;
        protected int Rescued;

        public abstract void Tick(double now);
        public virtual bool IsGone(double now) { return Resolved && now - ResolvedAt > 1.6; }

        public void Resolve(bool success, double now, int rescued)
        {
            Resolved = true;
            Success = success;
            ResolvedAt = now;
            ResolvedPos = transform.localPosition;
            Rescued = rescued;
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
    /// A meteor: a rock that falls out of the sky with a tail of fire, hits the end of the track
    /// and tumbles along it. Jump when the warning ring closes.
    /// </summary>
    public sealed class MeteorActor : EventActor
    {
        Transform _ball;
        LineRenderer _warning;
        bool _hitDeck;
        const float Radius = 0.42f;
        const float SkyX = 5.1f;        // where it starts, out beyond the deck
        const float FallHeight = 3.1f;
        const float FallPart = 0.4f;    // the share of the run spent falling
        static readonly string[] Shapes = { "MeteorA", "MeteorB", "MeteorC" };

        public static MeteorActor Create(Transform stage, ActiveEvent e)
        {
            MeteorActor a = Make<MeteorActor>(stage, "Meteor", e);
            a.transform.localPosition = new Vector3(SkyX, StageView.MeteorStart.y + FallHeight, 0f);
            a._ball = Build.Model(Shapes[Random.Range(0, Shapes.Length)], a.transform, Vector3.zero, 1.25f, new Vector3(Random.Range(0f, 360f), Random.Range(0f, 360f), 0f));

            // The tail: white-hot at the rock, cooling to copper and fading out.
            var trail = a.gameObject.AddComponent<TrailRenderer>();
            trail.sharedMaterial = Mats.Get("GlowFx");
            trail.time = 0.45f;
            trail.minVertexDistance = 0.05f;
            trail.widthCurve = new AnimationCurve(new Keyframe(0f, 0.75f), new Keyframe(1f, 0f));
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Palette.Glow, 0f), new GradientColorKey(Palette.Copper, 0.35f), new GradientColorKey(Palette.CopperDark, 1f) },
                new[] { new GradientAlphaKey(0.95f, 0f), new GradientAlphaKey(0.6f, 0.4f), new GradientAlphaKey(0f, 1f) });
            trail.colorGradient = gradient;
            trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            trail.receiveShadows = false;

            a._warning = Build.Ring("Warning", stage, "GlowFx", 1f, 0.07f);
            a._warning.transform.localPosition = new Vector3(0f, 0.08f, 0f);
            return a;
        }

        void OnDestroy()
        {
            if (_warning != null) Destroy(_warning.gameObject);
        }

        public override void Tick(double now)
        {
            float startX = SkyX;
            float contactX = 0.55f; // where it would touch the astronaut
            double travel = Event.WindowEnd - Event.StartTime;
            float speed = (startX - contactX) / (float)travel;

            if (!Resolved)
            {
                float u = Mathf.Clamp01((float)((now - Event.StartTime) / travel));
                float x = startX - speed * (float)(now - Event.StartTime);
                // Falling for the first part of the run, then a small bounce as it meets the track.
                float y = StageView.MeteorStart.y;
                if (u < FallPart)
                {
                    float left = 1f - u / FallPart;
                    y += FallHeight * left * left;
                }
                else
                {
                    if (!_hitDeck)
                    {
                        _hitDeck = true;
                        Build.Burst(transform.position + Vector3.down * 0.2f, Palette.Glow, 14, 3f, 0.11f);
                    }
                    float b = (u - FallPart) / 0.22f;
                    if (b < 1f) y += 0.32f * Mathf.Sin(b * Mathf.PI);
                }
                transform.localPosition = new Vector3(Mathf.Max(contactX, x), y, 0f);
                // The ring closes on the astronaut's feet when it is time to jump, then stays bright.
                float k = Mathf.Clamp01((float)((Event.WindowStart - now) / (Event.WindowStart - Event.StartTime)));
                _warning.transform.localScale = Vector3.one * Mathf.Lerp(0.6f, 2.4f, k);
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
                    // Roll on underneath the jumping astronaut and off the far end.
                    transform.localPosition = ResolvedPos + new Vector3(-speed * 2.2f * t, 0f, 0f);
                }
                else
                {
                    // A soft bounce back the way it came.
                    transform.localPosition = ResolvedPos + new Vector3(1.6f * t, Mathf.Max(0f, 1.6f * t - 2.2f * t * t), 0.9f * t);
                    transform.localScale = Vector3.one * Mathf.Clamp01(1.2f - t);
                }
            }
            _ball.Rotate(0f, 0f, speed / Radius * Mathf.Rad2Deg * Time.deltaTime, Space.World);
        }
    }

    /// <summary>A satellite sliding along the overhead rail at head height. Squat to let it pass.</summary>
    public sealed class SatelliteActor : EventActor
    {
        public static SatelliteActor Create(Transform stage, ActiveEvent e)
        {
            SatelliteActor a = Make<SatelliteActor>(stage, "Satellite", e);
            a.transform.localPosition = StageView.SatelliteStart;
            Build.Part(PrimitiveType.Cube, "Hanger", a.transform, "CopperDark", new Vector3(0f, 0.3f, 0f), new Vector3(0.06f, 0.3f, 0.06f));
            // Solar wings across the rail, dish pointing the way it flies.
            Build.Model("Satellite", a.transform, new Vector3(0f, -0.02f, 0f), 0.95f, new Vector3(0f, 180f, 0f));
            return a;
        }

        public override bool IsGone(double now) { return Resolved && now - ResolvedAt > 2.2; }

        public override void Tick(double now)
        {
            float startZ = StageView.SatelliteStart.z;
            const float edge = 0.7f; // overhead between +edge and -edge
            float z;
            if (!Resolved)
            {
                if (now < Event.WindowStart)
                {
                    float k = (float)((now - Event.StartTime) / (Event.WindowStart - Event.StartTime));
                    z = Mathf.Lerp(startZ, edge, k * k * (3f - 2f * k));
                }
                else
                {
                    float k = (float)((now - Event.WindowStart) / (Event.WindowEnd - Event.WindowStart));
                    z = Mathf.Lerp(edge, -edge, Mathf.Clamp01(k));
                }
            }
            else
            {
                float t = (float)(now - ResolvedAt);
                z = ResolvedPos.z - 3.2f * t - 2f * t * t;
            }
            transform.localPosition = new Vector3(0f, StageView.RailHeight, z);
            transform.localScale = Vector3.one * Mathf.Clamp01((startZ + 0.6f - Mathf.Abs(z)) * 3f);
        }
    }

    /// <summary>
    /// A small alien in a wobbling flying saucer, out of the gate and waving for help.
    /// Raise a hand to wave it in to land on the deck.
    /// </summary>
    public sealed class AlienActor : EventActor
    {
        Transform _arm;
        Transform _saucer;

        public static AlienActor Create(Transform stage, ActiveEvent e)
        {
            AlienActor a = Make<AlienActor>(stage, "Alien", e);
            a.transform.localPosition = StageView.AlienGate;
            a.transform.localEulerAngles = new Vector3(0f, 225f, 0f);
            Build.Part(PrimitiveType.Sphere, "Body", a.transform, "Copper", Vector3.zero, new Vector3(0.46f, 0.42f, 0.44f));
            Build.Part(PrimitiveType.Sphere, "Belly", a.transform, "CopperDark", new Vector3(0f, -0.07f, 0.08f), new Vector3(0.34f, 0.26f, 0.32f));
            Build.Part(PrimitiveType.Sphere, "EyeL", a.transform, "Glow", new Vector3(-0.09f, 0.06f, 0.19f), new Vector3(0.12f, 0.15f, 0.06f));
            Build.Part(PrimitiveType.Sphere, "EyeR", a.transform, "Glow", new Vector3(0.09f, 0.06f, 0.19f), new Vector3(0.12f, 0.15f, 0.06f));
            Build.Part(PrimitiveType.Cylinder, "Stalk", a.transform, "CopperDark", new Vector3(0f, 0.27f, 0f), new Vector3(0.03f, 0.08f, 0.03f));
            Build.Part(PrimitiveType.Sphere, "StalkTip", a.transform, "Glow", new Vector3(0f, 0.37f, 0f), Vector3.one * 0.09f);
            a._saucer = Build.Model("Ufo", a.transform, new Vector3(0f, -0.26f, 0f), 0.82f);
            a._arm = Build.Group("Arm", a.transform, new Vector3(0.2f, 0.02f, 0f));
            Build.Part(PrimitiveType.Capsule, "ArmMesh", a._arm, "Copper", new Vector3(0.1f, 0.08f, 0f), new Vector3(0.08f, 0.12f, 0.08f), new Vector3(0f, 0f, -50f));
            return a;
        }

        public override void Tick(double now)
        {
            float bob = Mathf.Sin((float)now * 4f) * 0.07f;
            _arm.localEulerAngles = new Vector3(0f, 0f, Mathf.Sin((float)now * 11f) * 28f);
            // The saucer spins, and wobbles until it has been waved in.
            _saucer.Rotate(0f, 140f * Time.deltaTime, 0f, Space.Self);
            float wobble = Resolved && Success ? 0f : 9f;
            transform.localEulerAngles = new Vector3(Mathf.Sin((float)now * 6f) * wobble, 225f, Mathf.Cos((float)now * 5f) * wobble);
            if (!Resolved)
            {
                float k = Mathf.Clamp01((float)((now - Event.StartTime) / 0.7));
                k = k * k * (3f - 2f * k);
                transform.localPosition = Vector3.Lerp(StageView.AlienGate, StageView.AlienHover, k) + Vector3.up * bob;
                transform.localScale = Vector3.one * Mathf.Lerp(0.4f, 1f, k);
            }
            else
            {
                float t = Mathf.Clamp01((float)(now - ResolvedAt) / 1.2f);
                if (Success)
                {
                    // A happy hop over to the platform's front corner, where rescued friends gather.
                    Vector3 seat = new Vector3(-2.75f + 0.95f * ((Rescued - 1) % 3), 0.44f, -2.7f);
                    Vector3 p = Vector3.Lerp(ResolvedPos, seat, t);
                    p.y += Mathf.Sin(t * Mathf.PI) * 1.2f;
                    transform.localPosition = p;
                }
                else
                {
                    transform.localPosition = Vector3.Lerp(ResolvedPos, StageView.AlienGate, t) + Vector3.up * bob;
                    transform.localScale = Vector3.one * Mathf.Lerp(1f, 0.3f, t);
                }
            }
        }

        // A rescued alien stays on the platform for the rest of the run.
        public override bool IsGone(double now) { return Resolved && !Success && now - ResolvedAt > 1.3; }
    }

    /// <summary>
    /// The black hole monster: a mirror ball with copper rings and big eyes. It is funny, not scary:
    /// every jump shrinks it, and at the end it turns into stars or yawns and drifts off.
    /// </summary>
    public sealed class MonsterActor : EventActor
    {
        Transform _rings;
        Transform _disc;

        public static MonsterActor Create(Transform stage, ActiveEvent e)
        {
            MonsterActor a = Make<MonsterActor>(stage, "BlackHoleMonster", e);
            a.transform.localPosition = StageView.MonsterSpot;
            a.transform.localEulerAngles = new Vector3(0f, 225f, 0f);
            Build.Part(PrimitiveType.Sphere, "Ball", a.transform, "Chrome", Vector3.zero, Vector3.one * 1.5f);
            foreach (float side in new[] { -1f, 1f })
            {
                Build.Part(PrimitiveType.Sphere, "Eye", a.transform, "Glow", new Vector3(0.26f * side, 0.14f, 0.66f), new Vector3(0.36f, 0.42f, 0.14f));
                Build.Part(PrimitiveType.Sphere, "Pupil", a.transform, "Pencil", new Vector3(0.24f * side, 0.1f, 0.73f), new Vector3(0.15f, 0.18f, 0.06f));
            }
            Build.Part(PrimitiveType.Sphere, "Mouth", a.transform, "Pencil", new Vector3(0f, -0.2f, 0.7f), new Vector3(0.2f, 0.09f, 0.08f));
            // The swirl of dust and light a black hole pulls round itself.
            Transform tilt = Build.Group("DiscTilt", a.transform);
            tilt.localEulerAngles = new Vector3(-24f, 0f, 14f);
            a._disc = Build.Model("BlackHoleDisc", tilt, Vector3.zero, 0.75f);
            foreach (Renderer r in a._disc.GetComponentsInChildren<Renderer>())
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            a._rings = Build.Group("Rings", a.transform);
            LineRenderer r1 = Build.Ring("RingA", a._rings, "CopperLine", 1.05f, 0.07f);
            r1.transform.localEulerAngles = new Vector3(18f, 0f, 8f);
            LineRenderer r2 = Build.Ring("RingB", a._rings, "CopperLine", 1.2f, 0.07f);
            r2.transform.localEulerAngles = new Vector3(-12f, 0f, -16f);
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
            _disc.Rotate(0f, -150f * Time.deltaTime, 0f, Space.Self);

            if (!Resolved)
            {
                transform.localPosition = StageView.MonsterSpot + Vector3.up * bob;
                transform.localScale = Vector3.one * size;
                return;
            }

            float t = (float)(now - ResolvedAt);
            if (Success)
            {
                transform.localScale = Vector3.one * Mathf.Max(0f, size * (1f - t * 3f));
                if (t < Time.deltaTime * 1.5f) Build.Burst(transform.position, Palette.Glow, 60, 5f, 0.18f);
            }
            else
            {
                // A big yawn, then it drifts away.
                float yawn = 1f + Mathf.Sin(Mathf.Clamp01(t / 0.6f) * Mathf.PI) * 0.15f;
                transform.localScale = Vector3.one * size * yawn * Mathf.Clamp01(1.6f - t * 0.8f);
                transform.localPosition = ResolvedPos + new Vector3(0.9f, 1.1f, 0.9f) * Mathf.Max(0f, t - 0.6f);
            }
        }
    }
}
