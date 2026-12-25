// A thousand runs by a hundred made-up children, played through the game's own level logic.
string dir = "C:/LEE/跳繩/SpaceJump/資料分析/模擬資料_1000局/";
var rnd = new System.Random(20261225);
System.Func<double> gauss = () => System.Math.Sqrt(-2.0 * System.Math.Log(1.0 - rnd.NextDouble())) * System.Math.Cos(2.0 * System.Math.PI * rnd.NextDouble());
System.Func<double, double, double, double> clamp = (v, a, b) => v < a ? a : v > b ? b : v;
var runs = new System.Collections.Generic.List<string> { SpaceJump.Game.DataRows.RunsHeader };
var events = new System.Collections.Generic.List<string> { SpaceJump.Game.DataRows.EventsHeader };
var jumps = new System.Collections.Generic.List<string> { SpaceJump.Game.DataRows.JumpsHeader };
string[] order = { "moon", "mars", "saturn", "blackhole" };
var rules = new SpaceJump.Game.GameRules();
int total = 0, quit = 0;
for (int kid = 0; kid < 100; kid++)
{
    string station = "sim00" + (kid / 20 + 1);
    string player = (kid % 20 + 1).ToString("00");
    // What kind of skipper this child is.
    double gap0 = clamp(0.56 + 0.07 * gauss(), 0.42, 0.74);          // seconds a jump
    double jitter0 = clamp(0.12 + 0.06 * gauss(), 0.03, 0.28);      // unevenness
    double trip0 = clamp(0.035 + 0.022 * gauss(), 0.004, 0.09);      // chance of a trip at each jump
    double react0 = clamp(0.32 + 0.33 * gauss(), -0.4, 1.1);          // how late the rope stops, seconds after the satellite arrives
    double fade = clamp(0.08 + 0.06 * gauss(), 0.0, 0.25);           // how much slower by the end
    double sprint = clamp(0.92 + 0.05 * gauss(), 0.8, 1.02);        // gap when going flat out, against usual
    double learn = clamp(0.5 + 0.3 * gauss(), 0.0, 1.0);             // how fast they get better
    var day = new System.DateTime(2026, 10, 5, 15, 30, 0).AddDays(rnd.Next(0, 7)).AddMinutes(rnd.Next(0, 90));
    for (int session = 0; session < 10; session++)
    {
        double better = 1.0 - 0.04 * learn * session;
        double gap = gap0 * (1.0 - 0.012 * learn * session), jitter = jitter0 * better, trip = trip0 * (1.0 - 0.07 * learn * session);
        double react = react0 - 0.04 * learn * session;
        string levelId = session < 4 ? order[session] : order[rnd.Next(0, 4)];
        var level = SpaceJump.Game.LevelDefinition.Create(levelId);
        var score = new SpaceJump.Game.ScoreKeeper(rules);
        var runner = new SpaceJump.Game.LevelRunner(level, rules, score, rnd.Next());
        bool leaves = rnd.NextDouble() < 0.07;
        double leaveAt = 25 + rnd.NextDouble() * 90;
        bool restsInRest = rnd.NextDouble() < 0.65;
        double nextJump = 0.6 + rnd.NextDouble(), land = -1, stoppedUntil = -1, t = 0;
        bool finished = true;
        SpaceJump.Game.ActiveEvent heeded = null;
        double stopFrom = 0;
        for (; t < level.duration + 5; t += 0.02)
        {
            runner.Tick(t);
            if (leaves && t > leaveAt) { finished = false; break; }
            if (runner.AllEventsDone && t > runner.LastResolveTime + 2) break;
            if (land > 0 && t >= land) { runner.OnMotion(SpaceJump.Motion.MotionType.JumpLand, t); land = -1; }
            bool flatOut = false, hold = false;
            foreach (var e in runner.Active)
            {
                if (e.Type == SpaceJump.Game.LevelEventType.Sprint && t >= e.WindowStart) flatOut = true;
                if (e.Type == SpaceJump.Game.LevelEventType.BlackHoleMonster) flatOut = true;
                if (e.Type == SpaceJump.Game.LevelEventType.Satellite || e.Type == SpaceJump.Game.LevelEventType.Sandstorm)
                {
                    if (heeded != e) { heeded = e; stopFrom = e.WindowStart + react + 0.3 * gauss(); }
                    // Standing still for seconds is hard: now and then a child fidgets.
                    if (t >= stopFrom && !(e.Type == SpaceJump.Game.LevelEventType.Sandstorm && rnd.NextDouble() < 0.004 * (1 + jitter * 8))) hold = true;
                }
            }
            if (restsInRest && level.IsResting(t)) hold = true;
            if (hold) { nextJump = System.Math.Max(nextJump, t + 0.25 + rnd.NextDouble() * 0.5); continue; }
            if (t < stoppedUntil || t < nextJump) continue;
            runner.OnMotion(SpaceJump.Motion.MotionType.JumpStart, t);
            land = t + 0.26;
            double tired = 1.0 + fade * (t / level.duration);
            double g = gap * tired * (flatOut ? sprint : 1.0) * (1.0 + jitter * gauss());
            // The rope reports about ten times a second.
            g = System.Math.Round(clamp(g, 0.3, 1.5) / 0.09) * 0.09 + (rnd.NextDouble() - 0.5) * 0.03;
            nextJump = t + System.Math.Max(0.3, g);
            if (rnd.NextDouble() < trip * tired) nextJump += 1.1 + rnd.NextDouble() * 1.6;
        }
        var stats = runner.Measure();
        var when = day.AddDays(session * 3 + rnd.Next(0, 3)).AddMinutes(rnd.Next(0, 40));
        stats.date = when.ToString("yyyy-MM-dd HH:mm");
        stats.stars = finished ? score.Stars : 0;
        string run = station + "-" + when.ToString("yyyyMMdd-HHmmss") + "-" + player;
        string key = run + "," + station + "," + player;
        runs.Add(SpaceJump.Game.DataRows.Run(key, "rope", finished, t, 0, score.EventsTotal, score.EventsSucceeded, stats, "SIMULATED"));
        events.AddRange(SpaceJump.Game.DataRows.Events(key, runner.Records));
        jumps.AddRange(SpaceJump.Game.DataRows.Jumps(key, runner.TakeOffs));
        UnityEngine.Object.DestroyImmediate(level);
        total++;
        if (!finished) quit++;
    }
}
var utf8 = new System.Text.UTF8Encoding(true);
System.IO.File.WriteAllLines(dir + "runs.csv", runs, utf8);
System.IO.File.WriteAllLines(dir + "events.csv", events, utf8);
System.IO.File.WriteAllLines(dir + "jumps.csv", jumps, utf8);
return total + " runs, " + quit + " left early, " + (events.Count - 1) + " events, " + (jumps.Count - 1) + " jumps";
