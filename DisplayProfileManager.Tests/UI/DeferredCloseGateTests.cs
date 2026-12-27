using Microsoft.VisualStudio.TestTools.UnitTesting;

using DisplayProfileManager.UI.Windows;

namespace DisplayProfileManager.Tests.UI
{
    [TestClass]
    public class DeferredCloseGateTests
    {
        [TestMethod]
        [TestCategory("Unit")]
        public void Idle_ClosesAtOnce()
        {
            var gate = new DeferredCloseGate();
            Assert.IsFalse(gate.TryDeferClose());
            Assert.IsTrue(gate.TryBegin());
            Assert.IsFalse(gate.FinishAndTakeClose());
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void Saving_RefusesASecondSave()
        {
            var gate = new DeferredCloseGate();
            Assert.IsTrue(gate.TryBegin());
            Assert.IsFalse(gate.TryBegin());
            gate.FinishAndTakeClose();
            Assert.IsTrue(gate.TryBegin());
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void CloseWhileSaving_HappensOnceAfterTheSave()
        {
            var gate = new DeferredCloseGate();
            gate.TryBegin();
            Assert.IsTrue(gate.TryDeferClose());
            Assert.IsTrue(gate.TryDeferClose());
            Assert.IsTrue(gate.FinishAndTakeClose());
            Assert.IsFalse(gate.TryDeferClose());
            gate.TryBegin();
            Assert.IsFalse(gate.FinishAndTakeClose());
        }
    }
}
