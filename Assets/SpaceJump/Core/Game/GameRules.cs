using System;

namespace SpaceJump.Game
{
    /// <summary>All gameplay numbers in one place. Initial values from the spec; tune after playing.</summary>
    [Serializable]
    public sealed class GameRules
    {
        // Energy and boost
        public int energyMax = 10;
        public float boostSeconds = 5f;
        public int boostMultiplier = 2;

        // Combo
        public int comboStep = 3;
        public float comboIncrement = 0.5f;
        public float comboMax = 3f;

        // Scores
        public int scoreJump = 10;
        public int scoreMeteor = 50;
        public int scoreSatellite = 50;
        public int scoreAlien = 80;
        public int scoreBeat = 20;
        public int scoreMonster = 200;
        public int scoreSandstorm = 80;
        public int scoreRingDive = 80;
        public int scoreSprint = 100;

        // Event windows (seconds)
        public float meteorWindowStart = 0.5f;
        public float meteorWindowEnd = 1.2f;
        // Satellite: after the warning, no jump until it has gone over. A jump in the first
        // stopGrace seconds is forgiven: a swing already begun finishes, and the rope reports late.
        public float satelliteLead = 1.5f;
        public float satelliteWindow = 1.5f;
        public float stopGrace = 0.3f;

        // A run is jumps one after another with no more than runGap seconds between two of them:
        // a trip on the rope takes longer than that to get going again.
        public float runGap = 1f;
        // Alien friend: a run of alienJumps pulls the saucer aboard. The window leaves room to trip once.
        public int alienJumps = 5;
        public float alienWindow = 5.5f;

        // Rhythm jumping
        // A group is a run of things to hit one after another, a jump each. They come at the
        // speed the child is skipping at, not the music's: a rope turns at its own speed and
        // cannot be slowed to a tune. What is judged is keeping that rhythm: a take-off (not a
        // landing) within the tolerance of its moment hits; stopping, tripping and jumping
        // unevenly miss. With nobody skipping yet they come to the music.
        public float beatTolerance = 0.2f;
        /// <summary>And never more than this part of the time from one to the next.</summary>
        public float beatTolerancePart = 0.35f;
        /// <summary>The fastest and slowest they come, in seconds from one to the next: 165 and 75 jumps a minute.</summary>
        public float beatFastest = 0.36f;
        public float beatSlowest = 0.8f;
        /// <summary>How far the ones still to come move, at each jump, toward where that jump says they should be (0 to 1).</summary>
        public float beatFollow = 0.5f;
        /// <summary>A group is over by the time it would take to the music and this many beats more; a slow skipper gets fewer to hit.</summary>
        public float beatSlack = 0.5f;
        /// <summary>Beats of music before the first one, to pick up the rhythm.</summary>
        public int beatLeadIn = 4;
        /// <summary>
        /// Beats of music from one to the next. 1 is one a beat: the music runs at 110 to 128 beats a
        /// minute, which is the speed primary-school children skip at (about 100 to 130 a minute).
        /// </summary>
        public int beatEvery = 1;
        public int beatGroupBeats = 16;
        public float beatGroupPass = 0.6f;
        /// <summary>Seconds subtracted from a jump's time before comparing it with its moment: the rope reports about ten times a second, and the report takes a moment to arrive.</summary>
        public float beatLatencyOffset = 0.15f;

        // Black hole monster
        public int monsterTarget = 30;
        public float monsterSeconds = 20f;

        // Dust storm (Mars): after the warning, stand still for stillSeconds in one go. A jump
        // starts the count again, and the window leaves room for one such slip.
        public float stillLead = 1.5f;
        public float stillSeconds = 3f;
        public float stillWindow = 7f;

        // Ring (Saturn): after the warning the ring's rocks roll under the feet. A run of
        // ringJumps skips over them; the window leaves room to trip once and start the run again.
        public float ringLead = 1.5f;
        public int ringJumps = 8;
        public float ringWindow = 9f;

        // Sprint (black hole): a lock of gravity to burst open by skipping flat out for a few
        // seconds. It asks for about what the child's usual speed gives in that time, so it has
        // to be a little faster than usual, whatever usual is.
        public float sprintLead = 1f;
        public float sprintSeconds = 6f;
        /// <summary>The part of the jumps the usual speed would make in sprintSeconds that it asks for.</summary>
        public float sprintPush = 0.95f;
        public int sprintJumpsMin = 8;
        public int sprintJumpsMax = 16;
        /// <summary>Seconds from jump to jump taken as usual before any have been seen: 110 a minute.</summary>
        public float usualGap = 0.55f;

        // Stars. The jump counts are for a level of about two and a half minutes: the events
        // alone ask for 60 to 90, so three stars takes some jumping in between too.
        public float star2Rate = 0.5f;
        public int star2Jumps = 40;
        public float star3Rate = 0.8f;
        public int star3Jumps = 80;
        public int badgeMinStars = 2;

        // The endless trip. A missed event costs a cell of the battery; a wave cleared gives one
        // back; with none left the mecha goes home. Each wave leaves a little less time between
        // things, down to a floor, and its monster takes a few more jumps, up to a ceiling that is
        // still inside what a child skips in twenty seconds.
        public int endlessLives = 3;
        public float endlessGap = 3f;
        public float endlessGapStep = 0.25f;
        public float endlessGapMin = 1.5f;
        public int endlessMonsterBase = 26;
        public int endlessMonsterStep = 2;
        public int endlessMonsterMax = 36;
    }
}
