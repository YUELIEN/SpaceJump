using System.Collections.Generic;
using NUnit.Framework;
using SpaceJump.Game;
using SpaceJump.Motion;
using UnityEngine;

namespace SpaceJump.Tests
{
    public class ScoreKeeperTests
    {
        [Test]
        public void TenJumps_FillEnergy_AndStartBoost()
        {
            var s = new ScoreKeeper(new GameRules());
            for (int i = 0; i < 9; i++) s.OnJump();
            Assert.AreEqual(9, s.Energy);
            Assert.IsFalse(s.IsBoosting);
            s.OnJump();
            Assert.IsTrue(s.IsBoosting);
            Assert.AreEqual(100, s.Score);
        }

        [Test]
        public void Boost_DoublesScore_DoesNotChargeEnergy_ThenResets()
        {
            var s = new ScoreKeeper(new GameRules());
            for (int i = 0; i < 10; i++) s.OnJump();
            int before = s.Score;
            s.OnJump();
            Assert.AreEqual(before + 20, s.Score);
            Assert.AreEqual(10, s.Energy);
            s.Tick(5.1f);
            Assert.IsFalse(s.IsBoosting);
            Assert.AreEqual(0, s.Energy);
        }

        [Test]
        public void Combo_RisesEveryThree_CapsAtThree_ResetsOnFail_WithoutLosingScore()
        {
            var s = new ScoreKeeper(new GameRules());
            Assert.AreEqual(50, s.OnEventSuccess(50));  // combo 1, x1
            Assert.AreEqual(50, s.OnEventSuccess(50));  // combo 2, x1
            Assert.AreEqual(75, s.OnEventSuccess(50));  // combo 3, x1.5
            for (int i = 0; i < 20; i++) s.OnEventSuccess(50);
            Assert.AreEqual(3f, s.ComboMultiplier);
            int score = s.Score;
            s.OnEventFail();
            Assert.AreEqual(0, s.Combo);
            Assert.AreEqual(score, s.Score);
            Assert.AreEqual(1f, s.ComboMultiplier);
        }

        [Test]
        public void ComboAndBoost_Multiply()
        {
            var s = new ScoreKeeper(new GameRules());
            for (int i = 0; i < 10; i++) s.OnJump();    // boost on
            s.OnEventSuccess(50);
            s.OnEventSuccess(50);
            Assert.AreEqual(150, s.OnEventSuccess(50)); // 50 x 1.5 x 2
        }

        [Test]
        public void Stars_FollowCompletionRateAndJumps()
        {
            var rules = new GameRules();
            var s = new ScoreKeeper(rules) { EventsTotal = 20 };
            Assert.AreEqual(1, s.Stars);
            for (int i = 0; i < 10; i++) s.OnEventSuccess(50);
            for (int i = 0; i < rules.star2Jumps - 1; i++) s.OnJump();
            Assert.AreEqual(1, s.Stars, "half the events, but one jump short");
            s.OnJump();
            Assert.AreEqual(2, s.Stars);
            for (int i = 0; i < 6; i++) s.OnEventSuccess(50);
            for (int i = 0; i < rules.star3Jumps - rules.star2Jumps; i++) s.OnJump();
            Assert.AreEqual(3, s.Stars);
        }
    }

    public class LevelRunnerTests
    {
        LevelDefinition _level;
        GameRules _rules;
        ScoreKeeper _score;
        LevelRunner _runner;
        List<ActiveEvent> _resolved;

        void Build(params LevelEventDef[] events)
        {
            _level = ScriptableObject.CreateInstance<LevelDefinition>();
            _level.duration = 60f;
            _level.bpm = 120f;
            _level.events = new List<LevelEventDef>(events);
            _rules = new GameRules { beatLatencyOffset = 0f };
            _score = new ScoreKeeper(_rules);
            _runner = new LevelRunner(_level, _rules, _score);
            _resolved = new List<ActiveEvent>();
            _runner.EventResolved += _resolved.Add;
        }

        [TearDown]
        public void TearDown()
        {
            if (_level != null) Object.DestroyImmediate(_level);
        }

        [Test]
        public void Meteor_JumpInsideWindow_Succeeds()
        {
            Build(new LevelEventDef(1f, LevelEventType.Meteor));
            _runner.Tick(1.0);
            _runner.OnMotion(MotionType.JumpStart, 1.8);
            Assert.AreEqual(1, _resolved.Count);
            Assert.IsTrue(_resolved[0].Success);
            Assert.AreEqual(50, _score.Score);
        }

        [Test]
        public void Meteor_JumpTooEarly_DoesNotCount_ButALaterJumpDoes()
        {
            Build(new LevelEventDef(1f, LevelEventType.Meteor));
            _runner.Tick(1.0);
            _runner.OnMotion(MotionType.JumpStart, 1.2);
            Assert.AreEqual(0, _resolved.Count);
            _runner.OnMotion(MotionType.JumpStart, 2.0);
            Assert.IsTrue(_resolved[0].Success);
        }

