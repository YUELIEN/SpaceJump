using System.Collections.Generic;
using NUnit.Framework;
using SpaceJump.Game;
using SpaceJump.Motion;
using UnityEngine;

namespace SpaceJump.Tests
{
    public class AnalysisTests
    {
        static readonly List<double[]> None = new List<double[]>();
        static readonly List<EventRecord> NoEvents = new List<EventRecord>();

        static List<double> Jumps(params (int n, double gap, double pauseBefore)[] runs)
        {
            var times = new List<double>();
            double t = 0;
            foreach (var run in runs)
            {
                t += run.pauseBefore;
                for (int i = 0; i < run.n; i++)
                {
                    times.Add(t);
                    t += run.gap;
                }
            }
            return times;
        }

        [Test]
        public void SpeedLongestRunAndBreaks_ComeFromTheTimesOfTheJumps()
        {
            List<double> jumps = Jumps((30, 0.5, 0), (20, 0.5, 3));
            SessionStats stats = Analysis.Measure(jumps, None, None, NoEvents, 1.0);
            Assert.AreEqual(50, stats.jumps);
            Assert.AreEqual(120f, stats.pace, 0.5f);
            Assert.AreEqual(30, stats.longest);
            Assert.AreEqual(1, stats.breaks);
            Assert.AreEqual(100f, stats.steady, 0.5f);
        }

        [Test]
        public void ABreakWhenStoppingWasAskedFor_IsNotCounted()
        {
            List<double> jumps = Jumps((30, 0.5, 0), (20, 0.5, 3));
            var quiet = new List<double[]> { new[] { 15.5, 17.5 } };
            Assert.AreEqual(0, Analysis.Measure(jumps, quiet, None, NoEvents, 1.0).breaks);
        }

        [Test]
        public void SlowingDownLate_ShowsAsTiring_ButNotWhatWasAskedToBeFast()
        {
            List<double> jumps = Jumps((40, 0.5, 0), (40, 0.55, 0), (40, 0.625, 0));
            SessionStats stats = Analysis.Measure(jumps, None, None, NoEvents, 1.0);
            Assert.IsTrue(stats.fadeKnown);
            Assert.AreEqual(-20f, stats.fade, 1f);

            // The same child, but a monster at the end made them go flat out: that part says nothing.
            List<double> pushed = Jumps((40, 0.5, 0), (40, 0.5, 0), (30, 0.5, 0), (30, 0.4, 0));
            double monster = 110 * 0.5;
            var push = new List<double[]> { new[] { monster, monster + 20 } };
            Assert.AreEqual(0f, Analysis.Measure(pushed, None, push, NoEvents, 1.0).fade, 1f);
        }

        [Test]
        public void UnevenSkipping_ScoresLowerThanEven()
        {
            var uneven = new List<double>();
            var random = new System.Random(3);
            double t = 0;
            for (int i = 0; i < 80; i++) uneven.Add(t += 0.35 + random.NextDouble() * 0.4);
            float even = Analysis.Measure(Jumps((80, 0.5, 0)), None, None, NoEvents, 1.0).steady;
            float rough = Analysis.Measure(uneven, None, None, NoEvents, 1.0).steady;
            Assert.Greater(even, rough + 20f);
            Assert.GreaterOrEqual(rough, 0f);
        }

        [Test]
        public void TooFewJumps_SaysNothingRatherThanGuess()
        {
            SessionStats stats = Analysis.Measure(Jumps((3, 0.5, 0)), None, None, NoEvents, 1.0);
            Assert.AreEqual(0f, stats.pace);
            Assert.AreEqual(-1f, stats.steady);
            Assert.IsFalse(stats.fadeKnown);
            Assert.AreEqual(0, Analysis.Measure(new List<double>(), None, None, NoEvents, 1.0).longest);
        }

