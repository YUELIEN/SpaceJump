using UnityEngine;

namespace SpaceJump.Input
{
    /// <summary>
    /// Turns "a jump was made" into the height of a standing figure over time: up for a moment,
    /// then down, with a moment on the ground before the next, so that the motion detector sees
    /// every jump as its own however fast they come.
    /// </summary>
    internal sealed class Hopper
    {
        public const float Peak = 0.30f;   // torso lengths
        const float Seconds = 0.26f;       // how long a hop is shown for when there is time
        const float Shortest = 0.16f;      // and when the next jump is already waiting
        const float Gap = 0.11f;           // on the ground between two hops
        const int Waiting = 3;             // jumps kept waiting at most: older ones are not worth showing late

        float _hopT = -1f;
        float _sinceHop = 10f;
        int _pending;

        public void Add(int jumps) { _pending = Mathf.Min(Waiting, _pending + Mathf.Max(0, jumps)); }
        public void Clear() { _pending = 0; }

        /// <summary>Advance by dt seconds. Returns the height now, in torso lengths.</summary>
        public float Step(float dt)
        {
            if (_hopT >= 0f)
            {
                _hopT += dt;
                if (_hopT < (_pending > 0 ? Shortest : Seconds)) return Peak;
                _hopT = -1f;
                _sinceHop = 0f;
                return 0f;
            }
            _sinceHop += dt;
            if (_pending > 0 && _sinceHop >= Gap)
            {
                _pending--;
                _hopT = 0f;
                return Peak;
            }
            return 0f;
        }
    }
}
