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

        public static void Run(TestMode mode, string assembly)
        {
            var api = ScriptableObject.CreateInstance<TestRunnerApi>();
            api.Execute(new ExecutionSettings(new Filter { testMode = mode, assemblyNames = new[] { assembly } }));
        }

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
