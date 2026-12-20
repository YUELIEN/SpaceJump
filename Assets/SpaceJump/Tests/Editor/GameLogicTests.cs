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
            var s = new ScoreKeeper(new GameRules()) { EventsTotal = 20 };
            Assert.AreEqual(1, s.Stars);
            for (int i = 0; i < 10; i++) s.OnEventSuccess(50);
            for (int i = 0; i < 60; i++) s.OnJump();
            Assert.AreEqual(2, s.Stars);
            for (int i = 0; i < 6; i++) s.OnEventSuccess(50);
            for (int i = 0; i < 60; i++) s.OnJump();
            Assert.AreEqual(3, s.Stars);
        }
    }

    public class LevelRunnerTests
    {
        sealed class FakeMotion : IMotionState
        {
            public bool IsSquatting { get; set; }
            public bool IsHandRaised { get; set; }
        }

        LevelDefinition _level;
        GameRules _rules;
        ScoreKeeper _score;
        FakeMotion _motion;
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
            _motion = new FakeMotion();
            _runner = new LevelRunner(_level, _rules, _score, _motion);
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
        public void Satellite_SquattingWhenItArrives_Succeeds()
        {
            Build(new LevelEventDef(1f, LevelEventType.Satellite));
            _runner.Tick(1.0);
            _motion.IsSquatting = true;
            _runner.Tick(2.0);
            Assert.AreEqual(0, _resolved.Count, "the satellite is not overhead yet");
            _runner.Tick(2.6);
            Assert.IsTrue(_resolved[0].Success);
        }

        [Test]
        public void Alien_HandRaise_Succeeds()
        {
            Build(new LevelEventDef(1f, LevelEventType.Alien));
            _runner.Tick(1.0);
            _runner.OnMotion(MotionType.HandRaise, 2.5);
            Assert.IsTrue(_resolved[0].Success);
            Assert.AreEqual(80, _score.Score);
        }

        [Test]
        public void BeatGroup_HittingEveryBeat_Succeeds()
        {
            Build(new LevelEventDef(1f, LevelEventType.BeatGroup));
            _rules.energyMax = 100; // keep the boost out of this score check
            _runner.Tick(1.0);
            ActiveEvent group = _runner.Active[0];
            Assert.AreEqual(8, group.BeatHit.Length);
            Assert.AreEqual(2 * _level.BeatInterval, group.BeatInterval, 1e-9); // one every other beat of the music
            for (int i = 0; i < 8; i++)
            {
                // Taking off on the beat is the hit; the landing a moment later only counts as a jump.
                double beat = group.FirstBeatTime + i * group.BeatInterval;
                _runner.Tick(beat);
                _runner.OnMotion(MotionType.JumpStart, beat + 0.05);
                _runner.OnMotion(MotionType.JumpLand, beat + 0.4);
            }
            _runner.Tick(group.WindowEnd + 0.1);
            Assert.AreEqual(8, group.BeatsHit);
            Assert.IsTrue(_resolved[0].Success);
            Assert.AreEqual(8 * (10 + 40), _score.Score);
        }

        [Test]
        public void LastEventOver_IsKnown_AndTheLevelCanBeEndedEarly()
        {
            Build(new LevelEventDef(1f, LevelEventType.Alien));
            _runner.Tick(0.5);
            Assert.IsFalse(_runner.AllEventsDone);
            _runner.Tick(1.0);
            Assert.IsFalse(_runner.AllEventsDone);
            _runner.OnMotion(MotionType.HandRaise, 2.5);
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
            _runner.OnMotion(MotionType.JumpStart, beat - 0.45);
            _runner.OnMotion(MotionType.JumpLand, beat);
            Assert.AreEqual(0, group.BeatsHit);
        }

        [Test]
        public void BeatGroup_OffBeatJumps_Fail()
        {
            Build(new LevelEventDef(1f, LevelEventType.BeatGroup));
            _runner.Tick(1.0);
            ActiveEvent group = _runner.Active[0];
            for (int i = 0; i < 8; i++)
            {
                double offBeat = group.FirstBeatTime + (i + 0.5) * group.BeatInterval;
                _runner.Tick(offBeat);
                _runner.OnMotion(MotionType.JumpStart, offBeat);
                _runner.OnMotion(MotionType.JumpLand, offBeat + 0.3);
            }
            _runner.Tick(group.WindowEnd + 0.1);
            Assert.AreEqual(0, group.BeatsHit);
            Assert.IsFalse(_resolved[0].Success);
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
        public void MoonLevel_HasTwentyEvents()
        {
            LevelDefinition moon = LevelDefinition.CreateMoon();
            Assert.AreEqual(20, moon.events.Count);
            Object.DestroyImmediate(moon);
        }
    }
}
