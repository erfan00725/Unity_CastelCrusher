using Core;
using NUnit.Framework;

namespace Tests.EditMode
{
    public class LevelResultRulesTests
    {
        [Test]
        public void NoEnemiesAlive_WinsEvenWithAmmoLeft()
        {
            Assert.AreEqual(
                LevelOutcome.Won,
                LevelResultRules.Evaluate(0, 5, false, 0f, 2f));
        }

        [Test]
        public void EnemiesAlive_WithAmmoLeft_KeepsPlaying()
        {
            Assert.AreEqual(
                LevelOutcome.Playing,
                LevelResultRules.Evaluate(2, 1, false, 0f, 2f));
        }

        [Test]
        public void EnemiesAlive_NoAmmo_LastShotInFlight_KeepsPlaying()
        {
            Assert.AreEqual(
                LevelOutcome.Playing,
                LevelResultRules.Evaluate(2, 0, true, 0f, 2f));
        }

        [Test]
        public void EnemiesAlive_NoAmmo_NoShot_BeforeSettleDelay_KeepsPlaying()
        {
            Assert.AreEqual(
                LevelOutcome.Playing,
                LevelResultRules.Evaluate(2, 0, false, 1.9f, 2f));
        }

        [Test]
        public void EnemiesAlive_NoAmmo_NoShot_AtSettleDelay_Loses()
        {
            Assert.AreEqual(
                LevelOutcome.Lost,
                LevelResultRules.Evaluate(2, 0, false, 2f, 2f));
        }
    }
}
