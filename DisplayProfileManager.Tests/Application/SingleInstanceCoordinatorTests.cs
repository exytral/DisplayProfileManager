using System;
using System.Threading;
using System.Threading.Tasks;

using Microsoft.VisualStudio.TestTools.UnitTesting;

using DisplayProfileManager.Application;

namespace DisplayProfileManager.Tests.Application
{
    [TestClass]
    public class SingleInstanceCoordinatorTests
    {
        [TestMethod]
        [TestCategory("Unit")]
        [Timeout(15000)]
        public void SecondLaunch_IsRefusedAndShowsFirstWindow()
        {
            string id = Guid.NewGuid().ToString("N");
            using var shown = new ManualResetEventSlim();
            using (var first = new SingleInstanceCoordinator($"DPM_Test_{id}", $"DPM_TestShow_{id}"))
            {
                Assert.IsTrue(first.AcquireNormalAuthority(() =>
                {
                    shown.Set();
                    return Task.CompletedTask;
                }));

                using var second = new SingleInstanceCoordinator($"DPM_Test_{id}", $"DPM_TestShow_{id}");
                Assert.IsFalse(second.AcquireNormalAuthority(() => Task.CompletedTask));

                Assert.IsTrue(EventWaitHandle.TryOpenExisting($"DPM_TestShow_{id}", out var show));
                using (show)
                    show.Set();
                Assert.IsTrue(shown.Wait(5000));
            }

            using var next = new SingleInstanceCoordinator($"DPM_Test_{id}", $"DPM_TestShow_{id}");
            Assert.IsTrue(next.AcquireNormalAuthority(() => Task.CompletedTask));
        }
    }
}
