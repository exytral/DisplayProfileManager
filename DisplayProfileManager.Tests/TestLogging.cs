using System.Linq;

using Microsoft.VisualStudio.TestTools.UnitTesting;

using NLog;
using NLog.Config;
using NLog.Targets;

namespace DisplayProfileManager.Tests
{
    [TestClass]
    public static class TestLogging
    {
        [AssemblyInitialize]
        public static void KeepLogsOutOfAppData(TestContext context)
        {
            LogManager.Configuration = new LoggingConfiguration();

            // Registers the pack:// scheme that XAML resources use, so no test depends on another one starting WPF
            System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(typeof(System.Windows.Application).TypeHandle);
        }
    }

    [TestClass]
    public class TestLoggingTests
    {
        [TestMethod]
        [TestCategory("Unit")]
        public void TestRun_WritesNoLogFiles() => Assert.IsFalse(LogManager.Configuration.AllTargets.OfType<FileTarget>().Any());
    }
}
