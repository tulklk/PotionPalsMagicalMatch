using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.TestTools.TestRunner.Api;
using UnityEngine;

namespace PotionPals.EditorTools
{
    /// <summary>
    /// Runs the Potion Pals test assemblies and writes NUnit XML + a one-line summary to Logs/,
    /// so results survive the domain reload that Play Mode tests can trigger.
    /// </summary>
    [InitializeOnLoad]
    public static class PotionPalsTestRunner
    {
        public const string SummaryFile = "Logs/PotionPals_TestSummary.txt";

        static PotionPalsTestRunner()
        {
            ScriptableObject.CreateInstance<TestRunnerApi>().RegisterCallbacks(new Callbacks());
        }

        [MenuItem("Tools/Potion Pals/Run EditMode Tests", priority = 20)]
        public static void RunEditMode() => Run(TestMode.EditMode, "PotionPals.Tests.EditMode");

        [MenuItem("Tools/Potion Pals/Run PlayMode Tests", priority = 21)]
        public static void RunPlayMode() => Run(TestMode.PlayMode, "PotionPals.Tests.PlayMode");

        public static void Run(TestMode mode, string assembly, params string[] groupNames)
        {
            var api = ScriptableObject.CreateInstance<TestRunnerApi>();
            var filter = new Filter { testMode = mode, assemblyNames = new[] { assembly } };
            if (groupNames != null && groupNames.Length > 0) filter.groupNames = groupNames; // regex on full test names (fixture / test subset)
            api.Execute(new ExecutionSettings(filter));
        }

        /// <summary>Runs only the PlayMode tests whose full name matches one of the regexes (e.g. "FtueFlowTests").</summary>
        public static void RunPlayMode(params string[] groupNames) => Run(TestMode.PlayMode, "PotionPals.Tests.PlayMode", groupNames);
        public static void RunEditMode(params string[] groupNames) => Run(TestMode.EditMode, "PotionPals.Tests.EditMode", groupNames);

        private sealed class Callbacks : ICallbacks
        {
            public void RunStarted(ITestAdaptor testsToRun) { }
            public void TestStarted(ITestAdaptor test) { }
            public void TestFinished(ITestResultAdaptor result) { }

            public void RunFinished(ITestResultAdaptor result)
            {
                Directory.CreateDirectory("Logs");
                // Root node is the project; its first child is the test assembly (e.g. PotionPals.Tests.PlayMode.dll).
                var node = result.Test.HasChildren ? result.Test.Children.First() : result.Test;
                var name = node.Name.Replace(".dll", "");
                TestRunnerApi.SaveResultToFile(result, "Logs/" + name + "_Results.xml");
                var line = System.DateTime.Now.ToString("s") + " " + name + ": " + result.TestStatus +
                           " passed=" + result.PassCount + " failed=" + result.FailCount + " skipped=" + result.SkipCount +
                           " inconclusive=" + result.InconclusiveCount + " duration=" + result.Duration.ToString("0.00") + "s";
                File.AppendAllText(SummaryFile, line + "\n");
                Debug.Log("[PotionPals] Tests " + line);
            }
        }
    }
}
