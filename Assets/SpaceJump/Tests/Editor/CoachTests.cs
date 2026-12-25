using System.Collections.Generic;
using NUnit.Framework;
using SpaceJump.Game;
using SpaceJump.Motion;
using UnityEngine;

namespace SpaceJump.Tests
{
    public class CoachTests
    {
        static float[] Steady() { return Coach.Inputs(0.5f, 0.2f, true); }

        // Play n events of a skill the way the game does: set, then learn from how it went.
        static float Play(Coach coach, Skill skill, int n, bool success)
        {
            float ease = 0f;
            for (int i = 0; i < n; i++)
            {
                float[] inputs = Steady();
                ease = coach.Choose(skill, inputs);
                coach.Learn(skill, inputs, success);
            }
            return ease;
        }

        [Test]
        public void TheFirstFewOfASkill_AreAtTheStandard()
        {
            var coach = new Coach(new CoachModel());
            for (int i = 0; i < Coach.Warmup; i++)
            {
                float[] inputs = Steady();
                Assert.AreEqual(0f, coach.Choose(Skill.Stop, inputs));
                coach.Learn(Skill.Stop, inputs, false);
            }
            Assert.Greater(coach.Choose(Skill.Stop, Steady()), 0f);
        }

        [Test]
        public void FailingAtStopping_MakesItEasier_AStepAtATime_AndLeavesTheOtherSkillsAlone()
        {
            var coach = new Coach(new CoachModel());
            float runBefore = coach.Standing(Skill.Run);
            float stopBefore = coach.Standing(Skill.Stop);
            float last = 0f;
            for (int i = 0; i < 12; i++)
            {
                float ease = Play(coach, Skill.Stop, 1, false);
                Assert.LessOrEqual(ease - last, Coach.EaseStep + 1e-5f);
                Assert.GreaterOrEqual(ease, last - 1e-5f);
                last = ease;
            }
            Assert.AreEqual(1f, last, 1e-5f);
            Assert.Less(coach.Standing(Skill.Stop), stopBefore - 0.2f);
            Assert.AreEqual(runBefore, coach.Standing(Skill.Run));
        }

        [Test]
        public void ManagingEveryTime_MakesItHarder()
        {
            var coach = new Coach(new CoachModel());
            Assert.Less(Play(coach, Skill.Run, 12, true), -0.5f);
        }

        [Test]
        public void AMeteor_IsNeverSet_ButIsLearntFrom()
        {
            var coach = new Coach(new CoachModel());
            float before = coach.Standing(Skill.Jump);
            Assert.AreEqual(0f, Play(coach, Skill.Jump, 10, false));
            Assert.Less(coach.Standing(Skill.Jump), before);
        }

        [Test]
        public void SwitchedOff_ItWatchesAndLearns_AndSetsNothing()
        {
            var coach = new Coach(new CoachModel()) { Sets = false };
            Assert.AreEqual(0f, Play(coach, Skill.Stop, 10, false));
            Assert.AreEqual(10, coach.Seen(Skill.Stop));
            Assert.Less(coach.Standing(Skill.Stop), 0.5f);
        }

        // A child whose real chance of managing a sprint depends on how easy it is set, in a way
        // the coach is not told: weak (a quarter at the standard) or strong (nine in ten).
        [TestCase(-1.1, 1.5)]
        [TestCase(2.2, 1.0)]
        [TestCase(0.3, 2.5)]
        public void WhateverTheChild_TheEventsEndUpManagedAboutThreeTimesInFour(double bias, double slope)
        {
            var coach = new Coach(new CoachModel());
            var random = new System.Random(7);
            int won = 0, counted = 0;
            for (int i = 0; i < 400; i++)
            {
                float[] inputs = Steady();
                float ease = coach.Choose(Skill.Sprint, inputs);
                double chance = 1.0 / (1.0 + System.Math.Exp(-(bias + slope * ease)));
                bool success = random.NextDouble() < chance;
                coach.Learn(Skill.Sprint, inputs, success);
                if (i < 150) continue;
                counted++;
                if (success) won++;
            }
            // The strong child cannot be brought below what the hardest setting gives.
            double hardest = 1.0 / (1.0 + System.Math.Exp(-(bias - slope)));
            double aim = System.Math.Max(Coach.Aim, hardest);
            Assert.That((double)won / counted, Is.InRange(aim - 0.1, aim + 0.1));
        }