        [Test]
        public void TheChildHears_WhatWentWell_AndTheOneThingToTryNext()
        {
            var now = new SessionStats { jumps = 120, longest = 24 };
            now.tries[(int)Skill.Stop] = 3;
            now.wins[(int)Skill.Stop] = 1;
            now.tries[(int)Skill.Run] = 3;
            now.wins[(int)Skill.Run] = 3;
            var before = new List<SessionStats> { new SessionStats { longest = 18 } };
            Analysis.ChildWords(now, before, out string praise, out string next);
            StringAssert.Contains("24", praise);
            StringAssert.Contains("新紀錄", praise);
            StringAssert.Contains("停", next);

            // Nothing went badly: the next thing is a longer run, a round number above this one.
            now.wins[(int)Skill.Stop] = 3;
            Analysis.ChildWords(now, new List<SessionStats>(), out praise, out next);
            StringAssert.Contains("25", next);
        }
    }

    public class RunRecordTests
    {
        LevelDefinition _level;

        [TearDown]
        public void TearDown()
        {
            if (_level != null) Object.DestroyImmediate(_level);
        }

        [Test]
        public void ARun_IsWrittenAsARowARun_ARowAnEvent_AndARowAJump()
        {
            _level = ScriptableObject.CreateInstance<LevelDefinition>();
            _level.duration = 30f;
            _level.bpm = 120f;
            _level.events = new List<LevelEventDef> { new LevelEventDef(4f, LevelEventType.Alien), new LevelEventDef(12f, LevelEventType.Satellite), new LevelEventDef(25f, LevelEventType.Alien) };
            var rules = new GameRules();
            var score = new ScoreKeeper(rules);
            var runner = new LevelRunner(_level, rules, score);
            // Skips through the friend, stands still under the satellite, and leaves before the last friend is over.
            for (double t = 0.5; t < 26; t += 0.25)
            {
                runner.Tick(t);
                if (t > 11 && t < 16) continue;
                if ((int)(t * 4) % 2 != 0) continue;
                runner.OnMotion(MotionType.JumpStart, t);
                runner.OnMotion(MotionType.JumpLand, t + 0.2);
            }
            SessionStats stats = runner.Measure();
            stats.date = "2026-12-25 10:00";
            Assert.AreEqual(score.JumpCount, runner.TakeOffs.Count);
            Assert.AreEqual(0, stats.breaks);    // the only stop was asked for
            Assert.AreEqual(2, stats.tries[(int)Skill.Run]);
            Assert.AreEqual(1, stats.wins[(int)Skill.Run]);
            Assert.AreEqual(1, stats.wins[(int)Skill.Stop]);

            string key = "ab12cd-20261225-100000-03,ab12cd,03";
            int Columns(string row) { return row.Split(',').Length; }
            string run = DataRows.Run(key, "rope", false, 26.0, 0, 3, 2, stats, "1.0");
            Assert.AreEqual(Columns(DataRows.RunsHeader), Columns(run));
            StringAssert.StartsWith(key + ",2026-12-25 10:00,moon,rope,0,26,", run);

            List<string> events = DataRows.Events(key, runner.Records);
            Assert.AreEqual(3, events.Count);
            foreach (string row in events) Assert.AreEqual(Columns(DataRows.EventsHeader), Columns(row));
            StringAssert.Contains(",0,Alien,Run,4,4,9.5,5,5,", events[0]);
            StringAssert.EndsWith(",1,1", events[0]);      // over, and managed
            StringAssert.Contains(",1,Satellite,Stop,12,13.5,15,", events[1]);
            StringAssert.EndsWith(",0,0", events[2]);      // left before it was over

            List<string> jumps = DataRows.Jumps(key, runner.TakeOffs);
            Assert.AreEqual(score.JumpCount, jumps.Count);
            Assert.AreEqual(key + ",1,0.5", jumps[0]);
            foreach (string row in jumps) Assert.AreEqual(Columns(DataRows.JumpsHeader), Columns(row));
        }
    }
}
