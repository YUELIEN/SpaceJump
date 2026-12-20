using System;

namespace SpaceJump.Game
{
    /// <summary>Score, jump count, energy bar, boost and combo for one run.</summary>
    public sealed class ScoreKeeper
    {
        readonly GameRules _rules;

        public int Score { get; private set; }
        public int JumpCount { get; private set; }
        public int Energy { get; private set; }
        public float BoostRemaining { get; private set; }
        public bool IsBoosting => BoostRemaining > 0f;
        public int Combo { get; private set; }
        public int BestCombo { get; private set; }
        public int EventsTotal { get; set; }
        public int EventsSucceeded { get; private set; }

        public event Action BoostStarted;
        public event Action BoostEnded;
        public event Action Changed;

        public ScoreKeeper(GameRules rules)
        {
            _rules = rules ?? throw new ArgumentNullException(nameof(rules));
        }

        public int EnergyMax => _rules.energyMax;
        public int BoostMultiplier => IsBoosting ? _rules.boostMultiplier : 1;

        public float ComboMultiplier
        {
            get
            {
                float m = 1f + _rules.comboIncrement * (Combo / Math.Max(1, _rules.comboStep));
                return Math.Min(_rules.comboMax, m);
            }
        }

        public float EventCompletionRate => EventsTotal > 0 ? (float)EventsSucceeded / EventsTotal : 0f;

        /// <summary>Advance the boost timer.</summary>
        public void Tick(float deltaSeconds)
        {
            if (BoostRemaining <= 0f) return;
            BoostRemaining -= deltaSeconds;
            if (BoostRemaining <= 0f)
            {
                BoostRemaining = 0f;
                Energy = 0;
                BoostEnded?.Invoke();
                Changed?.Invoke();
            }
        }

        /// <summary>One counted jump. Returns the points gained.</summary>
        public int OnJump()
        {
            JumpCount++;
            int gained = _rules.scoreJump * BoostMultiplier;
            Score += gained;
            if (!IsBoosting)
            {
                Energy++;
                if (Energy >= _rules.energyMax)
                {
                    Energy = _rules.energyMax;
                    BoostRemaining = _rules.boostSeconds;
                    BoostStarted?.Invoke();
                }
            }
            Changed?.Invoke();
            return gained;
        }

        /// <summary>A jump that landed on a beat. Returns the bonus points.</summary>
        public int OnBeatHit()
        {
            int gained = _rules.scoreBeat * BoostMultiplier;
            Score += gained;
            Changed?.Invoke();
            return gained;
        }

        /// <summary>An event was completed. The combo goes up first, so the third success in a row already gets x1.5.</summary>
        public int OnEventSuccess(int baseScore)
        {
            Combo++;
            if (Combo > BestCombo) BestCombo = Combo;
            EventsSucceeded++;
            int gained = (int)Math.Round(baseScore * ComboMultiplier * BoostMultiplier, MidpointRounding.AwayFromZero);
            Score += gained;
            Changed?.Invoke();
            return gained;
        }

        /// <summary>An event was missed: the combo resets, nothing is taken away.</summary>
        public void OnEventFail()
        {
            Combo = 0;
            Changed?.Invoke();
        }

        public int Stars
        {
            get
            {
                float rate = EventCompletionRate;
                if (rate >= _rules.star3Rate && JumpCount >= _rules.star3Jumps) return 3;
                if (rate >= _rules.star2Rate && JumpCount >= _rules.star2Jumps) return 2;
                return 1;
            }
        }
    }
}
