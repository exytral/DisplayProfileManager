using System;
using System.IO;
using System.Text.RegularExpressions;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace DisplayProfileManager.Tests.Application
{
    [TestClass]
    public class DeveloperShellRuntimeSafetyTests
    {
        [TestMethod]
        [TestCategory("Unit")]
        public void DevBuild_UnshellFailureAbortsBeforeRestoreReregisterAndLaunch()
        {
            string script = File.ReadAllText(FindRepositoryFile("dev-build.ps1"));

            int exitCapture = script.IndexOf("$unshellExitCode = $LASTEXITCODE", StringComparison.Ordinal);
            int failureGuard = script.IndexOf("$unshellExitCode -ne 0 -and $unshellExitCode -ne 2", StringComparison.Ordinal);
            int restore = script.IndexOf("Restoring NuGet packages...", StringComparison.Ordinal);
            int developerRegistration = script.IndexOf("& $exe --shell-dev", StringComparison.Ordinal);
            int launch = script.IndexOf("Launching dev instance...", StringComparison.Ordinal);

            Assert.IsTrue(exitCapture >= 0);
            Assert.IsTrue(failureGuard > exitCapture);
            Assert.IsTrue(restore > failureGuard);
            Assert.IsTrue(developerRegistration > failureGuard);
            Assert.IsTrue(launch > failureGuard);

            string guardedSection = script[failureGuard..restore];

            StringAssert.Contains(guardedSection, "abort");
            StringAssert.Contains(guardedSection, "exit 1");
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void RegisterAndUnregister_NotifyTheShell()
        {
            string code = File.ReadAllText(FindRepositoryFile(Path.Combine("DisplayProfileManager", "Integration", "ShellExtensionRegistrar.cs")));

            foreach (string message in new[] { "$\"Registered", "\"Unregistered" })
            {
                StringAssert.Matches(code, new Regex(@"NotifyAssociationChanged\(\);\s+_logger\.Info\(" + Regex.Escape(message)));
            }
        }

        private static string FindRepositoryFile(string relativePath)
        {
            foreach (string start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
            {
                var directory = new DirectoryInfo(start);
                while (directory != null)
                {
                    string candidate = Path.Combine(directory.FullName, relativePath);
                    if (File.Exists(candidate))
                    {
                        return candidate;
                    }

                    directory = directory.Parent;
                }
            }

            throw new FileNotFoundException($"Repository file not found: {relativePath}");
        }
    }
}
