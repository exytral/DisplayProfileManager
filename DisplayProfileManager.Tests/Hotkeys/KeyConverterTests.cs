using System.Windows.Input;

using Microsoft.VisualStudio.TestTools.UnitTesting;

using KeyConverter = DisplayProfileManager.Hotkeys.Interop.KeyConverter;

namespace DisplayProfileManager.Tests.Hotkeys
{
    [TestClass]
    public class KeyConverterTests
    {
        // ToVirtualKey / ToWpfKey

        [TestMethod]
        [TestCategory("Unit")]
        public void ToVirtualKey_LetterKey_ReturnsExpectedCode() => Assert.AreEqual(0x41, KeyConverter.ToVirtualKey(Key.A));

        [TestMethod]
        [TestCategory("Unit")]
        public void ToVirtualKey_FunctionKey_ReturnsExpectedCode() => Assert.AreEqual(0x70, KeyConverter.ToVirtualKey(Key.F1));

        [TestMethod]
        [TestCategory("Unit")]
        public void ToVirtualKey_UnmappedKey_ReturnsZero() => Assert.AreEqual(0, KeyConverter.ToVirtualKey(Key.ImeProcessed));

        [TestMethod]
        [TestCategory("Unit")]
        public void ToWpfKey_KnownVirtualKeyCode_ReturnsExpectedKey() => Assert.AreEqual(Key.A, KeyConverter.ToWpfKey(0x41));

        [TestMethod]
        [TestCategory("Unit")]
        public void ToWpfKey_UnknownVirtualKeyCode_ReturnsNone() => Assert.AreEqual(Key.None, KeyConverter.ToWpfKey(0xFFFF));

        [TestMethod]
        [TestCategory("Unit")]
        public void ToVirtualKey_ToWpfKey_RoundTripsForMappedKey()
        {
            var vk = KeyConverter.ToVirtualKey(Key.F5);

            Assert.AreEqual(Key.F5, KeyConverter.ToWpfKey(vk));
        }

        // ConvertModifierKeys / ConvertToModifierKeys

        [TestMethod]
        [TestCategory("Unit")]
        public void ConvertModifierKeys_SingleModifier_SetsExpectedBit() => Assert.AreEqual(0x0002u, KeyConverter.ConvertModifierKeys(ModifierKeys.Control));

        [TestMethod]
        [TestCategory("Unit")]
        public void ConvertModifierKeys_CombinedModifiers_SetsAllExpectedBits()
        {
            var combined = ModifierKeys.Control | ModifierKeys.Shift;

            Assert.AreEqual(0x0006u, KeyConverter.ConvertModifierKeys(combined));
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void ConvertModifierKeys_None_ReturnsZero() => Assert.AreEqual(0u, KeyConverter.ConvertModifierKeys(ModifierKeys.None));

        [TestMethod]
        [TestCategory("Unit")]
        public void ConvertToModifierKeys_CombinedBits_ReturnsExpectedModifiers()
        {
            var result = KeyConverter.ConvertToModifierKeys(0x0006u);

            Assert.AreEqual(ModifierKeys.Control | ModifierKeys.Shift, result);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void ModifierKeys_RoundTripThroughBothConversions_PreservesValue()
        {
            var original = ModifierKeys.Alt | ModifierKeys.Windows;

            var bits = KeyConverter.ConvertModifierKeys(original);
            var restored = KeyConverter.ConvertToModifierKeys(bits);

            Assert.AreEqual(original, restored);
        }

        // IsModifierKey

        [TestMethod]
        [TestCategory("Unit")]
        public void IsModifierKey_ShiftKey_ReturnsTrue() => Assert.IsTrue(KeyConverter.IsModifierKey(Key.LeftShift));

        [TestMethod]
        [TestCategory("Unit")]
        public void IsModifierKey_LetterKey_ReturnsFalse() => Assert.IsFalse(KeyConverter.IsModifierKey(Key.A));

        [TestMethod]
        [TestCategory("Unit")]
        public void IsLockKey_LockKeys_ReturnsTrue()
        {
            Assert.IsTrue(KeyConverter.IsLockKey(Key.CapsLock));
            Assert.IsTrue(KeyConverter.IsLockKey(Key.Capital));
            Assert.IsTrue(KeyConverter.IsLockKey(Key.NumLock));
            Assert.IsTrue(KeyConverter.IsLockKey(Key.Scroll));
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void IsLockKey_RegularAndModifierKeys_ReturnsFalse()
        {
            Assert.IsFalse(KeyConverter.IsLockKey(Key.A));
            Assert.IsFalse(KeyConverter.IsLockKey(Key.LeftShift));
            Assert.IsFalse(KeyConverter.IsLockKey(Key.System));
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void IsModifierKey_LockKeysWhenDisallowed_ReturnsTrue()
        {
            Assert.IsTrue(KeyConverter.IsModifierKey(Key.CapsLock));
            Assert.IsTrue(KeyConverter.IsModifierKey(Key.NumLock));
            Assert.IsTrue(KeyConverter.IsModifierKey(Key.Scroll));
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void IsModifierKey_LockKeysWhenAllowed_ReturnsFalse()
        {
            Assert.IsFalse(KeyConverter.IsModifierKey(Key.CapsLock, allowLockKeys: true));
            Assert.IsFalse(KeyConverter.IsModifierKey(Key.NumLock, allowLockKeys: true));
            Assert.IsFalse(KeyConverter.IsModifierKey(Key.Scroll, allowLockKeys: true));
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void IsModifierKey_RealModifiersWhenLockKeysAllowed_StayTrue()
        {
            foreach (var key in new[]
            {
                Key.LeftShift, Key.RightShift,
                Key.LeftCtrl, Key.RightCtrl,
                Key.LeftAlt, Key.RightAlt,
                Key.LWin, Key.RWin,
                Key.System
            })
            {
                Assert.IsTrue(KeyConverter.IsModifierKey(key, allowLockKeys: true));
            }
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void GetDisplayName_LockKeys_ReturnsReadableNames()
        {
            Assert.AreEqual("Caps Lock", KeyConverter.GetDisplayName(Key.CapsLock));
            Assert.AreEqual("Num Lock", KeyConverter.GetDisplayName(Key.NumLock));
            Assert.AreEqual("Scroll Lock", KeyConverter.GetDisplayName(Key.Scroll));
        }
    }
}
