using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

using Microsoft.VisualStudio.TestTools.UnitTesting;

using DisplayProfileManager.Application;
using DisplayProfileManager.Integration;
using DisplayProfileManager.Settings;
using DisplayProfileManager.Settings.Models;
using DisplayProfileManager.Settings.Persistence;

namespace DisplayProfileManager.Tests.Application
{
    [TestClass]
    public class SettingsCoordinatorTests
    {
        [TestMethod]
        [TestCategory("Unit")]
        [DataRow(true, true, "enable:Registry:False")]
        [DataRow(false, true, "disable")]
        [DataRow(true, false, "enable:Registry:False|disable")]
        [DataRow(false, false, "disable|enable:Registry:False")]
        public async Task SetStartWithWindows_SaveFails_RestoresWindows(bool enabled, bool saves, string calls)
        {
            var system = await FakeSystem.CreateAsync(
                new AppSettings { StartWithWindows = !enabled, AutoStartMode = AutoStartMode.Registry, StartInSystemTray = false },
                saves);

            var result = await system.Coordinator.SetStartWithWindowsAsync(enabled);

            Assert.AreEqual(saves ? AutoStartOperationResult.Success : AutoStartOperationResult.Failed, result);
            Assert.AreEqual(calls, string.Join("|", system.Calls));
            Assert.AreEqual(saves ? enabled : !enabled, system.Settings.Settings.StartWithWindows);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public async Task SetStartWithWindows_Canceled_KeepsSetting()
        {
            var system = await FakeSystem.CreateAsync(new AppSettings { StartWithWindows = false });
            system.Results.Enqueue(AutoStartOperationResult.Canceled);

            Assert.AreEqual(AutoStartOperationResult.Canceled, await system.Coordinator.SetStartWithWindowsAsync(true));
            Assert.IsFalse(system.Settings.Settings.StartWithWindows);
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow(true, true, "enable:Registry:True")]
        [DataRow(true, false, "enable:Registry:True|enable:Registry:False")]
        [DataRow(false, true, "")]
        [DataRow(false, false, "")]
        public async Task SetStartInSystemTray_StartupOffOnlySaves_FailedSaveRestoresWindows(bool startsWithWindows, bool saves, string calls)
        {
            var system = await FakeSystem.CreateAsync(
                new AppSettings { StartWithWindows = startsWithWindows, AutoStartMode = AutoStartMode.Registry, StartInSystemTray = false },
                saves);

            var result = await system.Coordinator.SetStartInSystemTrayAsync(true);

            Assert.AreEqual(saves ? AutoStartOperationResult.Success : AutoStartOperationResult.Failed, result);
            Assert.AreEqual(calls, string.Join("|", system.Calls));
            Assert.AreEqual(saves, system.Settings.Settings.StartInSystemTray);
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow(true, true, "disable|enable:TaskScheduler:False")]
        [DataRow(false, true, "disable|enable:TaskScheduler:False|enable:Registry:False")]
        [DataRow(true, false, "disable|enable:TaskScheduler:False|enable:Registry:False")]
        public async Task SetAutoStartMode_Failure_RestoresPreviousMode(bool enables, bool saves, string calls)
        {
            var system = await FakeSystem.CreateAsync(
                new AppSettings { StartWithWindows = true, AutoStartMode = AutoStartMode.Registry, StartInSystemTray = false },
                saves);
            system.Results.Enqueue(AutoStartOperationResult.Success);
            system.Results.Enqueue(enables ? AutoStartOperationResult.Success : AutoStartOperationResult.Canceled);

            var result = await system.Coordinator.SetAutoStartModeAsync(AutoStartMode.TaskScheduler);

            Assert.AreEqual(!enables ? AutoStartOperationResult.Canceled : saves ? AutoStartOperationResult.Success : AutoStartOperationResult.Failed, result);
            Assert.AreEqual(calls, string.Join("|", system.Calls));
            Assert.AreEqual(enables && saves ? AutoStartMode.TaskScheduler : AutoStartMode.Registry, system.Settings.Settings.AutoStartMode);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public async Task SetAutoStartMode_StartupOff_WaitsForStartupToAskWindows()
        {
            var system = await FakeSystem.CreateAsync(new AppSettings { StartWithWindows = false, AutoStartMode = AutoStartMode.Registry });

            Assert.AreEqual(AutoStartOperationResult.Success, await system.Coordinator.SetAutoStartModeAsync(AutoStartMode.TaskScheduler));
            Assert.AreEqual(0, system.Calls.Count);

            Assert.AreEqual(AutoStartOperationResult.Success, await system.Coordinator.SetStartWithWindowsAsync(true));
            Assert.AreEqual("enable:TaskScheduler:False", string.Join("|", system.Calls));
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow(true, false, true, "register:Normal")]
        [DataRow(true, false, false, "register:Normal|unregister")]
        [DataRow(false, true, true, "unregister|explorer")]
        [DataRow(false, true, false, "unregister|register:Developer")]
        public async Task SetDesktopContextMenu_SaveFails_RestoresRegistration(bool enabled, bool registered, bool saves, string calls)
        {
            var system = await FakeSystem.CreateAsync(new AppSettings { DesktopContextMenuEnabled = !enabled }, saves);
            system.Registered = registered;

            Assert.AreEqual(saves, await system.Coordinator.SetDesktopContextMenuAsync(enabled));
            Assert.AreEqual(calls, string.Join("|", system.Calls));
            Assert.AreEqual(saves ? enabled : registered, system.Registered);
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow(true)]
        [DataRow(false)]
        public async Task Reconcile_FollowsWindowsState(bool state)
        {
            var system = await FakeSystem.CreateAsync(new AppSettings
            {
                StartWithWindows = !state,
                DesktopContextMenuEnabled = !state,
                ManageStartMenuProfileShortcuts = state
            });
            system.Registered = state;
            system.AutoStarts = state;

            await system.Coordinator.ReconcileAsync();

            Assert.AreEqual(state, system.Settings.Settings.StartWithWindows);
            Assert.AreEqual(state, system.Settings.Settings.DesktopContextMenuEnabled);
            Assert.AreEqual(state ? "shortcuts" : "no shortcuts", system.Calls.Single());
        }

        private sealed class FakeSystem : ISettingsStore, IAutoStartService, IShellExtensionRegistrar, IProfileShortcutManager
        {
            private AppSettings _saved;
            private bool _saves;

            internal SettingsService Settings { get; private set; }
            internal SettingsCoordinator Coordinator { get; private set; }
            internal List<string> Calls { get; } = [];
            internal Queue<AutoStartOperationResult> Results { get; } = [];
            internal bool Registered { get; set; }
            internal bool AutoStarts { get; set; }

            public string SettingsFilePath => "Settings.json";
            public string AppDataFolder => ".";

            internal static async Task<FakeSystem> CreateAsync(AppSettings settings, bool saves = true)
            {
                var system = new FakeSystem { _saved = settings, _saves = saves };
                system.Settings = new SettingsService(system);
                system.Coordinator = new SettingsCoordinator(system.Settings, system, system, system);
                Assert.IsTrue(await system.Settings.LoadSettingsAsync());
                return system;
            }

            public Task<AppSettings> LoadAsync() => Task.FromResult(_saved);

            public Task<bool> SaveAsync(AppSettings settings) => Task.FromResult(_saves);

            public bool IsAutoStartEnabled() => AutoStarts;

            public AutoStartOperationResult EnableAutoStart(AutoStartMode mode, bool startInTray = false) => Record($"enable:{mode}:{startInTray}");

            public AutoStartOperationResult DisableAutoStart() => Record("disable");

            public bool IsRegistered() => Registered;

            public ShellRegistrationMode GetRegistrationMode() => ShellRegistrationMode.Developer;

            public bool Register() => Register(ShellRegistrationMode.Normal);

            public bool Register(ShellRegistrationMode mode)
            {
                Calls.Add($"register:{mode}");
                return Registered = true;
            }

            public bool Unregister()
            {
                Calls.Add("unregister");
                Registered = false;
                return true;
            }

            public bool RestartExplorer()
            {
                Calls.Add("explorer");
                return true;
            }

            public Task<bool> SynchronizeAsync()
            {
                Calls.Add("shortcuts");
                return Task.FromResult(true);
            }

            public Task<bool> RemoveAllAsync()
            {
                Calls.Add("no shortcuts");
                return Task.FromResult(true);
            }

            private AutoStartOperationResult Record(string call)
            {
                Calls.Add(call);
                return Results.TryDequeue(out var result) ? result : AutoStartOperationResult.Success;
            }
        }
    }
}
