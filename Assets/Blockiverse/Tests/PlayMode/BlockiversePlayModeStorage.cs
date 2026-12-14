#if UNITY_EDITOR
using Blockiverse.Core;
using NUnit.Framework.Interfaces;
using UnityEngine.TestRunner;

[assembly: TestRunCallback(typeof(Blockiverse.Tests.BlockiversePlayModeStorage))]

namespace Blockiverse.Tests
{
    // Unity discovers this callback for both EditMode and PlayMode, including the
    // networking and platform test assemblies. A fixture would cover just its own assembly.
    public sealed class BlockiversePlayModeStorage : ITestRunCallback
    {
        public void RunStarted(ITest testsToRun) => BlockiversePlayerStorage.BeginTestRun();
        public void RunFinished(ITestResult testResults) => BlockiversePlayerStorage.EndTestRun();
        public void TestStarted(ITest test) { }
        public void TestFinished(ITestResult result) { }
    }
}
#endif