        [Test]
        public void Meteor_NoJump_FailsAfterWindow_AndResetsCombo()
        {
            Build(new LevelEventDef(1f, LevelEventType.Meteor));
            _runner.Tick(1.0);
            _runner.Tick(2.3);
            Assert.AreEqual(1, _resolved.Count);
            Assert.IsFalse(_resolved[0].Success);
            Assert.AreEqual(0, _score.Combo);
        }

        [Test]
        public void Satellite_NoJumpWhileItGoesOver_Succeeds()
        {
            Build(new LevelEventDef(1f, LevelEventType.Satellite));
            _runner.Tick(1.0);
            ActiveEvent satellite = _runner.Active[0];
            // A jump in the warning does no harm, and one just as it arrives is forgiven.
            _runner.OnMotion(MotionType.JumpStart, satellite.WindowStart - 0.5);
            _runner.OnMotion(MotionType.JumpStart, satellite.WindowStart + _rules.stopGrace - 0.05);
            Assert.AreEqual(0, _resolved.Count);
            _runner.Tick(satellite.WindowEnd - 0.1);
            Assert.AreEqual(0, _resolved.Count, "the satellite is still overhead");
            _runner.Tick(satellite.WindowEnd + 0.05);
            Assert.IsTrue(_resolved[0].Success);
            Assert.AreEqual(_rules.scoreSatellite, _score.Score);
        }

        [Test]
        public void Satellite_AJumpUnderIt_Fails()
        {
            Build(new LevelEventDef(1f, LevelEventType.Satellite));
            _runner.Tick(1.0);
            ActiveEvent satellite = _runner.Active[0];
            _runner.Tick(satellite.WindowStart + 0.8);
            _runner.OnMotion(MotionType.JumpStart, satellite.WindowStart + 0.8);
            Assert.AreEqual(1, _resolved.Count);
            Assert.IsFalse(_resolved[0].Success);
        }

        [Test]
        public void Alien_ARunOfJumps_Succeeds_AndABreakStartsItAgain()
        {
            Build(new LevelEventDef(1f, LevelEventType.Alien));
            _rules.energyMax = 100;
            int broken = 0;
            _runner.RunBroken += e => broken++;
            _runner.Tick(1.0);
            ActiveEvent alien = _runner.Active[0];
            Assert.AreEqual(_rules.alienJumps, alien.Target);
            // Three jumps, then a trip on the rope: too long before the next.
            double t = 1.2;
            for (int i = 0; i < 3; i++, t += 0.5)
            {
                _runner.Tick(t);
                _runner.OnMotion(MotionType.JumpLand, t);
            }
            Assert.AreEqual(3, alien.Progress);
            t += _rules.runGap - 0.3;
            _runner.Tick(t);
            Assert.AreEqual(0, alien.Progress);
            Assert.AreEqual(1, broken);
            for (int i = 0; i < _rules.alienJumps; i++, t += 0.5)
            {
                Assert.AreEqual(0, _resolved.Count);
                _runner.Tick(t);
                _runner.OnMotion(MotionType.JumpLand, t);
            }
            Assert.IsTrue(_resolved[0].Success);
            Assert.AreEqual((3 + _rules.alienJumps) * _rules.scoreJump + _rules.scoreAlien, _score.Score);
        }

        [Test]
        public void Alien_NoRunLongEnough_Fails()
        {
            Build(new LevelEventDef(1f, LevelEventType.Alien));
            _runner.Tick(1.0);
            ActiveEvent alien = _runner.Active[0];
            // Jumping, but slowly: every jump is the start of a new run.
            for (double t = 1.2; t < alien.WindowEnd; t += _rules.runGap + 0.2)
            {
                _runner.Tick(t);
                _runner.OnMotion(MotionType.JumpLand, t);
            }
            _runner.Tick(alien.WindowEnd + 0.1);
            Assert.AreEqual(1, _resolved.Count);
            Assert.IsFalse(_resolved[0].Success);
        }

        [Test]
        public void BeatGroup_HittingEveryBeat_Succeeds()
        {
            Build(new LevelEventDef(1f, LevelEventType.BeatGroup));
            _rules.energyMax = 100; // keep the boost out of this score check
            _runner.Tick(1.0);
            ActiveEvent group = _runner.Active[0];
            int n = _rules.beatGroupBeats;
            Assert.AreEqual(n, group.BeatHit.Length);
            Assert.AreEqual(_rules.beatEvery * _level.BeatInterval, group.BeatInterval, 1e-9);
            double first = group.FirstBeatTime, interval = group.BeatInterval;
            for (int i = 0; i < n; i++)
            {
                // Taking off on the beat is the hit; the landing a moment later only counts as a jump.
                double beat = first + i * interval;
                _runner.Tick(beat);
                _runner.OnMotion(MotionType.JumpStart, beat + 0.05);
                _runner.OnMotion(MotionType.JumpLand, beat + 0.3);
            }
            _runner.Tick(group.WindowEnd + 0.1);
            Assert.AreEqual(n, group.BeatsHit);
            Assert.IsTrue(_resolved[0].Success);
            Assert.AreEqual(n * (_rules.scoreJump + _rules.scoreBeat), _score.Score);
        }

