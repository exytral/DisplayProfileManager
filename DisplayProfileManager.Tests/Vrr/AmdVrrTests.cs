using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

using Microsoft.VisualStudio.TestTools.UnitTesting;
using NLog;
using NLog.Config;
using NLog.Targets;

using DisplayProfileManager.Displays.Models;
using DisplayProfileManager.Profiles.Models;
using DisplayProfileManager.Profiles.Persistence;
using DisplayProfileManager.Tests.Profiles;
using DisplayProfileManager.UI.Controls;
using DisplayProfileManager.UI.Presentation;
using DisplayProfileManager.Vrr;
using DisplayProfileManager.Vrr.Amd;

namespace DisplayProfileManager.Tests.Vrr
{
    [TestClass]
    public class AmdVrrTests
    {
        private static readonly AmdDisplayIdentity _identity = new("MAN", 0x1001, 123, "Monitor");

        [TestMethod]
        [TestCategory("Unit")]
        public void SerializeProfile_FreeSyncChoices_PreservesStatesAndDisplayFields()
        {
            var profile = new Profile("Profile")
            {
                DisplaySettings =
                [
                    new() { ManufacturerName = "MAN", ProductCodeID = "1001", Frequency = 144, IsFreeSyncEnabled = true, EdidSerialNumber = 123 },
                    new() { Frequency = 165, IsFreeSyncEnabled = false },
                    new() { Frequency = 60 }
                ]
            };

            string json = ProfileSerializer.SerializeProfile(profile);
            var result = ProfileSerializer.DeserializeProfile(json);

            Assert.AreEqual(true, result.DisplaySettings[0].IsFreeSyncEnabled);
            Assert.AreEqual(123u, result.DisplaySettings[0].EdidSerialNumber);
            Assert.AreEqual(false, result.DisplaySettings[1].IsFreeSyncEnabled);
            Assert.IsNull(result.DisplaySettings[2].IsFreeSyncEnabled);
            CollectionAssert.AreEqual(new[] { 144, 165, 60 }, result.DisplaySettings.Select(d => d.Frequency).ToArray());
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow("")]
        [DataRow(",\"isFreeSyncEnabled\":null")]
        [DataRow(",\"isFreeSyncEnabled\":0")]
        [DataRow(",\"isFreeSyncEnabled\":\"false\"")]
        [DataRow(",\"isFreeSyncEnabled\":{}")]
        [DataRow(",\"isFreeSyncEnabled\":true,\"isFreeSyncEnabled\":false")]
        [DataRow(",\"isFreeSyncEnabled\":true,\"IsFreeSyncEnabled\":false")]
        [DataRow(",\"isFreeSyncEnabled\":true,\"edidSerialNumber\":-1")]
        public void DeserializeProfile_InvalidOrAbsentFreeSync_LeavesStateUnchanged(string suffix)
        {
            var result = ProfileSerializer.DeserializeProfile("{\"name\":\"Profile\",\"displaySettings\":[{\"frequency\":144" + suffix + "}]}");
            Assert.IsNull(result.DisplaySettings[0].IsFreeSyncEnabled);
            Assert.AreEqual(144, result.DisplaySettings[0].Frequency);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void NativeState_AbiVersionOne_MatchesDocumentedSizes()
        {
            Assert.AreEqual(272, Marshal.SizeOf<AmdVrrModule.NativeIdentity>());
            Assert.AreEqual(280, Marshal.SizeOf<AmdVrrModule.NativeState>());
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow(0)]
        [DataRow(1)]
        [DataRow(2)]
        [DataRow(3)]
        public void ApplyFreeSync_UnavailableModule_DoesNotFailApplyOrWrite(int scenario)
        {
            var library = new FakeLibrary(scenario);
            var backend = Backend(new AmdVrrModule(library), () => throw new AssertFailedException("Snapshot queried"));

            Assert.IsTrue(backend.ApplyFreeSync([Setting(true)]));
            Assert.AreEqual(scenario == 2 ? 1 : 0, library.Lists);
            Assert.AreEqual(0, library.Writes);
            Assert.AreEqual(scenario == 0 ? 0 : 1, library.Frees);
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow(false)]
        [DataRow(true)]
        public void ApplyFreeSync_DuplicateConnectedIdentity_RefusesBoth(bool singleSetting)
        {
            var module = new FakeModule();
            var backend = Backend(module, () => throw new AssertFailedException("Snapshot queried"), live: [_identity, _identity]);

            Assert.IsFalse(backend.ApplyFreeSync(singleSetting ? [Setting(true)] : [Setting(true), Setting(false)]));
            Assert.AreEqual(0, module.Writes);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void ApplyFreeSync_DuplicateModuleIdentity_RefusesBoth()
        {
            var module = new FakeModule { Rows = [new(_identity, 1, 0), new(_identity, 1, 0)] };
            var backend = Backend(module, () => throw new AssertFailedException("Snapshot queried"));

            Assert.IsFalse(backend.ApplyFreeSync([Setting(true)]));
            Assert.AreEqual(0, module.Writes);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void ApplyFreeSync_UnchangedOrDontChange_DoesNotWriteOrSnapshot()
        {
            var module = new FakeModule();
            var backend = Backend(module, () => throw new AssertFailedException("Snapshot queried"));

            Assert.IsTrue(backend.ApplyFreeSync([Setting(false)]));
            Assert.IsTrue(backend.ApplyFreeSync([Setting(null)]));
            Assert.AreEqual(0, module.Writes);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void ApplyFreeSync_UniqueChangedState_WritesAndVerifies()
        {
            var module = new FakeModule();
            var backend = Backend(module, () => new FakeSnapshot(144));

            Assert.IsTrue(backend.ApplyFreeSync([Setting(true)]));
            Assert.AreEqual(1, module.Writes);
            Assert.AreEqual(1, module.Rows[0].Enabled);
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow(0, true, true, true, 1, "FreeSync for Log monitor set to On")]
        [DataRow(1, false, true, true, 1, "FreeSync for Log monitor set to Off")]
        [DataRow(1, true, true, true, 0, null)]
        [DataRow(0, true, true, false, 1, null)]
        [DataRow(0, true, false, true, 1, "FreeSync for Log monitor set to On")]
        [DataRow(0, true, false, false, 1, null)]
        public void ApplyFreeSync_OnlyVerifiedChange_IsLogged(int enabled, bool wanted, bool reportsSuccess, bool takesEffect, int writes, string expected)
        {
            var identity = _identity with { Name = "Log monitor" };
            var setting = Setting(wanted);
            setting.ReadableDeviceName = identity.Name;
            var module = new FakeModule
            {
                Rows = [new(identity, 1, enabled)],
                SetResult = reportsSuccess ? AmdModuleStatus.Success : AmdModuleStatus.Failed,
                EffectOnSuccess = takesEffect,
                EffectOnFailure = takesEffect
            };
            var backend = Backend(module, () => new FakeSnapshot(144), live: [identity]);
            using var target = new MemoryTarget { Layout = "${level}|${message}" };
            var config = LogManager.Configuration ??= new LoggingConfiguration();
            var rule = new LoggingRule(nameof(AmdVrrBackend), LogLevel.Info, target);
            config.LoggingRules.Insert(0, rule);
            LogManager.ReconfigExistingLoggers();
            try
            {
                Assert.AreEqual(reportsSuccess && takesEffect, backend.ApplyFreeSync([setting]));
            }
            finally
            {
                config.LoggingRules.Remove(rule);
                LogManager.ReconfigExistingLoggers();
            }

            Assert.AreEqual(writes, module.Writes);
            CollectionAssert.AreEqual(
                expected == null ? Array.Empty<string>() : [$"Info|{expected}"],
                target.Logs.Where(l => l.StartsWith("Info|", StringComparison.Ordinal)).ToArray());
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow(false, false)]
        [DataRow(false, true)]
        [DataRow(true, false)]
        [DataRow(true, true)]
        public void LaterSet_ChangingEarlierDisplay_ReportsFailure(bool firstAlreadyOn, bool changesEarlier)
        {
            var secondIdentity = _identity with { Serial = 456 };
            var first = Setting(true);
            var second = Setting(true);
            second.EdidSerialNumber = secondIdentity.Serial;
            var module = new FakeModule { Rows = [new(_identity, 1, firstAlreadyOn ? 1 : 0), new(secondIdentity, 1, 0)] };
            module.OnSet = () =>
            {
                if (changesEarlier && module.Writes == (firstAlreadyOn ? 1 : 2))
                    module.Rows = module.Rows.Select(r => r.Identity.Matches(_identity) ? r with { Enabled = 0 } : r).ToArray();
            };
            var backend = Backend(module, () => new FakeSnapshot(144), live: [_identity, secondIdentity]);

            bool success = backend.ApplyFreeSync([first, second]);

            Assert.AreEqual(!changesEarlier, success);
            Assert.AreEqual(firstAlreadyOn ? 1 : 2, module.Writes);
            Assert.AreEqual(changesEarlier ? 0 : 1, module.Rows[0].Enabled);
            Assert.AreEqual(1, module.Rows[1].Enabled);
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow(false, false)]
        [DataRow(true, false)]
        [DataRow(true, true)]
        public void ApplyFreeSync_EarlierWriteChangesPendingDisplay_VerifiesOriginalTarget(bool present, bool supported)
        {
            var other = _identity with { Serial = 456 };
            var second = Setting(true);
            second.EdidSerialNumber = other.Serial;
            var module = new FakeModule { Rows = [new(_identity, 1, 0), new(other, 1, 0)] };
            module.OnSet = () => module.Rows = present ? [new(_identity, 1, 1), new(other, supported ? 1 : 0, supported ? 1 : -1)] : [new(_identity, 1, 1)];
            var backend = Backend(module, () => new FakeSnapshot(144), live: [_identity, other]);

            bool success = backend.ApplyFreeSync([Setting(true), second]);

            Assert.AreEqual(present && supported, success);
            Assert.AreEqual(1, module.Writes);
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow(false)]
        [DataRow(true)]
        public void ApplyFreeSync_StateBecomesCorrectDuringReenumeration_VerifiesRefreshRate(bool drops)
        {
            var module = new FakeModule();
            int hz = 144;
            int lists = 0;
            module.OnList = () =>
            {
                if (++lists != 2) return;
                module.Rows = [new(_identity, 1, 1)];
                if (drops) hz = 60;
            };
            var backend = Backend(module, () => new FakeSnapshot(hz));

            Assert.AreEqual(!drops, backend.ApplyFreeSync([Setting(true)]));
            Assert.AreEqual(0, module.Writes);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void ApplyFreeSync_WrongSerial_NeverTargetsDifferentMonitor()
        {
            var module = new FakeModule();
            var backend = Backend(module, () => throw new AssertFailedException("Snapshot queried"));
            var setting = Setting(true);
            setting.EdidSerialNumber = 456;

            Assert.IsTrue(backend.ApplyFreeSync([setting]));
            Assert.AreEqual(0, module.Writes);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void ApplyFreeSync_InvalidSnapshot_RefusesBeforeWrite()
        {
            var module = new FakeModule();
            var backend = Backend(module, () => null);

            Assert.IsFalse(backend.ApplyFreeSync([Setting(true)]));
            Assert.AreEqual(0, module.Writes);
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow(1, -1)]
        [DataRow(1, 2)]
        [DataRow(-1, -1)]
        [DataRow(0, 1)]
        public void ApplyFreeSync_UnreadableOrInvalidState_NeverCapturedAsOffOrWritten(int supported, int enabled)
        {
            var module = new FakeModule { Rows = [new(_identity, supported, enabled)] };
            var backend = Backend(module, () => throw new AssertFailedException("Snapshot queried"));
            var setting = Setting(false);

            var capture = backend.CaptureFreeSyncStates([setting]);
            Assert.IsTrue(!capture.TryGetValue(setting, out var state) || state == null);
            Assert.IsFalse(backend.ApplyFreeSync([setting]));
            Assert.AreEqual(0, module.Writes);
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow(false)]
        [DataRow(true)]
        public void ApplyFreeSync_FailedSet_RestoresRefreshRateAndReportsFailure(bool throws)
        {
            var module = new FakeModule { SetResult = AmdModuleStatus.Failed };
            int hz = 144;
            int restores = 0;
            module.OnSet = () =>
            {
                hz = 60;
                if (throws) throw new InvalidOperationException("Write failed");
            };
            var backend = Backend(module, () => new FakeSnapshot(hz, Restore: rate => { hz = rate; restores++; return true; }));

            Assert.IsFalse(backend.ApplyFreeSync([Setting(true)]));
            Assert.AreEqual(144, hz);
            Assert.AreEqual(1, restores);
            Assert.AreEqual(1, module.Writes);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void ApplyFreeSync_DropAfterImprovement_RestoresHigherRate()
        {
            var module = new FakeModule();
            int hz = 144;
            int restores = 0;
            var clock = new FakeClock();
            module.OnSet = () => hz = 165;
            clock.OnSleep = _ =>
            {
                if (clock.TickCount64 == 2150) hz = 144;
            };
            var backend = Backend(module, () => new FakeSnapshot(hz, Restore: rate => { hz = rate; restores++; return true; }), clock);

            Assert.IsTrue(backend.ApplyFreeSync([Setting(true)]));
            Assert.AreEqual(165, hz);
            Assert.AreEqual(1, restores);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void ApplyFreeSync_ReturnWatchThrowsAfterWrite_StillRecoversRefreshRate()
        {
            var module = new FakeModule();
            int hz = 144;
            int restores = 0;
            module.OnSet = () => hz = 60;
            var backend = Backend(
                module,
                () => new FakeSnapshot(hz, Restore: rate => { hz = rate; restores++; return true; }),
                watch: new FakeWatch(true, throws: true));

            Assert.IsFalse(backend.ApplyFreeSync([Setting(true)]));
            Assert.AreEqual(144, hz);
            Assert.AreEqual(1, restores);
            Assert.AreEqual(1, module.Writes);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void ApplyFreeSync_DropAtExpiry_FailsWithoutRestore()
        {
            var module = new FakeModule();
            int hz = 144;
            var clock = new FakeClock();
            clock.OnSleep = _ =>
            {
                if (clock.TickCount64 >= 4000) hz = 60;
            };
            var backend = Backend(module, () => new FakeSnapshot(hz, Restore: _ => throw new AssertFailedException("Expired restore")), clock);

            Assert.IsFalse(backend.ApplyFreeSync([Setting(true)]));
            Assert.AreEqual(1, module.Writes);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void ApplyFreeSync_ChangedLayout_IsNeverAdoptedOrRestored()
        {
            var module = new FakeModule();
            bool moved = false;
            module.OnSet = () => moved = true;
            var backend = Backend(module, () => new FakeSnapshot(144, moved ? 1 : 0, _ => throw new AssertFailedException("Layout restore")));

            Assert.IsFalse(backend.ApplyFreeSync([Setting(true)]));
            Assert.AreEqual(1, module.Writes);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void ApplyFreeSync_FailedReturnQuery_DoesNotRestartTimer()
        {
            var module = new FakeModule();
            bool afterSet = false;
            module.OnSet = () => afterSet = true;
            var clock = new FakeClock();
            var backend = Backend(module, () => afterSet ? null : new FakeSnapshot(144), clock, watch: new FakeWatch(true));

            Assert.IsFalse(backend.ApplyFreeSync([Setting(true)]));
            Assert.AreEqual(4000L, clock.TickCount64);
            Assert.AreEqual(1, module.Writes);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void FreeSyncLabel_SameNameClones_IdentifiesMembersEvenWithHiddenSibling()
        {
            var source = Setting(null);
            source.IsCloneSource = true;
            var clone = Setting(true);
            clone.EdidSerialNumber = 456;
            DisplaySetting[] members = [source, clone];

            Assert.AreEqual("FreeSync (Monitor, Source, serial 123)", DisplaySettingControl.FreeSyncLabel(source, members));
            Assert.IsFalse(DisplaySettingControl.ShouldShowFreeSync(false, source.IsFreeSyncEnabled));
            Assert.IsTrue(DisplaySettingControl.ShouldShowFreeSync(false, clone.IsFreeSyncEnabled));
            Assert.AreEqual("FreeSync (Monitor, Clone, serial 456)", DisplaySettingControl.FreeSyncLabel(clone, members));

            clone.EdidSerialNumber = null;
            clone.TargetId = 22;
            Assert.AreEqual("FreeSync (Monitor, Clone, target 22)", DisplaySettingControl.FreeSyncLabel(clone, members));
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow(false, null, false)]
        [DataRow(false, false, true)]
        [DataRow(false, true, true)]
        [DataRow(true, null, true)]
        public void ShouldShowFreeSync_CapabilityOrStoredValue_ShowsChoice(bool supported, bool? stored, bool expected) => Assert.AreEqual(expected, DisplaySettingControl.ShouldShowFreeSync(supported, stored));

        [TestMethod]
        [TestCategory("Unit")]
        public async Task ApplyProfileAsync_DuplicateConnectedIdentity_ReportsOneNonBlockingWarning()
        {
            var module = new FakeModule();
            var backend = Backend(module, () => throw new AssertFailedException("Snapshot queried"), live: [_identity, _identity]);
            var harness = new ProfileApplyVrrTests.ApplyHarness(new VrrService([backend]))
            {
                LiveDisplays = [new DisplayConfigInfo
                {
                    AdapterId = new AdapterLuid { LowPart = 1 },
                    TargetId = 11,
                    RawTargetId = 11,
                    ManufacturerName = "MAN",
                    ProductCodeID = "1001",
                    IsEnabled = true
                }]
            };
            var setting = Setting(true);
            setting.TargetId = 11;
            var result = await harness.ApplyAsync(new Profile("Profile") { DisplaySettings = [setting] });

            Assert.IsTrue(result.Success);
            Assert.IsFalse(result.VrrSuccess);
            Assert.AreEqual(0, module.Writes);
            Assert.AreEqual(1, ProfileApplyFormatter.GetApplyWarningSummary(result).Split(", ").Count(w => w == "Variable Refresh Rate"));
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void ApplyFreeSync_RefusedRestore_ReportsFailure()
        {
            var module = new FakeModule();
            int hz = 144;
            module.OnSet = () => hz = 60;
            var backend = Backend(module, () => new FakeSnapshot(hz, Restore: _ => false));

            Assert.IsFalse(backend.ApplyFreeSync([Setting(true)]));
            Assert.AreEqual(1, module.Writes);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void ApplyFreeSync_TwoSettingsForOneDisplay_RefusesBoth()
        {
            var module = new FakeModule();
            var backend = Backend(module, () => throw new AssertFailedException("Snapshot queried"));

            Assert.IsFalse(backend.ApplyFreeSync([Setting(true), Setting(false)]));
            Assert.AreEqual(0, module.Writes);
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow(false)]
        [DataRow(true)]
        public void ApplyFreeSync_SettingWithoutSerial_ChangesOnlyUniqueModel(bool sameModelConnected)
        {
            var other = _identity with { Serial = 456 };
            var module = new FakeModule { Rows = sameModelConnected ? [new(_identity, 1, 0), new(other, 1, 0)] : [new(_identity, 1, 0)] };
            var backend = Backend(module, () => new FakeSnapshot(144), live: sameModelConnected ? [_identity, other] : [_identity]);
            var setting = Setting(true);
            setting.EdidSerialNumber = null;

            Assert.AreEqual(!sameModelConnected, backend.ApplyFreeSync([setting]));
            Assert.AreEqual(sameModelConnected ? 0 : 1, module.Writes);
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow(2)]
        [DataRow(3)]
        public void ModuleListFails_CapturesNothingAndReportsFailure(int status)
        {
            var module = new FakeModule { ListResult = (AmdModuleStatus)status };
            var backend = Backend(module, () => throw new AssertFailedException("Snapshot queried"));

            Assert.IsEmpty(backend.CaptureFreeSyncStates([Setting(true)]));
            Assert.IsFalse(backend.ApplyFreeSync([Setting(true)]));
            Assert.AreEqual(0, module.Writes);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void CaptureFreeSyncStates_ReturnsOnlySupportedMatches()
        {
            var on = Setting(null);
            var off = Setting(null);
            off.EdidSerialNumber = 456;
            var unsupported = Setting(null);
            unsupported.EdidSerialNumber = 789;
            var missing = Setting(null);
            missing.EdidSerialNumber = 1;
            AmdDisplayIdentity[] live = [_identity, _identity with { Serial = 456 }, _identity with { Serial = 789 }];
            var module = new FakeModule { Rows = [new(live[0], 1, 1), new(live[1], 1, 0), new(live[2], 0, -1)] };

            var captured = Backend(module, () => throw new AssertFailedException("Snapshot queried"), live: live)
                .CaptureFreeSyncStates([on, off, unsupported, missing]);

            Assert.HasCount(2, captured);
            Assert.AreEqual(true, captured[on]);
            Assert.AreEqual(false, captured[off]);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void ModuleList_ValidRow_MapsEveryField()
        {
            var library = new FakeLibrary(4) { Rows = [NativeRow()], Count = 1 };

            Assert.AreEqual(AmdModuleStatus.Success, new AmdVrrModule(library).List(out var displays));
            Assert.AreEqual(new AmdDisplayState(_identity, 1, 0), displays.Single());
            Assert.AreEqual(1, library.Frees);
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow(0, 65u, 1)]
        [DataRow(0, 1u, 2)]
        [DataRow(3, 1u, 1)]
        [DataRow(99, 1u, 1)]
        public void ModuleList_BadResult_ReturnsNoDisplays(int status, uint count, int supported)
        {
            var row = NativeRow();
            row.Supported = supported;
            var library = new FakeLibrary(4) { Rows = [row], Count = count, Status = status };

            Assert.AreEqual(status == 3 ? AmdModuleStatus.Ambiguous : AmdModuleStatus.Failed, new AmdVrrModule(library).List(out var displays));
            Assert.IsEmpty(displays);
            Assert.AreEqual(1, library.Frees);
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow(true)]
        [DataRow(false)]
        public void ModuleSet_PassesIdentityAndState(bool enabled)
        {
            var library = new FakeLibrary(4);

            Assert.AreEqual(AmdModuleStatus.Success, new AmdVrrModule(library).Set(_identity, enabled));
            Assert.AreEqual((_identity, enabled ? 1 : 0), library.LastWrite);
            Assert.AreEqual(1, library.Frees);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void ModuleSet_InvalidIdentity_NeverLoadsLibrary()
        {
            var library = new FakeLibrary(4);

            Assert.AreEqual(AmdModuleStatus.Failed, new AmdVrrModule(library).Set(_identity with { Name = "" }, true));
            Assert.AreEqual(0, library.Loads);
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow(true, 1)]
        [DataRow(false, 2)]
        public void ModuleSet_ExportThrows_FreesLibraryAndReportsStatus(bool missingLibrary, int expected)
        {
            var library = new FakeLibrary(4) { ThrowOnWrite = missingLibrary ? new DllNotFoundException() : new InvalidOperationException() };

            Assert.AreEqual((AmdModuleStatus)expected, new AmdVrrModule(library).Set(_identity, true));
            Assert.AreEqual(1, library.Frees);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void DecodeEdid_ValidBlock_ReadsMakerProductAndSerial() => Assert.AreEqual(new AmdDisplayIdentity("MAN", 0x1001, 0x01020304, "Monitor"), AmdDisplayIdentityReader.Decode(EdidDisplay(), Edid(0x01020304)));

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow("missing")]
        [DataRow("short")]
        [DataRow("header")]
        [DataRow("checksum")]
        [DataRow("maker")]
        [DataRow("product")]
        [DataRow("name")]
        public void DecodeEdid_BadOrDifferentBlock_ReturnsNull(string fault)
        {
            var display = EdidDisplay();
            byte[] edid = Edid(123);
            switch (fault)
            {
                case "missing": edid = null; break;
                case "short": edid = edid[..127]; break;
                case "header": edid[0]++; edid[127]--; break;
                case "checksum": edid[127]++; break;
                case "maker": display.ManufacturerName = "DEV"; break;
                case "product": display.ProductCodeID = "1002"; break;
                case "name": display.FriendlyName = ""; break;
            }

            Assert.IsNull(AmdDisplayIdentityReader.Decode(display, edid));
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow("")]
        [DataRow(@"\\?\DISPLAY#MAN1001#11")]
        [DataRow(@"\\?\OTHER#MAN1001#11#x")]
        [DataRow(@"\\?\DISPLAY#MAN1001\..#11#x")]
        public void ReadIdentity_MalformedDevicePath_ReturnsNull(string path)
        {
            var display = EdidDisplay();
            display.MonitorDevicePath = path;

            Assert.IsNull(AmdDisplayIdentityReader.Read(display));
        }

        private static DisplayConfigInfo EdidDisplay() => new() { IsEnabled = true, ManufacturerName = "MAN", ProductCodeID = "1001", FriendlyName = "Monitor" };

        private static byte[] Edid(uint serial)
        {
            byte[] edid = new byte[128];
            byte[] start = [0, 255, 255, 255, 255, 255, 255, 0, 0x34, 0x2E, 0x01, 0x10];
            start.CopyTo(edid, 0);
            BitConverter.TryWriteBytes(edid.AsSpan(12), serial);
            edid[127] = (byte)-edid.Sum(b => b);
            return edid;
        }

        private static AmdVrrModule.NativeState NativeRow()
        {
            return new()
            {
                Identity = new() { Manufacturer = "MAN", Product = 0x1001, Serial = 123, Name = "Monitor" },
                Supported = 1,
                Enabled = 0
            };
        }

        private static DisplaySetting Setting(bool? enabled)
        {
            return new()
            {
                ManufacturerName = "MAN",
                ProductCodeID = "1001",
                ReadableDeviceName = "Monitor",
                EdidSerialNumber = 123,
                IsFreeSyncEnabled = enabled
            };
        }

        private static AmdVrrBackend Backend(
            IAmdVrrModule module,
            Func<IDisplaySnapshot> query,
            FakeClock clock = null,
            IReadOnlyList<AmdDisplayIdentity> live = null,
            FakeWatch watch = null)
        {
            return new(module, () => live ?? [_identity], query, _ => watch ?? new FakeWatch(false), clock ?? new FakeClock());
        }

        private sealed class FakeModule : IAmdVrrModule
        {
            public IReadOnlyList<AmdDisplayState> Rows { get; set; } = [new(_identity, 1, 0)];
            public int Writes { get; private set; }
            public AmdModuleStatus ListResult { get; set; } = AmdModuleStatus.Success;
            public AmdModuleStatus SetResult { get; set; } = AmdModuleStatus.Success;
            public bool EffectOnSuccess { get; set; } = true;
            public bool EffectOnFailure { get; set; }
            public Action OnSet { get; set; }
            public Action OnList { get; set; }

            public AmdModuleStatus List(out IReadOnlyList<AmdDisplayState> displays)
            {
                OnList?.Invoke();
                displays = Rows;
                return ListResult;
            }

            public AmdModuleStatus Set(AmdDisplayIdentity identity, bool enabled)
            {
                Writes++;
                OnSet?.Invoke();
                if (SetResult == AmdModuleStatus.Success ? EffectOnSuccess : EffectOnFailure)
                    Rows = Rows.Select(r => r.Identity.Matches(identity) ? r with { Enabled = enabled ? 1 : 0 } : r).ToArray();

                return SetResult;
            }
        }

        private sealed class FakeLibrary(int scenario) : IAmdNativeLibrary
        {
            public int Writes { get; private set; }
            public int Lists { get; private set; }
            public int Frees { get; private set; }
            public int Loads { get; private set; }
            public AmdVrrModule.NativeState[] Rows { get; init; } = [];
            public uint Count { get; init; }
            public int Status { get; init; } = scenario == 4 ? 0 : 1;
            public Exception ThrowOnWrite { get; init; }
            public (AmdDisplayIdentity Identity, int Enabled) LastWrite { get; private set; }

            public bool TryLoad(out IntPtr handle)
            {
                Loads++;
                handle = scenario == 0 ? IntPtr.Zero : new IntPtr(1);
                return scenario != 0;
            }

            public T GetExport<T>(IntPtr handle, string name) where T : Delegate
            {
                Delegate export = name switch
                {
                    "AmdVrr_AbiVersion" => new AmdVrrModule.VersionExport((out uint version) => { version = scenario == 1 ? 99u : 1u; return 0; }),
                    "AmdVrr_List" => new AmdVrrModule.ListExport((AmdVrrModule.NativeState[] rows, uint capacity, out uint count) =>
                    {
                        Lists++;
                        Rows.CopyTo(rows, 0);
                        count = Count;
                        return Status;
                    }),
                    "AmdVrr_Set" when scenario != 3 => new AmdVrrModule.SetExport((in AmdVrrModule.NativeIdentity identity, int enabled) =>
                    {
                        Writes++;
                        if (ThrowOnWrite != null) throw ThrowOnWrite;
                        LastWrite = (identity.ToIdentity(), enabled);
                        return 0;
                    }),
                    _ => null
                };
                return export as T;
            }

            public void Free(IntPtr handle) => Frees++;
        }

        private sealed record FakeSnapshot(int Hz, int Layout = 0, Func<int, bool> Restore = null) : IDisplaySnapshot
        {
            public bool HasNvidiaTarget() => true;

            public bool HasNvidiaHdmiTarget() => true;

            public IEnumerable<string> NvidiaMonitorPaths() => ["monitor"];

            public bool NvidiaTargetsPresent(IDisplaySnapshot current) => current is FakeSnapshot;

            public bool HasComparableTopology(IDisplaySnapshot other) => other is FakeSnapshot s && s.Layout == Layout;

            public bool IsSlowerThan(IDisplaySnapshot other) => other is FakeSnapshot s && Hz < s.Hz;

            public bool Apply() => Restore?.Invoke(Hz) ?? throw new AssertFailedException("Unexpected restore");
        }

        private sealed class FakeWatch(bool removed, bool throws = false) : IMonitorReturnWatch
        {
            public bool IsListening => removed;

            public bool WaitRemoved(int timeoutMs) => throws ? throw new InvalidOperationException("Watch failed") : removed;

            public bool WaitArrived(int timeoutMs) => false;

            public void Dispose() { }
        }

        private sealed class FakeClock : IVrrClock
        {
            public long TickCount64 { get; private set; }
            public Action<int> OnSleep { get; set; }

            public void Sleep(int milliseconds)
            {
                TickCount64 += milliseconds;
                OnSleep?.Invoke(milliseconds);
            }
        }
    }
}
