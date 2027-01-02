using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using Unity.Scripting.LifecycleManagement;
using UnityEditor.TestTools.TestRunner.Api;
using UnityEngine;

namespace Passenger.Unity
{
    /// <summary>The project's tests as the Unity Test Framework in this editor finds and runs them, for Passenger's Tests
    /// window: listed (tests, each mode's told as testsListed once the framework has its tree), run by their full names in
    /// their mode (runTests), each test case's outcome told as it ends (testFinished), and the run's end (runFinished). This
    /// assembly is compiled only where the project has the Test Framework.</summary>
    [NoAutoStaticsCleanup]
    public static partial class PassengerTests
    {
        private static TestRunnerApi api;
        private static Told told;

        [OnCodeInitializing]
        private static void Register()
        {
            if (!PassengerLink.MainEditor)
            {
                return;
            }
            api = ScriptableObject.CreateInstance<TestRunnerApi>();
            told = new Told();
            api.RegisterCallbacks(told);
            PassengerLink.Handle("tests", List);
            PassengerLink.Handle("runTests", Run);
        }

        [OnCodeDeinitializing]
        private static void Unregister()
        {
            if (api != null)
            {
                api.UnregisterCallbacks(told);
                Object.DestroyImmediate(api);
            }
        }

        /// <summary>Asks the framework for each mode's tests, told as each tree comes.</summary>
        private static JsonNode List(JsonObject asked)
        {
            foreach (TestMode mode in new[] { TestMode.EditMode, TestMode.PlayMode })
            {
                api.RetrieveTestList(mode, root => PassengerLink.Tell("testsListed", new JsonObject { ["mode"] = mode.ToString(), ["tests"] = Cases(root) }));
            }
            return new JsonObject();
        }

        /// <summary>The test cases under a tree's root: each by its full name, its own name and its assembly's.</summary>
        private static JsonArray Cases(ITestAdaptor root)
        {
            JsonArray cases = new JsonArray();
            Stack<(ITestAdaptor Test, string Assembly)> open = new Stack<(ITestAdaptor, string)>();
            open.Push((root, string.Empty));
            while (open.Count > 0)
            {
                (ITestAdaptor test, string assembly) = open.Pop();
                string holder = test.IsTestAssembly ? test.Name : assembly;
                if (!test.IsSuite && !test.HasChildren)
                {
                    cases.Add(new JsonObject { ["name"] = test.FullName, ["test"] = test.Name, ["assembly"] = holder });
                    continue;
                }
                foreach (ITestAdaptor child in test.Children.Reverse())
                {
                    open.Push((child, holder));
                }
            }
            return cases;
        }

        /// <summary>Runs the tests named, in the mode asked (Edit Mode by default), its outcomes told as they come.</summary>
        private static JsonNode Run(JsonObject asked)
        {
            string[] names = (asked["names"] as JsonArray)?.Select(n => n?.GetValue<string>()).Where(n => !string.IsNullOrEmpty(n)).ToArray();
            if (names is null || names.Length == 0)
            {
                throw new PassengerRefused("Passenger named no test to run");
            }
            TestMode mode = asked["mode"]?.GetValue<string>() == nameof(TestMode.PlayMode) ? TestMode.PlayMode : TestMode.EditMode;
            string run = api.Execute(new ExecutionSettings(new Filter { testMode = mode, testNames = names }));
            return new JsonObject { ["run"] = run };
        }

        /// <summary>The framework's word of a run, told to Passenger.</summary>
        private sealed class Told : ICallbacks
        {
            public void RunStarted(ITestAdaptor testsToRun) => PassengerLink.Tell("runStarted", new JsonObject { ["count"] = testsToRun.TestCaseCount });

            public void RunFinished(ITestResultAdaptor result) =>
                PassengerLink.Tell("runFinished", new JsonObject { ["status"] = result.TestStatus.ToString(), ["duration"] = result.Duration });

            public void TestStarted(ITestAdaptor test)
            {
            }

            public void TestFinished(ITestResultAdaptor result)
            {
                if (result.Test.IsSuite || result.Test.HasChildren)
                {
                    return;
                }
                PassengerLink.Tell("testFinished", new JsonObject
                {
                    ["name"] = result.Test.FullName,
                    ["status"] = result.TestStatus.ToString(),
                    ["message"] = result.Message ?? string.Empty,
                    ["stack"] = result.StackTrace ?? string.Empty,
                    ["output"] = result.Output ?? string.Empty,
                    ["duration"] = result.Duration,
                });
            }
        }
    }
}