        [Test]
        public void BeatGroup_EachTakeOffBelongsToOneOnly()
        {
            Build(new LevelEventDef(1f, LevelEventType.BeatGroup));
            _level.bpm = 128f;
            _runner.Tick(1.0);
            ActiveEvent group = _runner.Active[0];
            double beat = group.FirstBeatTime + group.BeatInterval;
            _runner.Tick(beat);
            _runner.OnMotion(MotionType.JumpStart, beat + 0.05);
            _runner.OnMotion(MotionType.JumpStart, beat + 0.07);
            Assert.AreEqual(1, group.BeatsHit);
            Assert.IsTrue(group.BeatHit[1]);
        }

        // Skip at one's own speed from the start of the level until the group is over.
        ActiveEvent SkipThroughGroup(double from, System.Func<int, double> gap, System.Func<double, bool> resting = null)
        {
            ActiveEvent group = null;
            double t = from;
            for (int i = 0; t < 40 && _resolved.Count == 0; i++)
            {
                _runner.Tick(t);
                if (group == null && _runner.Active.Count > 0) group = _runner.Active[0];
                if (resting == null || !resting(t))
                {
                    _runner.OnMotion(MotionType.JumpStart, t);
                    _runner.OnMotion(MotionType.JumpLand, t + 0.2);
                }
                t += gap(i);
            }
            return group;
        }

        [Test]
        public void BeatGroup_ComesAtTheSkippersOwnSpeed_FasterThanTheMusic()
        {
            Build(new LevelEventDef(5f, LevelEventType.BeatGroup));   // the music: one beat every 0.5 s
            ActiveEvent group = SkipThroughGroup(0.13, i => 0.43);
            Assert.AreEqual(0.43, group.BeatInterval, 0.01);
            Assert.AreEqual(group.BeatHit.Length, group.Beats);
            Assert.AreEqual(group.Beats, group.BeatsHit, "a steady skipper hits every one, whatever the music");
            Assert.IsTrue(group.Success);
        }

        [Test]
        public void BeatGroup_ASlowSkipperGetsFewer_AndItIsOverInTime()
        {
            Build(new LevelEventDef(5f, LevelEventType.BeatGroup));
            ActiveEvent group = SkipThroughGroup(0.2, i => 0.7);
            Assert.AreEqual(0.7, group.BeatInterval, 0.01);
            Assert.That(group.Beats, Is.InRange(9, group.BeatHit.Length - 1));
            Assert.AreEqual(group.Beats, group.BeatsHit);
            Assert.IsTrue(group.Success);
            Assert.LessOrEqual(_runner.LastResolveTime, group.BeatDeadline + _rules.beatTolerance + 0.71);
            // And never later than a group to the music with nobody skipping, by more than the slack.
            double toTheMusic = 5.0 + (_rules.beatLeadIn + group.BeatHit.Length - 1 + _rules.beatSlack) * _level.BeatInterval;
            Assert.AreEqual(toTheMusic, group.BeatDeadline, 1e-6);
        }

        [Test]
        public void BeatGroup_SpeedNotQuiteSteady_StillHits()
        {
            Build(new LevelEventDef(5f, LevelEventType.BeatGroup));
            // As a rope reports it: the gaps come out a little long and a little short in turn.
            double[] jitter = { 0.06, -0.05, 0.02, -0.07, 0.04, 0.0, -0.03, 0.05 };
            ActiveEvent group = SkipThroughGroup(0.1, i => 0.47 + jitter[i % jitter.Length]);
            Assert.GreaterOrEqual(group.BeatsHit, group.Beats - 1);
            Assert.IsTrue(group.Success);
        }

        [Test]
        public void BeatGroup_ATripCostsOnlyWhatWentByMeanwhile()
        {
            Build(new LevelEventDef(5f, LevelEventType.BeatGroup));
            // Tripped on the rope for a second and a half in the middle, then on again out of step.
            ActiveEvent group = SkipThroughGroup(0.25, i => 0.5, t => t > 9.0 && t < 10.6);
            Assert.That(group.BeatsHit, Is.InRange(group.Beats - 5, group.Beats - 2));
            Assert.IsTrue(group.Success);
        }

        [Test]
        public void BeatGroup_UnevenJumping_Fails()
        {
            Build(new LevelEventDef(5f, LevelEventType.BeatGroup));
            ActiveEvent group = SkipThroughGroup(0.2, i => i % 2 == 0 ? 0.3 : 0.75);
            Assert.LessOrEqual(group.BeatsHit, 3);
            Assert.IsFalse(group.Success);
        }

        [Test]
        public void BeatGroup_NobodySkipping_ComesToTheMusic_AndFails()
        {
            Build(new LevelEventDef(5f, LevelEventType.BeatGroup));
            _runner.Tick(5.0);
            ActiveEvent group = _runner.Active[0];
            Assert.AreEqual(_level.BeatInterval, group.BeatInterval, 1e-9);
            Assert.AreEqual(5.0 + _rules.beatLeadIn * _level.BeatInterval, group.FirstBeatTime, 1e-9);
            Assert.AreEqual(group.BeatHit.Length, group.Beats);
            _runner.Tick(group.WindowEnd + 0.1);
            Assert.IsFalse(_resolved[0].Success);
        }

