namespace Core
{
    public enum LevelOutcome
    {
        Playing,
        Won,
        Lost
    }

    public static class LevelResultRules
    {
        public static LevelOutcome Evaluate(
            int enemiesAlive,
            int ammoRemaining,
            bool shotInFlight,
            float settleElapsed,
            float settleDelay)
        {
            if (enemiesAlive <= 0) return LevelOutcome.Won;

            if (ammoRemaining > 0 || shotInFlight) return LevelOutcome.Playing;

            return settleElapsed >= settleDelay ? LevelOutcome.Lost : LevelOutcome.Playing;
        }
    }
}
