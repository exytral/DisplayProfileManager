using System;
using System.IO;
using System.Xml.Linq;

using Microsoft.VisualStudio.TestTools.UnitTesting;
using NLog;
using NLog.Config;

namespace DisplayProfileManager.Tests.Application
{
    [TestClass]
    public class LogRetentionTests
    {
        [TestMethod]
        [TestCategory("Unit")]
        [DataRow("DisplayProfileManager.Test", "", "DisplayProfileManager", 30)]
        [DataRow("DisplayProfileManager.DisplayEventEvidence", "Evidence", "DisplayEvents", 7)]
        public void Startup_DeletesOnlyLogsOlderThanTheLimit(string logger, string folder, string prefix, int days)
        {
            string root = Directory.CreateTempSubdirectory("dpm-logs-").FullName;
            try
            {
                string logs = Directory.CreateDirectory(Path.Combine(root, folder)).FullName;
                string old = CreateLog(logs, prefix, days + 5);
                string recent = CreateLog(logs, prefix, days - 2);

                var document = XDocument.Load(Path.Combine(AppContext.BaseDirectory, "NLog.config"));
                foreach (var attribute in document.Descendants().Attributes())
                    attribute.Value = attribute.Value.Replace("${specialfolder:folder=ApplicationData}/DisplayProfileManager/Logs", root);

                Assert.IsFalse(document.ToString().Contains("specialfolder", StringComparison.Ordinal));
                using (var factory = new LogFactory())
                using (var reader = new StringReader(document.ToString()))
                {
                    factory.Configuration = new XmlLoggingConfiguration(reader, null, factory);
                    factory.GetLogger(logger).Info("Started");
                    factory.Flush();
                }

                Assert.IsTrue(File.Exists(Path.Combine(logs, $"{prefix}-{DateTime.Now:yyyy-MM-dd}.log")));
                Assert.IsTrue(File.Exists(recent));
                Assert.IsFalse(File.Exists(old));
            }
            finally
            {
                Directory.Delete(root, recursive: true);
            }
        }

        private static string CreateLog(string folder, string prefix, int daysAgo)
        {
            var day = DateTime.Now.AddDays(-daysAgo);
            string path = Path.Combine(folder, $"{prefix}-{day:yyyy-MM-dd}.log");
            File.WriteAllText(path, "Old");
            File.SetCreationTime(path, day);
            File.SetLastWriteTime(path, day);
            return path;
        }
    }
}