        [Test]
        public void Monster_TakesTheJumpsItsEventAsksFor()
        {
            Build(new LevelEventDef(1f, LevelEventType.BlackHoleMonster, 36), new LevelEventDef(40f, LevelEventType.BlackHoleMonster));
            _runner.Tick(1.0);
            Assert.AreEqual(36, _runner.Active[0].Target);
            _runner.Tick(30.0);
            _runner.Tick(40.0);
            Assert.AreEqual(1, _runner.Active.Count);
            Assert.AreEqual(_rules.monsterTarget, _runner.Active[0].Target);
        }

        [Test]
        public void Levels_OpenOneAfterAnother()
        {
            var done = new HashSet<string>();
            Assert.IsTrue(LevelDefinition.IsOpen("moon", done.Contains));
            Assert.IsFalse(LevelDefinition.IsOpen("mars", done.Contains));
            done.Add("moon");
            Assert.IsTrue(LevelDefinition.IsOpen("mars", done.Contains));
            Assert.IsFalse(LevelDefinition.IsOpen("saturn", done.Contains));
            Assert.IsFalse(LevelDefinition.IsOpen("blackhole", done.Contains));
            done.Add("mars");
            done.Add("saturn");
            Assert.IsTrue(LevelDefinition.IsOpen("blackhole", done.Contains));
            Assert.IsFalse(LevelDefinition.IsOpen("nowhere", done.Contains));
            Assert.AreEqual("mars", LevelDefinition.NextOf("moon"));
            Assert.AreEqual("blackhole", LevelDefinition.NextOf("saturn"));
            Assert.IsNull(LevelDefinition.NextOf("blackhole"));
        }

        // Every level in the catalogue, played by nobody: its events come in time order, one at a
        // time with a breath between them, and the last is over well before the clock runs out,
        // which leaves room for the landing.
        [TestCase("moon")]
        [TestCase("mars")]
        [TestCase("saturn")]
        [TestCase("blackhole")]
        public void Level_EventsComeOneAtATime_AndEndBeforeTheClock(string id)
        {
            LevelDefinition level = LevelDefinition.Create(id);
            try
            {
                Assert.AreEqual(id, level.levelId);
                Assert.AreEqual(id, level.Info.Id);
                Assert.That(level.bpm, Is.InRange(100f, 130f), "the music keeps to the speed children skip at");
                Assert.GreaterOrEqual(level.events.Count, 12);
                Assert.That(level.duration, Is.InRange(140f, 165f), "about two and a half minutes");
                // The breather: in the middle part of the level, and nothing comes during it.
                Assert.That(level.restAt, Is.InRange(level.duration * 0.35f, level.duration * 0.6f));
                Assert.GreaterOrEqual(level.restSeconds, 8f);
                // Each of the later three has one kind of event only it has; the Moon has none of them.
                var special = new Dictionary<string, LevelEventType>
                {
                    { "mars", LevelEventType.Sandstorm }, { "saturn", LevelEventType.RingDive }, { "blackhole", LevelEventType.Sprint },
                };
                foreach (KeyValuePair<string, LevelEventType> pair in special)
                {
                    int count = level.events.FindAll(x => x.type == pair.Value).Count;
                    if (pair.Key == id) Assert.GreaterOrEqual(count, 2, id + " has its own event at least twice");
                    else Assert.AreEqual(0, count, id + " has no " + pair.Value);
                }
                Assert.AreEqual(LevelEventType.BlackHoleMonster, level.events[level.events.Count - 1].type);
                for (int i = 1; i < level.events.Count; i++) Assert.Greater(level.events[i].time, level.events[i - 1].time);

                var rules = new GameRules();
                var runner = new LevelRunner(level, rules, new ScoreKeeper(rules));
                int started = 0;
                double lastEnd = -10;
                runner.EventStarted += e =>
                {
                    started++;
                    Assert.AreEqual(1, runner.Active.Count, "event " + e.Index + " (" + e.Type + ") starts while another is going");
                    Assert.GreaterOrEqual(e.StartTime - lastEnd, 1.0, "event " + e.Index + " (" + e.Type + ") follows too closely");
                    if (e.Type == LevelEventType.BlackHoleMonster)
                    {
                        // A monster is beaten by skipping at an ordinary speed, with time to spare.
                        double perMinute = e.Target / (e.WindowEnd - e.WindowStart) * 60.0;
                        Assert.That(perMinute, Is.InRange(80.0, 110.0), "monster asks for " + perMinute + " jumps a minute");
                    }
                };
                runner.EventResolved += e => lastEnd = runner.LastResolveTime;
                for (double t = 0; t <= level.duration - 5.0; t += 0.05)
                {
                    runner.Tick(t);
                    if (level.IsResting(t)) Assert.AreEqual(0, runner.Active.Count, "something is going on in the breather, at " + t);
                    // And a moment to get ready again after it.
                    if (level.IsResting(t - 1.5)) Assert.AreEqual(0, runner.Active.Count, "an event starts right after the breather, at " + t);
                }
                Assert.AreEqual(level.events.Count, started);
                Assert.IsTrue(runner.AllEventsDone, "the last event is still going 5 seconds before the clock runs out");
                Assert.IsFalse(runner.IsFinished);
            }
            finally
            {
                Object.DestroyImmediate(level);
            }
        }

