using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

using Microsoft.VisualStudio.TestTools.UnitTesting;

using DisplayProfileManager.Scripts;

namespace DisplayProfileManager.Tests.Scripts
{
    [TestClass]
    public class ScriptImportTests
    {
        [TestMethod]
        [TestCategory("Unit")]
        public async Task ImportScriptsAsync_PreservesSelectionOrderAndPartialFailures()
        {
            var inputs = new[] { "first.ps1", "broken.cmd", "third.exe" };
            var observed = new List<string>();

            var batch = await ScriptLibrary.ImportScriptsAsync(inputs, path =>
            {
                observed.Add(path);
                string imported = path == "broken.cmd" ? null : path.Replace(".exe", ".lnk");
                return Task.FromResult(imported);
            });

            CollectionAssert.AreEqual(inputs, observed);
            Assert.AreEqual(2, batch.ImportedCount);
            Assert.AreEqual(1, batch.FailedCount);
            Assert.AreEqual(3, batch.Results.Count);
            Assert.AreEqual("first.ps1", batch.Results[0].ImportedFileName);
            Assert.IsFalse(batch.Results[1].Success);
            Assert.AreEqual("third.lnk", batch.Results[2].ImportedFileName);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public async Task ImportScriptsAsync_SingleSelection_RemainsOneItemCase()
        {
            var batch = await ScriptLibrary.ImportScriptsAsync(["only.ps1"], path => Task.FromResult("only.ps1"));

            Assert.AreEqual(1, batch.ImportedCount);
            Assert.AreEqual(0, batch.FailedCount);
            Assert.AreEqual(1, batch.Results.Count);
            Assert.AreEqual("only.ps1", batch.Results.Single().ImportedFileName);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public async Task ImportScriptsAsync_ImporterException_FailsOnlyThatItemAndContinues()
        {
            var batch = await ScriptLibrary.ImportScriptsAsync(
                ["first.ps1", "throws.ps1", "last.ps1"],
                path => path == "throws.ps1" ? Task.FromException<string>(new InvalidOperationException("test failure")) : Task.FromResult(path));

            Assert.AreEqual(2, batch.ImportedCount);
            Assert.AreEqual(1, batch.FailedCount);
            Assert.AreEqual("last.ps1", batch.Results[2].ImportedFileName);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public async Task ImportScriptAsync_CopiesIntoLibraryUnderFreeName()
        {
            string folder = Directory.CreateTempSubdirectory("DPM-Scripts-").FullName;
            try
            {
                var library = new ScriptLibrary(folder);
                string script = Path.Combine(folder, "script.ps1");
                string program = Path.Combine(folder, "app.exe");
                File.WriteAllText(script, "1");
                File.WriteAllText(program, string.Empty);

                Assert.AreEqual("script.ps1", await library.ImportScriptAsync(script));
                Assert.AreEqual("script (1).ps1", await library.ImportScriptAsync(script));
                Assert.AreEqual("app.lnk", await library.ImportScriptAsync(program));
                Assert.AreEqual("app (1).lnk", await library.ImportScriptAsync(program));
                Assert.AreEqual("script.ps1", await library.ImportScriptAsync(Path.Combine(library.ScriptsFolderPath, "script.ps1")));
                Assert.IsNull(await library.ImportScriptAsync(Path.Combine(folder, "missing.ps1")));

                CollectionAssert.AreEquivalent(
                    new[] { "script.ps1", "script (1).ps1", "app.lnk", "app (1).lnk" },
                    Directory.GetFiles(library.ScriptsFolderPath).Select(Path.GetFileName).ToArray());
                Assert.AreEqual("1", File.ReadAllText(Path.Combine(library.ScriptsFolderPath, "script (1).ps1")));
            }
            finally
            {
                Directory.Delete(folder, recursive: true);
            }
        }
    }
}
