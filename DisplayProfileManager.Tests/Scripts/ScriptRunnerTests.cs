using System;
using System.Diagnostics;

using Microsoft.VisualStudio.TestTools.UnitTesting;

using DisplayProfileManager.Scripts;

namespace DisplayProfileManager.Tests.Scripts
{
    [TestClass]
    public class ScriptRunnerTests
    {
        [TestMethod]
        [TestCategory("Unit")]
        public void BuildProcessStartInfo_Executable_PreservesRawQuotedArgumentsWithoutRedirects()
        {
            const string arguments = "--name \"A B\" --mode=test";

            var startInfo = ScriptRunner.BuildProcessStartInfo(@"C:\Temp Folder\app.exe", arguments);

            Assert.AreEqual(@"C:\Temp Folder\app.exe", startInfo.FileName);
            Assert.AreEqual(arguments, startInfo.Arguments);
            Assert.IsFalse(startInfo.UseShellExecute);
            Assert.IsTrue(startInfo.CreateNoWindow);
            Assert.IsFalse(startInfo.RedirectStandardError);
            Assert.IsFalse(startInfo.RedirectStandardOutput);
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow("ps1", "powershell.exe", "-ExecutionPolicy Bypass -File ")]
        [DataRow("cmd", "cmd.exe", "/c ")]
        [DataRow("bat", "cmd.exe", "/c ")]
        [DataRow("py", "python.exe", "")]
        [DataRow("vbs", "cscript.exe", "/nologo ")]
        [DataRow("js", "cscript.exe", "/nologo ")]
        [DataRow("ahk", "autohotkey.exe", "")]
        public void BuildProcessStartInfo_Script_QuotesPathAndPreservesArguments(string extension, string program, string prefix)
        {
            const string arguments = "-Name \"A B\" -Literal '\"quoted\"'";

            var startInfo = ScriptRunner.BuildProcessStartInfo($@"C:\Temp Folder\script.{extension}", arguments);

            Assert.AreEqual(program, startInfo.FileName);
            Assert.AreEqual($"{prefix}\"C:\\Temp Folder\\script.{extension}\" {arguments}", startInfo.Arguments);
            Assert.IsFalse(startInfo.UseShellExecute);
            Assert.IsFalse(startInfo.RedirectStandardError);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void BuildProcessStartInfo_ShellLink_UsesShellWithoutRedirects()
        {
            const string arguments = "--name \"A B\"";

            var startInfo = ScriptRunner.BuildProcessStartInfo(@"C:\Temp Folder\app.lnk", arguments);

            Assert.AreEqual(@"C:\Temp Folder\app.lnk", startInfo.FileName);
            Assert.AreEqual(arguments, startInfo.Arguments);
            Assert.IsTrue(startInfo.UseShellExecute);
            Assert.IsFalse(startInfo.CreateNoWindow);
            Assert.IsFalse(startInfo.RedirectStandardError);
            Assert.IsFalse(startInfo.RedirectStandardOutput);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void StartProcess_Success_DisposesProcessHandleExactlyOnce()
        {
            var disposable = new TrackingDisposable();
            ProcessStartInfo observed = null;
            var startInfo = new ProcessStartInfo("synthetic.exe");

            ScriptRunner.StartProcess(
                startInfo,
                candidate =>
                {
                    observed = candidate;
                    return disposable;
                });

            Assert.AreSame(startInfo, observed);
            Assert.AreEqual(1, disposable.DisposeCount);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void StartProcess_StartFailure_PropagatesToExistingCallerCatch()
        {
            var startInfo = new ProcessStartInfo("synthetic.exe");

            Assert.ThrowsExactly<InvalidOperationException>(() => ScriptRunner.StartProcess(startInfo, _ => throw new InvalidOperationException("synthetic start failure")));
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void StartProcess_NullProcessResult_Completes()
        {
            var startInfo = new ProcessStartInfo("synthetic.lnk");

            ScriptRunner.StartProcess(startInfo, _ => null);
        }

        private sealed class TrackingDisposable : IDisposable
        {
            public int DisposeCount { get; private set; }

            public void Dispose() => DisposeCount++;
        }
    }
}
