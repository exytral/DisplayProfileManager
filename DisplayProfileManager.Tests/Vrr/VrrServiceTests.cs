using System;
using System.Collections.Generic;
using System.Linq;

using Microsoft.VisualStudio.TestTools.UnitTesting;

using DisplayProfileManager.Displays.Models;
using DisplayProfileManager.Vrr;
using DisplayProfileManager.Vrr.Models;

namespace DisplayProfileManager.Tests.Vrr
{
    [TestClass]
    public class VrrServiceTests
    {
        [TestMethod]
        [TestCategory("Unit")]
        public void GetCapability_NoBackendAvailable_IsUnavailable()
        {
            var first = new FakeBackend(VrrCapability.Unavailable, [VrrMode.On]);
            var second = new FakeBackend(VrrCapability.Unavailable, [VrrMode.Off]);
            var service = new VrrService([first, second]);

            var capability = service.GetCapability();

            Assert.IsFalse(capability.IsAvailable);
            Assert.AreEqual(1, first.CapabilityCalls);
            Assert.AreEqual(1, second.CapabilityCalls);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void GetCapability_SingleBackend_ReportsItsTechnology()
        {
            var service = new VrrService([new FakeBackend(_nvidia), new FakeBackend(VrrCapability.Unavailable)]);

            var capability = service.GetCapability();

            Assert.IsTrue(capability.IsAvailable);
            Assert.AreEqual("NVIDIA G-SYNC", capability.Technology);
            Assert.IsTrue(capability.SupportsFullscreenOnly);
            Assert.AreEqual(VrrMode.Off, capability.CurrentMode);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void GetCapability_SingleBackendClaimingFullscreenOnlyWithoutMode_ClearsSupportsFullscreenOnly()
        {
            var inconsistent = new FakeBackend(new VrrCapability(
                true,
                "Inconsistent VRR",
                SupportsFullscreenOnly: true,
                VrrMode.On,
                SupportedGlobalModes: [VrrMode.Off, VrrMode.On]));
            var service = new VrrService([inconsistent]);

            var capability = service.GetCapability();

            Assert.IsTrue(capability.IsAvailable);
            Assert.IsFalse(capability.SupportsFullscreenOnly);
            Assert.IsFalse(capability.SupportsGlobalMode(VrrMode.OnFullscreenOnly));
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void GetCapability_SupportsFullscreenOnlyFalseWithFullscreenMode_StripsFullscreenOnlyModeOnSingleAndMultiBackend()
        {
            var singleInconsistent = new FakeBackend(new VrrCapability(
                true,
                "Inconsistent VRR",
                SupportsFullscreenOnly: false,
                VrrMode.On,
                SupportedGlobalModes: [VrrMode.Off, VrrMode.On, VrrMode.OnFullscreenOnly]));
            var singleService = new VrrService([singleInconsistent]);

            var singleCap = singleService.GetCapability();
            Assert.IsTrue(singleCap.IsAvailable);
            Assert.IsFalse(singleCap.SupportsFullscreenOnly);
            Assert.IsFalse(singleCap.SupportsGlobalMode(VrrMode.OnFullscreenOnly));
            CollectionAssert.AreEqual(new[] { VrrMode.Off, VrrMode.On }, singleCap.SupportedGlobalModes.ToArray());

            var other = new FakeBackend(new VrrCapability(
                true,
                "Secondary VRR",
                SupportsFullscreenOnly: false,
                VrrMode.On,
                SupportedGlobalModes: [VrrMode.Off, VrrMode.On]));
            var multiService = new VrrService([singleInconsistent, other]);

            var multiCap = multiService.GetCapability();
            Assert.IsTrue(multiCap.IsAvailable);
            Assert.IsFalse(multiCap.SupportsFullscreenOnly);
            Assert.IsFalse(multiCap.SupportsGlobalMode(VrrMode.OnFullscreenOnly));
            CollectionAssert.AreEqual(new[] { VrrMode.Off, VrrMode.On }, multiCap.SupportedGlobalModes.ToArray());
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void GetCapability_FullscreenOnlyOnlyBackendWithSupportsFullscreenOnlyFalse_IsExcluded()
        {
            var fullscreenOnlyInconsistent = new FakeBackend(new VrrCapability(
                true,
                "Inconsistent VRR",
                SupportsFullscreenOnly: false,
                VrrMode.OnFullscreenOnly,
                SupportedGlobalModes: [VrrMode.OnFullscreenOnly]));

            var singleCap = new VrrService([fullscreenOnlyInconsistent]).GetCapability();
            Assert.IsFalse(singleCap.IsAvailable);

            var valid = new FakeBackend(new VrrCapability(
                true,
                "Secondary VRR",
                SupportsFullscreenOnly: false,
                VrrMode.On,
                SupportedGlobalModes: [VrrMode.Off, VrrMode.On]));

            var multiCap = new VrrService([fullscreenOnlyInconsistent, valid]).GetCapability();
            Assert.IsTrue(multiCap.IsAvailable);
            Assert.AreEqual("Secondary VRR", multiCap.Technology);
            Assert.AreEqual(VrrMode.On, multiCap.CurrentMode);
            CollectionAssert.AreEqual(new[] { VrrMode.Off, VrrMode.On }, multiCap.SupportedGlobalModes.ToArray());
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void GetCapability_CurrentModeNotInEffectiveModes_ClearsCurrentModeToNull()
        {
            var strippedModeBackend = new FakeBackend(new VrrCapability(
                true,
                "Inconsistent VRR",
                SupportsFullscreenOnly: false,
                VrrMode.OnFullscreenOnly,
                SupportedGlobalModes: [VrrMode.Off, VrrMode.On, VrrMode.OnFullscreenOnly]));

            var singleStrippedCap = new VrrService([strippedModeBackend]).GetCapability();
            Assert.IsTrue(singleStrippedCap.IsAvailable);
            Assert.IsNull(singleStrippedCap.CurrentMode);
            CollectionAssert.AreEqual(new[] { VrrMode.Off, VrrMode.On }, singleStrippedCap.SupportedGlobalModes.ToArray());

            var undeclaredCurrentBackend = new FakeBackend(new VrrCapability(
                true,
                "Inconsistent VRR",
                SupportsFullscreenOnly: true,
                VrrMode.OnFullscreenOnly,
                SupportedGlobalModes: [VrrMode.Off, VrrMode.On]));

            var singleUndeclaredCap = new VrrService([undeclaredCurrentBackend]).GetCapability();
            Assert.IsTrue(singleUndeclaredCap.IsAvailable);
            Assert.IsNull(singleUndeclaredCap.CurrentMode);

            var secondStrippedBackend = new FakeBackend(new VrrCapability(
                true,
                "Secondary VRR",
                SupportsFullscreenOnly: false,
                VrrMode.OnFullscreenOnly,
                SupportedGlobalModes: [VrrMode.Off, VrrMode.On, VrrMode.OnFullscreenOnly]));

            var multiStrippedCap = new VrrService([strippedModeBackend, secondStrippedBackend]).GetCapability();
            Assert.IsTrue(multiStrippedCap.IsAvailable);
            Assert.IsFalse(multiStrippedCap.SupportsFullscreenOnly);
            Assert.IsNull(multiStrippedCap.CurrentMode);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void GetCapability_ConflictingBackendModes_DoesNotMergeConflictingModes()
        {
            var first = new FakeBackend(new VrrCapability(
                true,
                "NVIDIA G-SYNC",
                true,
                VrrMode.On,
                HasNvidia: true,
                NvidiaCurrentMode: VrrMode.On,
                SupportedGlobalModes: [VrrMode.Off, VrrMode.On, VrrMode.OnFullscreenOnly]));
            var second = new FakeBackend(new VrrCapability(true, "Secondary VRR", false, VrrMode.Off, SupportedGlobalModes: [VrrMode.Off, VrrMode.On]));
            var service = new VrrService([first, second]);

            var capability = service.GetCapability();

            Assert.IsTrue(capability.IsAvailable);
            Assert.IsNull(capability.CurrentMode);
            Assert.AreEqual(VrrMode.On, capability.NvidiaCurrentMode);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void GetCapability_KnownAndUnknownModes_ReturnsNullCurrentMode()
        {
            var first = new FakeBackend(new VrrCapability(
                true,
                "NVIDIA G-SYNC",
                true,
                VrrMode.On,
                HasNvidia: true,
                NvidiaCurrentMode: VrrMode.On,
                SupportedGlobalModes: [VrrMode.Off, VrrMode.On, VrrMode.OnFullscreenOnly]));
            var second = new FakeBackend(new VrrCapability(true, "Secondary VRR", false, null, SupportedGlobalModes: [VrrMode.Off, VrrMode.On]));
            var service = new VrrService([first, second]);

            var capability = service.GetCapability();

            Assert.IsTrue(capability.IsAvailable);
            Assert.IsNull(capability.CurrentMode);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void GetCapability_AvailableWithNoGlobalSupport_IsUnavailable()
        {
            var perDisplayOnly = new FakeBackend(new VrrCapability(true, "Per-Display VRR", false, VrrMode.On, SupportedGlobalModes: []));
            var service = new VrrService([perDisplayOnly]);

            var capability = service.GetCapability();

            Assert.IsFalse(capability.IsAvailable);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void GetCapability_DifferentSupportedModeSets_DerivesCapabilityFromSupportingBackendsOnly()
        {
            var perDisplayOnly = new FakeBackend(new VrrCapability(true, "Per-Display VRR", false, VrrMode.Off, SupportedGlobalModes: []));
            var globalOnly = new FakeBackend(new VrrCapability(true, "Global VRR", false, VrrMode.On, SupportedGlobalModes: [VrrMode.On]));
            var nvidia = new FakeBackend(new VrrCapability(
                true,
                "NVIDIA G-SYNC",
                true,
                VrrMode.On,
                HasNvidia: true,
                NvidiaCurrentMode: VrrMode.On,
                SupportedGlobalModes: [VrrMode.Off, VrrMode.On, VrrMode.OnFullscreenOnly]));
            var service = new VrrService([perDisplayOnly, globalOnly, nvidia]);

            var capability = service.GetCapability();

            Assert.IsTrue(capability.IsAvailable);
            Assert.IsTrue(capability.SupportsFullscreenOnly);
            Assert.AreEqual(VrrMode.On, capability.CurrentMode);
            Assert.IsTrue(capability.SupportsGlobalMode(VrrMode.Off));
            Assert.IsTrue(capability.SupportsGlobalMode(VrrMode.On));
            Assert.IsTrue(capability.SupportsGlobalMode(VrrMode.OnFullscreenOnly));
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void ApplyVrrSettings_AvailableWithNoGlobalSupport_SkipsBackendAndFails()
        {
            var perDisplayOnly = new FakeBackend(new VrrCapability(true, "Per-Display VRR", false, null, SupportedGlobalModes: []));
            var service = new VrrService([perDisplayOnly]);

            bool result = service.ApplyVrrSettings(new VrrSetting { Enabled = true, Mode = VrrMode.On });

            Assert.IsFalse(result);
            Assert.AreEqual(0, perDisplayOnly.Applied.Count);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void ApplyVrrSettings_UndefinedMode_ReturnsFalseWithoutProbingBackends()
        {
            var backend = new FakeBackend(_nvidia);
            var service = new VrrService([backend]);

            bool result = service.ApplyVrrSettings(new VrrSetting { Enabled = true, Mode = (VrrMode)99 });

            Assert.IsFalse(result);
            Assert.AreEqual(0, backend.CapabilityCalls);
            Assert.AreEqual(0, backend.Applied.Count);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void ApplyVrrSettings_FullscreenOnly_RoutesOnlyToSupportingBackend()
        {
            var nvidia = new FakeBackend(_nvidia);
            var secondary = new FakeBackend(_secondary);
            var service = new VrrService([nvidia, secondary]);

            bool result = service.ApplyVrrSettings(new VrrSetting { Enabled = true, Mode = VrrMode.OnFullscreenOnly });

            Assert.IsTrue(result);
            CollectionAssert.AreEqual(new List<VrrMode> { VrrMode.OnFullscreenOnly }, nvidia.Applied);
            CollectionAssert.AreEqual(new List<VrrMode>(), secondary.Applied);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void ApplyVrrSettings_MixedAvailability_AppliesOnlyToAvailableBackends()
        {
            var unavailable = new FakeBackend(VrrCapability.Unavailable, [VrrMode.On]);
            var secondary = new FakeBackend(_secondary);
            var service = new VrrService([unavailable, secondary]);

            bool result = service.ApplyVrrSettings(new VrrSetting { Enabled = true, Mode = VrrMode.On });

            Assert.IsTrue(result);
            Assert.AreEqual(1, unavailable.CapabilityCalls);
            CollectionAssert.AreEqual(new List<VrrMode>(), unavailable.Applied);
            CollectionAssert.AreEqual(new List<VrrMode> { VrrMode.On }, secondary.Applied);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void ApplyVrrSettings_NoCapableBackend_Fails()
        {
            var backend = new FakeBackend(VrrCapability.Unavailable, [VrrMode.On]);
            var service = new VrrService([backend]);

            bool result = service.ApplyVrrSettings(new VrrSetting { Enabled = true });

            Assert.IsFalse(result);
            Assert.AreEqual(1, backend.CapabilityCalls);
            Assert.AreEqual(0, backend.Applied.Count);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void ApplyVrrSettings_OneBackendFails_StillRunsTheOthersAndReportsFailure()
        {
            var failing = new FakeBackend(_nvidia) { ApplyResult = false };
            var other = new FakeBackend(_secondary);
            var service = new VrrService([failing, other]);

            bool result = service.ApplyVrrSettings(new VrrSetting { Enabled = true, Mode = VrrMode.Off });

            Assert.IsFalse(result);
            Assert.AreEqual(1, failing.Applied.Count);
            Assert.AreEqual(1, other.Applied.Count);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void VrrSetting_GetModeLabel_UsesExpectedDisplayLabels()
        {
            Assert.AreEqual("Off", VrrSetting.GetModeLabel(VrrMode.Off));
            Assert.AreEqual("Fullscreen", VrrSetting.GetModeLabel(VrrMode.OnFullscreenOnly));
            Assert.AreEqual("Fullscreen + Windowed", VrrSetting.GetModeLabel(VrrMode.On));
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void VrrSetting_FormatNvidiaScopeNote_AlwaysIncludesGlobalScopeWarning()
        {
            string withCurrent = VrrSetting.FormatNvidiaScopeNote(new VrrCapability(
                true,
                "NVIDIA G-SYNC",
                true,
                VrrMode.On,
                HasNvidia: true,
                NvidiaCurrentMode: VrrMode.On));
            string unavailable = VrrSetting.FormatNvidiaScopeNote(VrrCapability.Unavailable);

            StringAssert.Contains(withCurrent, "global and stays until another profile changes it");
            StringAssert.Contains(withCurrent, "Current: Fullscreen + Windowed.");
            StringAssert.Contains(unavailable, "global and stays until another profile changes it");
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void GetCapability_ReportedModesExceedDeclaration_OnlyAdvertisesApplicableModes()
        {
            var backend = new FakeBackend(
                new VrrCapability(
                    true,
                    "NVIDIA G-SYNC",
                    true,
                    VrrMode.On,
                    HasNvidia: true,
                    NvidiaCurrentMode: VrrMode.On,
                    SupportedGlobalModes: [VrrMode.Off, VrrMode.On, VrrMode.OnFullscreenOnly]),
                [VrrMode.Off]);
            var service = new VrrService([backend]);

            var capability = service.GetCapability();
            CollectionAssert.AreEqual(new[] { VrrMode.Off }, capability.SupportedGlobalModes.ToArray());
            Assert.IsFalse(capability.SupportsFullscreenOnly);
            Assert.IsNull(capability.CurrentMode);
            Assert.IsNull(capability.NvidiaCurrentMode);
            Assert.IsFalse(service.ApplyVrrSettings(new VrrSetting { Enabled = true, Mode = VrrMode.On }));
            Assert.AreEqual(0, backend.Applied.Count);
        }

        private static readonly VrrCapability _nvidia = new(
            true,
            "NVIDIA G-SYNC",
            true,
            VrrMode.Off,
            SupportedGlobalModes: [VrrMode.Off, VrrMode.On, VrrMode.OnFullscreenOnly]);

        private static readonly VrrCapability _secondary = new(true, "Secondary VRR", false, null, SupportedGlobalModes: [VrrMode.Off, VrrMode.On]);

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow(false)]
        [DataRow(true)]
        public void ApplyVrrSettings_MissingOrDisabled_WritesNothing(bool missing)
        {
            var backend = new FakeBackend(_nvidia);

            Assert.IsTrue(new VrrService([backend]).ApplyVrrSettings(missing ? null : new VrrSetting { Enabled = false, Mode = VrrMode.On }));
            Assert.IsEmpty(backend.Applied);
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow(true, false, true)]
        [DataRow(false, false, false)]
        [DataRow(true, true, false)]
        public void PerDisplayApply_FirstBackendFailsOrThrows_StillRunsSecond(bool firstResult, bool firstThrows, bool expected)
        {
            var first = new FakeBackend(_nvidia) { DisplayResult = firstResult, DisplayThrows = firstThrows };
            var second = new FakeBackend(_nvidia);
            var service = new VrrService([first, second]);
            DisplaySetting[] settings = [new() { VrrModelAllow = VrrModelAllow.Allow, IsFreeSyncEnabled = true }];

            Assert.AreEqual(expected, service.ApplyModelAllows(settings));
            Assert.AreEqual(1, second.DisplayApplies);
            Assert.AreEqual(expected, service.ApplyFreeSync(settings));
            Assert.AreEqual(2, second.DisplayApplies);
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow(false)]
        [DataRow(true)]
        public void PerDisplayApply_NothingChosen_SkipsBackends(bool missing)
        {
            var backend = new FakeBackend(_nvidia);
            var service = new VrrService([backend]);
            DisplaySetting[] settings = missing ? null : [new()];

            Assert.IsTrue(service.ApplyModelAllows(settings));
            Assert.IsTrue(service.ApplyFreeSync(settings));
            Assert.AreEqual(0, backend.DisplayApplies);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void PerDisplayCapture_FirstBackendThrows_KeepsSecond()
        {
            var setting = new DisplaySetting();
            var second = new FakeBackend(_nvidia)
            {
                ModelAllows = new() { ["MAN:1001"] = VrrModelAllow.Disallow },
                FreeSyncStates = new() { [setting] = true }
            };
            var service = new VrrService([new FakeBackend(_nvidia) { DisplayThrows = true }, second]);

            Assert.AreEqual(VrrModelAllow.Disallow, service.CaptureModelAllows()["man:1001"]);
            Assert.AreEqual(true, service.CaptureFreeSyncStates([setting])[setting]);
        }

        private sealed class FakeBackend(VrrCapability capability, IReadOnlyCollection<VrrMode> declaredModes = null) : IVrrBackend
        {
            public IReadOnlyCollection<VrrMode> SupportedGlobalModes => declaredModes ?? capability.SupportedGlobalModes ?? [];
            internal List<VrrMode> Applied { get; } = [];
            internal int CapabilityCalls { get; private set; }
            internal bool ApplyResult { get; set; } = true;
            internal bool DisplayResult { get; init; } = true;
            internal bool DisplayThrows { get; init; }
            internal int DisplayApplies { get; private set; }
            internal Dictionary<string, VrrModelAllow> ModelAllows { get; init; } = [];
            internal Dictionary<DisplaySetting, bool?> FreeSyncStates { get; init; } = [];

            public IReadOnlyDictionary<string, VrrModelAllow> CaptureModelAllows() => DisplayThrows ? throw new InvalidOperationException("Capture failed") : ModelAllows;

            public IReadOnlyDictionary<DisplaySetting, bool?> CaptureFreeSyncStates(IReadOnlyList<DisplaySetting> settings) => DisplayThrows ? throw new InvalidOperationException("Capture failed") : FreeSyncStates;

            public bool ApplyModelAllows(IReadOnlyList<DisplaySetting> settings) => ApplyDisplays();

            public bool ApplyFreeSync(IReadOnlyList<DisplaySetting> settings) => ApplyDisplays();

            private bool ApplyDisplays()
            {
                DisplayApplies++;
                return DisplayThrows ? throw new InvalidOperationException("Apply failed") : DisplayResult;
            }

            public VrrCapability GetCapability()
            {
                CapabilityCalls++;
                return capability;
            }

            public bool Apply(VrrMode mode)
            {
                Applied.Add(mode);
                return ApplyResult;
            }
        }
    }
}