        [Test]
        public void WhatItLearnt_IsKeptThroughTheSaveFile()
        {
            var coach = new Coach(new CoachModel());
            Play(coach, Skill.Stop, 8, false);
            var again = new Coach(JsonUtility.FromJson<CoachModel>(JsonUtility.ToJson(coach.Model)));
            Assert.AreEqual(coach.Standing(Skill.Stop), again.Standing(Skill.Stop), 1e-6f);
            Assert.AreEqual(8, again.Seen(Skill.Stop));
            Assert.AreEqual(coach.EaseOf(Skill.Stop), again.EaseOf(Skill.Stop), 1e-6f);
            // A save from before there was a coach: it starts from nothing learnt.
            var fresh = new Coach(JsonUtility.FromJson<CoachModel>("{}"));
            Assert.AreEqual(new Coach(null).Standing(Skill.Run), fresh.Standing(Skill.Run));
        }
    }

    public class CoachInTheLevelTests
    {
        LevelDefinition _level;

        [TearDown]
        public void TearDown()
        {
            if (_level != null) Object.DestroyImmediate(_level);
        }

        LevelRunner Build(Coach coach, GameRules rules, params LevelEventDef[] events)
        {
            _level = ScriptableObject.CreateInstance<LevelDefinition>();
            _level.duration = 200f;
            _level.bpm = 120f;
            _level.events = new List<LevelEventDef>(events);
            return new LevelRunner(_level, rules, new ScoreKeeper(rules), 0, coach);
        }

        static LevelEventDef[] Many(LevelEventType type, int n, float every)
        {
            var events = new LevelEventDef[n];
            for (int i = 0; i < n; i++) events[i] = new LevelEventDef(1f + i * every, type);
            return events;
        }

        [Test]
        public void AChildWhoNeverManagesTheRun_IsAskedForFewerJumps_DownToThree()
        {
            var rules = new GameRules();
            var targets = new List<int>();
            LevelRunner runner = Build(new Coach(new CoachModel()), rules, Many(LevelEventType.Alien, 9, 8f));
            runner.EventStarted += e => targets.Add(e.Target);
            for (double t = 0; t < 80; t += 0.25) runner.Tick(t);    // nobody jumps
            Assert.AreEqual(9, targets.Count);
            for (int i = 0; i < Coach.Warmup; i++) Assert.AreEqual(rules.alienJumps, targets[i]);
            for (int i = 1; i < targets.Count; i++) Assert.LessOrEqual(targets[i], targets[i - 1]);
            Assert.AreEqual(3, targets[targets.Count - 1]);
        }

        [Test]
        public void AChildWhoKeepsJumpingUnderTheSatellite_GetsMoreWarningAndMoreForgiven()
        {
            var rules = new GameRules();
            var events = new List<ActiveEvent>();
            LevelRunner runner = Build(new Coach(new CoachModel()), rules, Many(LevelEventType.Satellite, 8, 6f));
            runner.EventStarted += events.Add;
            for (double t = 0; t < 52; t += 0.5)
            {
                runner.Tick(t);
                runner.OnMotion(MotionType.JumpStart, t);
            }
            ActiveEvent first = events[0], last = events[events.Count - 1];
            Assert.AreEqual(rules.satelliteLead, first.WindowStart - first.StartTime, 1e-6);
            Assert.AreEqual(rules.stopGrace, first.Grace, 1e-6);
            Assert.Greater(last.WindowStart - last.StartTime, rules.satelliteLead + 0.3);
            Assert.Greater(last.Grace, rules.stopGrace + 0.15);
            Assert.IsFalse(last.Success);
        }

        [Test]
        public void WithoutACoach_EverythingIsAsTheRulesSay_AndTheRunIsStillRecorded()
        {
            var rules = new GameRules();
            var targets = new List<int>();
            LevelRunner runner = Build(null, rules, Many(LevelEventType.Alien, 6, 8f));
            runner.EventStarted += e => targets.Add(e.Target);
            for (double t = 0; t < 60; t += 0.25) runner.Tick(t);
            foreach (int target in targets) Assert.AreEqual(rules.alienJumps, target);
            Assert.AreEqual(6, runner.Records.Count);
            Assert.AreEqual(6, runner.Measure().tries[(int)Skill.Run]);
        }
    }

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
}
