using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

using Microsoft.VisualStudio.TestTools.UnitTesting;

using DisplayProfileManager.Integration;

namespace DisplayProfileManager.Tests.Integration
{
    [TestClass]
    public class AutoStartTaskXmlIsolationTests
    {
        [TestMethod]
        [TestCategory("Unit")]
        public void Overlap_UsesSeparateFilesAndRemovesThem()
        {
            var paths = new List<string>();

            var result = AutoStartService.RunStagedTaskXml("A", outer =>
            {
                paths.Add(outer);
                Assert.AreEqual(AutoStartOperationResult.Canceled, AutoStartService.RunStagedTaskXml("B", inner =>
                {
                    paths.Add(inner);
                    Assert.AreEqual("A", File.ReadAllText(outer));
                    Assert.AreEqual("B", File.ReadAllText(inner));
                    return AutoStartOperationResult.Canceled;
                }));
                Assert.ThrowsExactly<InvalidOperationException>(() => AutoStartService.RunStagedTaskXml("C", failed =>
                {
                    paths.Add(failed);
                    throw new InvalidOperationException();
                }));

                CollectionAssert.AreEqual(new byte[] { 0xFF, 0xFE, 0x41, 0x00 }, File.ReadAllBytes(outer));
                return AutoStartOperationResult.Success;
            });

            Assert.AreEqual(AutoStartOperationResult.Success, result);
            Assert.AreEqual(3, paths.Select(Path.GetDirectoryName).Distinct().Count());
            foreach (string path in paths)
            {
                Assert.IsFalse(Directory.Exists(Path.GetDirectoryName(path)), path);
            }
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void ExceptionsAndCancellation_AlwaysCleanup()
        {
            foreach (bool duringWrite in new[] { true, false })
            {
                int cleaned = 0;
                Assert.ThrowsExactly<InvalidOperationException>(() =>
                    AutoStartService.StageTaskXml(
                        "xml",
                        () => "synthetic",
                        (p, xml) => { if (duringWrite) throw new InvalidOperationException(); },
                        p => throw new InvalidOperationException(),
                        p => cleaned++));
                Assert.AreEqual(1, cleaned);
            }
            foreach (var exit in new[] { AutoStartOperationResult.Canceled, AutoStartOperationResult.Failed })
            {
                int cleaned = 0;
                var result = AutoStartService.StageTaskXml("xml", () => "synthetic", (p, xml) => Assert.AreEqual("xml", xml), p => exit, p => cleaned++);
                Assert.AreEqual(exit, result);
                Assert.AreEqual(1, cleaned);
            }
        }
    }
}
