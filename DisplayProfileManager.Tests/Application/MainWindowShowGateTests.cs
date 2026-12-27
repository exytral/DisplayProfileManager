using System;
using System.IO;

using Microsoft.VisualStudio.TestTools.UnitTesting;

using DisplayProfileManager.Application;

namespace DisplayProfileManager.Tests.Application
{
    [TestClass]
    public class MainWindowShowGateTests
    {
        [TestMethod]
        [TestCategory("Unit")]
        public void RequestShow_BeforeReady_DefersUntilReady()
        {
            var gate = new MainWindowShowGate();
            int shows = 0;

            gate.RequestShow(() => shows++);

            Assert.AreEqual(0, shows);
            Assert.IsTrue(gate.MarkReady(showOnStartup: false));
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void RequestShow_SeveralBeforeReady_ShowOnce()
        {
            var gate = new MainWindowShowGate();
            int shows = 0;

            gate.RequestShow(() => shows++);
            gate.RequestShow(() => shows++);
            gate.RequestShow(() => shows++);

            Assert.AreEqual(0, shows);
            Assert.IsTrue(gate.MarkReady(showOnStartup: false));
            Assert.IsFalse(gate.MarkReady(showOnStartup: false));
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void MarkReady_NoRequest_FollowsStartupChoice()
        {
            Assert.IsFalse(new MainWindowShowGate().MarkReady(showOnStartup: false));
            Assert.IsTrue(new MainWindowShowGate().MarkReady(showOnStartup: true));
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void RequestShow_AfterReady_ShowsImmediately()
        {
            var gate = new MainWindowShowGate();
            gate.MarkReady(showOnStartup: false);
            int shows = 0;

            gate.RequestShow(() => shows++);

            Assert.AreEqual(1, shows);
            Assert.IsTrue(gate.IsReady);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void RequestShow_NullAction_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => new MainWindowShowGate().RequestShow(null));

        [TestMethod]
        [TestCategory("Unit")]
        public void App_LoadsThemeBeforeMarkingReady()
        {
            string source = File.ReadAllText(FindRepositoryFile(Path.Combine("DisplayProfileManager", "App.xaml.cs")));

            int init = source.IndexOf("await InitializeApplicationAsync();", StringComparison.Ordinal);
            int ready = source.IndexOf("_showGate.MarkReady(", StringComparison.Ordinal);
            int initBody = source.IndexOf("private async Task InitializeApplicationAsync()", StringComparison.Ordinal);
            int theme = source.IndexOf("_themeService.InitializeTheme();", initBody, StringComparison.Ordinal);
            int nextMethod = source.IndexOf("\n        private ", initBody, StringComparison.Ordinal);

            Assert.IsTrue(init >= 0 && ready > init, "startup must finish InitializeApplicationAsync before MarkReady");
            Assert.IsTrue(initBody >= 0 && theme > initBody && theme < nextMethod, "InitializeApplicationAsync must load the theme");
            Assert.AreEqual(1, CountOccurrences(source, "_showGate.MarkReady("));
        }

        private static int CountOccurrences(string text, string value)
        {
            int count = 0;
            for (int i = text.IndexOf(value, StringComparison.Ordinal); i >= 0; i = text.IndexOf(value, i + value.Length, StringComparison.Ordinal))
                count++;
            return count;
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