        [Test]
        public void LastEventOver_IsKnown_AndTheLevelCanBeEndedEarly()
        {
            Build(new LevelEventDef(1f, LevelEventType.Meteor));
            _runner.Tick(0.5);
            Assert.IsFalse(_runner.AllEventsDone);
            _runner.Tick(1.0);
            Assert.IsFalse(_runner.AllEventsDone);
            _runner.OnMotion(MotionType.JumpStart, 1.8);
            _runner.Tick(2.5);
            Assert.IsTrue(_runner.AllEventsDone);
            Assert.AreEqual(1.0, _runner.LastResolveTime, 1e-9); // resolved on the motion, stamped with the last tick
            Assert.IsFalse(_runner.IsFinished);
            _runner.Finish();
            Assert.IsTrue(_runner.IsFinished);
        }

        [Test]
        public void BeatGroup_LandingOnTheBeat_IsNotAHit()
        {
            Build(new LevelEventDef(1f, LevelEventType.BeatGroup));
            _runner.Tick(1.0);
            ActiveEvent group = _runner.Active[0];
            double beat = group.FirstBeatTime;
            _runner.Tick(beat);
            // Off the ground half a beat early, down again exactly on the beat.
            _runner.OnMotion(MotionType.JumpStart, beat - 0.5 * group.BeatInterval);
            _runner.OnMotion(MotionType.JumpLand, beat);
            Assert.AreEqual(0, group.BeatsHit);
        }

        [Test]
        public void Monster_ThirtyJumpsInTime_Succeeds()
        {
            Build(new LevelEventDef(1f, LevelEventType.BlackHoleMonster));
            _runner.Tick(1.0);
            for (int i = 0; i < 30; i++)
            {
                double t = 1.5 + i * 0.5;
                _runner.Tick(t);
                _runner.OnMotion(MotionType.JumpLand, t);
            }
            Assert.IsTrue(_resolved[0].Success);
        }

        [Test]
        public void Monster_TooFewJumps_Fails()
        {
            Build(new LevelEventDef(1f, LevelEventType.BlackHoleMonster));
            _runner.Tick(1.0);
            for (int i = 0; i < 10; i++) _runner.OnMotion(MotionType.JumpLand, 2.0 + i);
            _runner.Tick(21.5);
            Assert.IsFalse(_resolved[0].Success);
        }

        [Test]
        public void Level_FinishesAtDuration_WithNoActiveEvents()
        {
            Build(new LevelEventDef(1f, LevelEventType.Meteor));
            bool finished = false;
            _runner.Finished += () => finished = true;
            _runner.Tick(1.0);
            _runner.Tick(30.0);
            Assert.IsFalse(finished);
            _runner.Tick(60.1);
            Assert.IsTrue(finished);
        }

        [Test]
        public void Sandstorm_StandingStill_Succeeds_AndAJumpStartsTheWaitAgain()
        {
            Build(new LevelEventDef(1f, LevelEventType.Sandstorm));
            int broken = 0;
            _runner.StillBroken += e => broken++;
            _runner.Tick(1.0);
            ActiveEvent storm = _runner.Active[0];
            double open = storm.WindowStart;
            // A jump in the warning does no harm.
            _runner.OnMotion(MotionType.JumpLand, open - 0.5);
            _runner.Tick(open + 2.0);
            Assert.AreEqual(2.0, storm.Held, 1e-6);
            // A jump two seconds in: back to nothing.
            _runner.OnMotion(MotionType.JumpStart, open + 2.0);
            Assert.AreEqual(1, broken);
            _runner.Tick(open + 3.5);
            Assert.AreEqual(0, _resolved.Count, "three seconds from the warning, but only one and a half since the jump");
            _runner.Tick(open + 2.0 + _rules.stillSeconds);
            Assert.IsTrue(_resolved[0].Success);
            Assert.AreEqual(_rules.scoreJump + _rules.scoreSandstorm, _score.Score, "the jump in the warning, and the storm");
        }

        [Test]
        public void Sandstorm_JumpingAllTheWayThrough_Fails()
        {
            Build(new LevelEventDef(1f, LevelEventType.Sandstorm));
            _runner.Tick(1.0);
            ActiveEvent storm = _runner.Active[0];
            for (double t = storm.WindowStart; t <= storm.WindowEnd + 0.2; t += 0.5)
            {
                _runner.Tick(t);
                _runner.OnMotion(MotionType.JumpStart, t);
                _runner.OnMotion(MotionType.JumpLand, t + 0.3);
            }
            _runner.Tick(storm.WindowEnd + 0.3);
            Assert.AreEqual(1, _resolved.Count);
            Assert.IsFalse(_resolved[0].Success);
        }

