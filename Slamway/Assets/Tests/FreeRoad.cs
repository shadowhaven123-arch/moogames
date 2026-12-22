using UnityEngine;

namespace Slamway.Tests
{
    /// <summary>For tests about driving alone: switches the race and rivals off.</summary>
    public static class FreeRoad
    {
        public static CarController Player()
        {
            var race = Object.FindAnyObjectByType<RaceManager>();
            race.FreeDrive();
            race.Player.CanWreck = false; // these tests measure handling, not crashing
            return race.Player.Car;
        }
    }
}
