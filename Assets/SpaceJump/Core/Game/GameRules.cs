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

        // Stars
        public float star2Rate = 0.5f;
        public int star2Jumps = 60;
        public float star3Rate = 0.8f;
        public int star3Jumps = 120;
        public int badgeMinStars = 2;
    }
}
