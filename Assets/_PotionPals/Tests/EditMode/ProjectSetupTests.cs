using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using PotionPals.EditorTools;

namespace PotionPals.Tests
{
    /// <summary>Wraps PotionPalsProjectValidator so the same checks run from the Test Runner / CI.</summary>
    public class ProjectSetupTests
    {
        // Settings checks are read-only and cheap, so each one is its own test case.
        private static IEnumerable<TestCaseData> SettingsChecks() =>
            PotionPalsProjectValidator.ValidateSettings().Select(c => new TestCaseData(c).SetName("Settings." + c.Category + "." + c.Name));

        [TestCaseSource(nameof(SettingsChecks))]
        public void Settings(PotionPalsProjectValidator.Check check) => Assert.IsTrue(check.Passed, check.ToString());

        // Scene checks open SCN_Main (additively, closed afterwards) so they run only at execution time.
        [Test]
        public void MainScene_IsValid()
        {
            var checks = PotionPalsProjectValidator.ValidateMainSceneOpeningIfNeeded();
            var failed = checks.Where(c => !c.Passed).Select(c => c.ToString()).ToList();
            Assert.IsEmpty(failed, string.Join("\n", failed));
            Assert.Greater(checks.Count, 10);
        }
    }
}