        [Test]
        public void Ring_ARunOfJumps_SkipsOverIt_AndJumpsInTheWarningDoNotCount()
        {
            Build(new LevelEventDef(1f, LevelEventType.RingDive));
            _rules.energyMax = 100;
            _runner.Tick(1.0);
            ActiveEvent ring = _runner.Active[0];
            Assert.AreEqual(_rules.ringJumps, ring.Target);
            _runner.OnMotion(MotionType.JumpLand, ring.WindowStart - 0.3);
            Assert.AreEqual(0, ring.Progress);
            double t = ring.WindowStart + 0.2;
            for (int i = 0; i < _rules.ringJumps; i++, t += 0.55)
            {
                Assert.AreEqual(0, _resolved.Count);
                _runner.Tick(t);
                _runner.OnMotion(MotionType.JumpLand, t);
            }
            Assert.IsTrue(_resolved[0].Success);
            Assert.AreEqual((_rules.ringJumps + 1) * _rules.scoreJump + _rules.scoreRingDive, _score.Score);
        }

        [Test]
        public void Ring_TrippingEveryThirdJump_Fails()
        {
            Build(new LevelEventDef(1f, LevelEventType.RingDive));
            int broken = 0;
            _runner.RunBroken += e => broken++;
            _runner.Tick(1.0);
            ActiveEvent ring = _runner.Active[0];
            double t = ring.WindowStart;
            while (t < ring.WindowEnd)
            {
                for (int i = 0; i < 3 && t < ring.WindowEnd; i++, t += 0.5)
                {
                    _runner.Tick(t);
                    _runner.OnMotion(MotionType.JumpLand, t);
                }
                t += _rules.runGap;
                _runner.Tick(t);
            }
            _runner.Tick(ring.WindowEnd + 0.1);
            Assert.GreaterOrEqual(broken, 2);
            Assert.AreEqual(1, _resolved.Count);
            Assert.IsFalse(_resolved[0].Success);
        }

        [Test]
        public void Sprint_EnoughJumpsInItsSeconds_BurstsTheLock()
        {
            Build(new LevelEventDef(1f, LevelEventType.Sprint));
            _rules.energyMax = 100;
            _runner.Tick(1.0);
            ActiveEvent sprint = _runner.Active[0];
            // Nobody has skipped yet: it asks for what 110 a minute gives.
            Assert.AreEqual(10, sprint.Target);
            Assert.AreEqual(sprint.WindowStart + _rules.sprintSeconds, sprint.WindowEnd, 1e-9);
            // A jump before it opens does not count.
            _runner.OnMotion(MotionType.JumpLand, sprint.WindowStart - 0.2);
            Assert.AreEqual(0, sprint.Progress);
            double t = sprint.WindowStart + 0.3;
            for (int i = 0; i < sprint.Target; i++, t += 0.5)
            {
                Assert.AreEqual(0, _resolved.Count);
                _runner.Tick(t);
                _runner.OnMotion(MotionType.JumpLand, t);
            }
            Assert.IsTrue(_resolved[0].Success);
            Assert.AreEqual((sprint.Target + 1) * _rules.scoreJump + _rules.scoreSprint, _score.Score);
        }

        [Test]
        public void Sprint_TooSlow_Fails()
        {
            Build(new LevelEventDef(1f, LevelEventType.Sprint));
            _runner.Tick(1.0);
            ActiveEvent sprint = _runner.Active[0];
            for (double t = sprint.WindowStart + 0.3; t < sprint.WindowEnd; t += 0.9)
            {
                _runner.Tick(t);
                _runner.OnMotion(MotionType.JumpLand, t);
            }
            _runner.Tick(sprint.WindowEnd + 0.1);
            Assert.That(_resolved[0].Progress, Is.InRange(5, sprint.Target - 1));
            Assert.IsFalse(_resolved[0].Success);
        }

        // How many jumps a sprint asks of somebody who has been skipping at that speed.
        int SprintTargetFor(double gap)
        {
            Build(new LevelEventDef(8f, LevelEventType.Sprint));
            for (double t = 0.2; t < 8.0; t += gap)
            {
                _runner.Tick(t);
                _runner.OnMotion(MotionType.JumpStart, t);
                _runner.OnMotion(MotionType.JumpLand, t + 0.2);
            }
            _runner.Tick(8.0);
            int target = _runner.Active[0].Target;
            Object.DestroyImmediate(_level);
            _level = null;
            return target;
        }

        [Test]
        public void Sprint_AsksALittleMoreThanTheSkippersUsualSpeedGives()
        {
            Assert.AreEqual(12, SprintTargetFor(0.47));   // 128 a minute: 12.8 in six seconds
            Assert.AreEqual(9, SprintTargetFor(0.63));    // 95 a minute: 9.5
            Assert.AreEqual(_rules.sprintJumpsMax, SprintTargetFor(0.33));
            Assert.AreEqual(_rules.sprintJumpsMin, SprintTargetFor(0.8));
        }

