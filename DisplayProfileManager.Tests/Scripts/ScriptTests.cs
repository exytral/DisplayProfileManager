using System.IO;

using Microsoft.VisualStudio.TestTools.UnitTesting;

using DisplayProfileManager.Scripts;
using DisplayProfileManager.Scripts.Models;

namespace DisplayProfileManager.Tests.Scripts
{
    [TestClass]
    public class ScriptTests
    {
        [TestMethod]
        [TestCategory("Unit")]
        public void Script_DefaultValues_AreCorrect()
        {
            var script = new Script();

            Assert.AreEqual(string.Empty, script.FileName);
            Assert.AreEqual(string.Empty, script.Arguments);
            Assert.IsTrue(script.IsEnabled, "Individual scripts must default to enabled so existing profiles without IsEnabled set remain active.");
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow("script.ps1", "", true, "script.ps1")]
        [DataRow("script.ps1", "--flag", true, "script.ps1 --flag")]
        [DataRow("test script.ps1", "", true, "\"test script.ps1\"")]
        [DataRow("test script.ps1", "-x", true, "\"test script.ps1\" -x")]
        [DataRow("script.ps1", "", false, "script.ps1")]
        public void Script_ToString_ShowsCommandLine(string fileName, string arguments, bool enabled, string expected) => Assert.AreEqual(expected, new Script(fileName, arguments, enabled).ToString());

        [TestMethod]
        [TestCategory("Unit")]
        public void ScriptSandboxResolver_AcceptsCanonicalPathInsideSandbox()
        {
            string root = Path.Combine(Path.GetTempPath(), "DpmScriptSandbox");
            Assert.IsTrue(ScriptLibrary.TryResolveSandboxedScriptPath(root, @"nested\..\safe.ps1", out string resolved));
            Assert.AreEqual(Path.GetFullPath(Path.Combine(root, "safe.ps1")), resolved);
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow(@"..\outside.ps1")]
        [DataRow("../outside.ps1")]
        [DataRow(@"..\DpmScriptSandbox2\outside.ps1")]
        [DataRow(@"C:\outside.ps1")]
        [DataRow(".")]
        [DataRow("")]
        [DataRow("  ")]
        [DataRow(null)]
        public void ScriptSandboxResolver_RejectsPathsOutsideSandbox(string fileName)
        {
            Assert.IsFalse(ScriptLibrary.TryResolveSandboxedScriptPath(Path.Combine(Path.GetTempPath(), "DpmScriptSandbox"), fileName, out string resolved));
            Assert.IsNull(resolved);
        }
    }
}
