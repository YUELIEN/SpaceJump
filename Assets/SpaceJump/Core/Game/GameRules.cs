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
        public int scoreCombo = 100;

        // Event windows (seconds)
        public float meteorWindowStart = 0.5f;
        public float meteorWindowEnd = 1.2f;
        public float satelliteLead = 1.5f;
        public float satelliteWindow = 1.5f;
        public float alienWindow = 3f;

        // Beat jumping
        // A group is a run of things to hit in time with the music, one every beatEvery beats.
        // A hit is a take-off (not a landing) within the tolerance of its moment: the child is
        // told to jump when the meteor reaches the ring, and that is what is judged.
        public float beatTolerance = 0.2f;
        /// <summary>Beats of music before the first one, to pick up the rhythm.</summary>
        public int beatLeadIn = 4;
        /// <summary>
        /// Beats of music from one to the next. 1 is one a beat: the music runs at 110 to 128 beats a
        /// minute, which is the speed primary-school children skip at (about 100 to 130 a minute).
        /// </summary>
        public int beatEvery = 1;
        public int beatGroupBeats = 16;
        public float beatGroupPass = 0.6f;
        /// <summary>Seconds subtracted from a take-off time before comparing it with the beat: the camera sees it late.</summary>
        public float beatLatencyOffset = 0.1f;

        // Black hole monster
        public int monsterTarget = 30;
        public float monsterSeconds = 20f;

        // Dust storm (Mars): after the warning, stand still for stillSeconds in one go. A jump
        // or a squat starts the count again, and the window leaves room for one such slip.
        public float stillLead = 1.5f;
        public float stillSeconds = 3f;
        public float stillWindow = 7f;

        // Ring dive (Saturn): after the warning, be down in a squat for ringSeconds in all.
        // Coming up for a moment does not lose what has been done.
        public float ringLead = 1.5f;
        public float ringSeconds = 3f;
        public float ringWindow = 6.5f;

        // Combo (black hole): this long for all of its moves.
        public float comboWindow = 8f;

        // Stars. The jump counts are for a level of about two and a half minutes: 40 and 80 are
        // what the events alone ask for, give or take, so three stars takes jumping in between too.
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