        [Test]
        public void Sprint_GoingFlatOut_DoesNotRaiseWhatTheNextOneAsks()
        {
            Build(new LevelEventDef(6f, LevelEventType.Sprint), new LevelEventDef(16f, LevelEventType.Sprint));
            var targets = new List<int>();
            _runner.EventStarted += e => targets.Add(e.Target);
            double t = 0.2;
            while (t < 24)
            {
                _runner.Tick(t);
                _runner.OnMotion(MotionType.JumpStart, t);
                _runner.OnMotion(MotionType.JumpLand, t + 0.15);
                // Half a second apart as a rule, and as fast as can be while a lock is up.
                bool flatOut = _runner.Active.Count > 0 && t >= _runner.Active[0].WindowStart;
                t += flatOut ? 0.38 : 0.5;
            }
            Assert.AreEqual(2, targets.Count);
            Assert.AreEqual(11, targets[0]);
            Assert.AreEqual(targets[0], targets[1]);
            Assert.AreEqual(2, _resolved.FindAll(e => e.Success).Count);
        }

        [Test]
        public void EachEvent_KnowsHowManyOfItsKindCameBefore()
        {
            Build(new LevelEventDef(1f, LevelEventType.Alien), new LevelEventDef(6f, LevelEventType.Meteor), new LevelEventDef(10f, LevelEventType.Alien));
            var ordinals = new List<int>();
            _runner.EventStarted += e => ordinals.Add(e.Ordinal);
            for (double t = 0; t < 15; t += 0.5) _runner.Tick(t);
            CollectionAssert.AreEqual(new[] { 0, 0, 1 }, ordinals);
        }

        // ── The endless trip ─────────────────────────────────────────────

        void BuildEndless(int seed = 7)
        {
            _level = LevelDefinition.CreateEndless();
            _rules = new GameRules { beatLatencyOffset = 0f };
            _score = new ScoreKeeper(_rules);
            _runner = new LevelRunner(_level, _rules, _score, seed);
            _resolved = new List<ActiveEvent>();
            _runner.EventResolved += _resolved.Add;
        }

        [Test]
        public void Endless_OpensOnlyWhenEveryPlaceHasBeenVisited()
        {
            var done = new HashSet<string>();
            foreach (LevelInfo info in LevelDefinition.Catalogue)
            {
                Assert.IsFalse(LevelDefinition.IsOpen(LevelDefinition.EndlessId, done.Contains), "before " + info.Id);
                done.Add(info.Id);
            }
            Assert.IsTrue(LevelDefinition.IsOpen(LevelDefinition.EndlessId, done.Contains));
            Assert.AreEqual("無盡宇宙", LevelDefinition.InfoOf(LevelDefinition.EndlessId).Title);
            foreach (LevelInfo info in LevelDefinition.Catalogue) Assert.AreNotEqual(LevelDefinition.EndlessId, info.Id);
        }

        [Test]
        public void EndlessWaves_OneThingAtATime_EachPlaceInTurn_AndHarderAsTheyGo()
        {
            var rules = new GameRules();
            var random = new System.Random(3);
            float start = EndlessWaves.FirstStart;
            for (int i = 0; i < 12; i++)
            {
                EndlessWave wave = EndlessWaves.Build(i, start, 120f, rules, random);
                Assert.AreEqual(EndlessWaves.Themes[i % 4], wave.Theme);
                float freeAt = wave.Start - 0.001f;
                int same = 0;
                for (int k = 0; k < wave.Events.Count; k++)
                {
                    LevelEventDef e = wave.Events[k];
                    Assert.GreaterOrEqual(e.time, freeAt, "wave " + i + " event " + k + " comes before the one before it is over");
                    freeAt = e.time + EndlessWaves.Length(e.type, rules, 120f) + 1f;
                    Assert.AreEqual(wave.Theme, e.theme);
                    same = k > 0 && e.type == wave.Events[k - 1].type ? same + 1 : 1;
                    if (wave.Theme != "moon") Assert.LessOrEqual(same, 2, "three the same running in wave " + i);
                }
                // Its own thing, its monster last, and a breather before the next.
                LevelEventType own = wave.Theme == "mars" ? LevelEventType.Sandstorm : wave.Theme == "saturn" ? LevelEventType.RingDive
                    : wave.Theme == "blackhole" ? LevelEventType.Sprint : LevelEventType.Meteor;
                Assert.IsTrue(wave.Events.Exists(e => e.type == own));
                LevelEventDef last = wave.Events[wave.Events.Count - 1];
                Assert.AreEqual(LevelEventType.BlackHoleMonster, last.type);
                Assert.AreEqual(EndlessWaves.MonsterJumps(i, rules), last.amount);
                Assert.LessOrEqual(last.amount, 36, "more than a child skips in twenty seconds");
                Assert.GreaterOrEqual(wave.RestAt, last.time + rules.monsterSeconds);
                Assert.GreaterOrEqual(wave.End, wave.RestAt + EndlessWaves.RestSeconds + 1f);
                Assert.Less(wave.End - wave.Start, 110f, "a wave is a short level");
                start = wave.End;
            }
            Assert.Greater(EndlessWaves.Gap(0, rules), EndlessWaves.Gap(4, rules));
            Assert.AreEqual(rules.endlessGapMin, EndlessWaves.Gap(50, rules));
            Assert.Greater(EndlessWaves.MonsterJumps(3, rules), EndlessWaves.MonsterJumps(0, rules));
        }

        [Test]
        public void Endless_MissesCostTheBattery_AndTheLastCellEndsTheTrip()
        {
            BuildEndless();
            var lost = new List<bool>();
            _runner.LivesChanged += lost.Add;
            int waves = 0;
            _runner.WaveStarted += w => waves = w;
            Assert.AreEqual(_rules.endlessLives, _runner.Lives);
            // A player who does the one wrong thing: jumps under every satellite, and nothing else.
            double t = 0;
            for (; t < 120 && !_runner.IsOver; t += 0.1)
            {
                _runner.Tick(t);
                for (int i = _runner.Active.Count - 1; i >= 0; i--)
                {
                    ActiveEvent e = _runner.Active[i];
                    if (e.Type == LevelEventType.Satellite && t >= e.WindowStart + _rules.stopGrace + 0.1) _runner.OnMotion(MotionType.JumpStart, t);
                }
            }
            Assert.IsTrue(_runner.IsOver);
            Assert.AreEqual(0, _runner.Lives);
            Assert.AreEqual(1, waves);
            Assert.AreEqual(_rules.endlessLives, _resolved.Count);
            CollectionAssert.AreEqual(new[] { true, true, true }, lost);
            Assert.IsTrue(_runner.AllEventsDone, "nothing more comes once the battery is flat");
            Assert.AreEqual(_rules.endlessLives, _score.EventsTotal);
            for (double more = t; more < t + 60; more += 0.5) _runner.Tick(more);
            Assert.AreEqual(_rules.endlessLives, _resolved.Count);
            Assert.IsFalse(_level.IsResting(t + 30));
            Assert.IsFalse(_runner.IsFinished, "the landing ends it, not the clock");
        }

        [Test]
        public void Endless_GoesOnWaveAfterWave_WithABreather_AndACellBackForEachWaveCleared()
        {
            BuildEndless();
            // A player who does everything asked, and misses one meteor along the way.
            ActiveEvent letGo = null;
            var themes = new List<string>();
            var monsters = new List<int>();
            _runner.EventStarted += e =>
            {
                if (e.Type == LevelEventType.BlackHoleMonster) { themes.Add(e.Theme); monsters.Add(e.Ordinal); }
            };
            double t = 0;
            double lastJump = -10;
            int restsSeen = 0;
            bool resting = false;
            for (; t < 420; t += 0.05)
            {
                _runner.Tick(t);
                Assert.LessOrEqual(_runner.Active.Count, 1, "two things at once at " + t);
                bool now = _level.IsResting(t);
                if (now && !resting)
                {
                    restsSeen++;
                    Assert.AreEqual(0, _runner.Active.Count, "something is still going on in the breather");
                    Assert.AreEqual(EndlessWaves.RestSeconds, _level.RestLeft(t), 0.1);
                }
                resting = now;
                for (int i = _runner.Active.Count - 1; i >= 0; i--)
                {
                    ActiveEvent e = _runner.Active[i];
                    if (t < e.WindowStart) continue;
                    switch (e.Type)
                    {
                        case LevelEventType.Meteor:
                            if (letGo == null) letGo = e;
                            if (e == letGo) break;
                            _runner.OnMotion(MotionType.JumpStart, t);
                            break;
                        case LevelEventType.Satellite: break;   // stand, and it goes over
                        case LevelEventType.Alien:
                        case LevelEventType.RingDive:
                            if (t - lastJump < 0.5) break;
                            lastJump = t;
                            _runner.OnMotion(MotionType.JumpLand, t);
                            break;
                        case LevelEventType.BeatGroup:
                            for (int b = 0; b < e.BeatHit.Length; b++)
                                if (!e.BeatHit[b] && System.Math.Abs(t - (e.FirstBeatTime + b * e.BeatInterval)) < 0.03) _runner.OnMotion(MotionType.JumpStart, t);
                            break;
                        case LevelEventType.BlackHoleMonster: _runner.OnMotion(MotionType.JumpLand, t); break;
                        case LevelEventType.Sprint:
                            if (t - lastJump < 0.4) break;
                            lastJump = t;
                            _runner.OnMotion(MotionType.JumpLand, t);
                            break;
                    }
                }
            }
            Assert.IsFalse(_runner.IsOver);
            Assert.IsFalse(_runner.AllEventsDone, "the endless trip is never done while the battery lasts");
            Assert.GreaterOrEqual(_runner.WavesCleared, 4);
            Assert.AreEqual(_runner.WavesCleared, restsSeen);
            Assert.AreEqual(1, _resolved.FindAll(e => !e.Success).Count, "only the one meteor let go was missed");
            Assert.AreEqual(_rules.endlessLives, _runner.Lives, "the cell lost in the first wave came back when it was cleared");
            // Each place in turn, and the black hole's first monster the first time round.
            CollectionAssert.AreEqual(new[] { "moon", "mars", "saturn", "blackhole" }, themes.GetRange(0, 4));
            Assert.AreEqual(0, monsters[3]);
            Assert.AreEqual(_resolved.Count + _runner.Active.Count, _score.EventsTotal);
        }
    }
}
