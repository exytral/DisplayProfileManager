using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Controls;

using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json.Linq;

using DisplayProfileManager.Application;
using DisplayProfileManager.Integration;
using DisplayProfileManager.Settings;
using DisplayProfileManager.Settings.Models;
using DisplayProfileManager.Settings.Persistence;
using DisplayProfileManager.UI.Windows;

namespace DisplayProfileManager.Tests.Application
{
    [TestClass]
    public class GitHubUpdateCheckerTests
    {
        internal sealed class FakeSettingsStore(bool checkForUpdates) : ISettingsStore
        {
            private readonly AppSettings _settings = new() { CheckForUpdates = checkForUpdates };

            public string SettingsFilePath => @"C:\Config\Settings.json";
            public string AppDataFolder => @"C:\Config";

            public Task<AppSettings> LoadAsync() => Task.FromResult(_settings);

            public Task<bool> SaveAsync(AppSettings settings) => Task.FromResult(true);
        }

        internal sealed class FakeHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
        {
            public int RequestCount { get; private set; }
            public bool Disposed { get; private set; }

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                    Disposed = true;
                base.Dispose(disposing);
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                RequestCount++;
                return Task.FromResult(responder(request));
            }
        }

        internal static SettingsService CreateSettingsService(bool checkForUpdates)
        {
            var service = new SettingsService(new FakeSettingsStore(checkForUpdates));
            Assert.IsTrue(service.LoadSettingsAsync().GetAwaiter().GetResult());
            return service;
        }

        internal static string CreateReleaseJson(string tag, DateTimeOffset publishedAt)
        {
            return new JObject
            {
                ["tag_name"] = tag,
                ["published_at"] = publishedAt.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture)
            }.ToString();
        }

        // ParseVersion

        [TestMethod]
        [TestCategory("Unit")]
        public void ParseVersion_ThreePartVersion_ParsesCorrectly()
        {
            var version = GitHubUpdateChecker.ParseVersion("1.2.3");

            Assert.AreEqual(new Version(1, 2, 3, 0), version);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void ParseVersion_VPrefixedVersion_ParsesCorrectly()
        {
            var version = GitHubUpdateChecker.ParseVersion("v1.2.3");

            Assert.AreEqual(new Version(1, 2, 3, 0), version);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void ParseVersion_TwoPartVersion_NormalizesToFourPart()
        {
            var version = GitHubUpdateChecker.ParseVersion("1.2");

            Assert.AreEqual(new Version(1, 2, 0, 0), version);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void ParseVersion_FourPartVersion_ParsesCorrectly()
        {
            var version = GitHubUpdateChecker.ParseVersion("1.2.3.4");

            Assert.AreEqual(new Version(1, 2, 3, 4), version);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void ParseVersion_EmptyOrWhitespace_ReturnsNull()
        {
            Assert.IsNull(GitHubUpdateChecker.ParseVersion(string.Empty));
            Assert.IsNull(GitHubUpdateChecker.ParseVersion("   "));
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void ParseVersion_InvalidText_ReturnsNull()
        {
            var version = GitHubUpdateChecker.ParseVersion("not-a-version");

            Assert.IsNull(version);
        }

        // TryReadPublished

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow("2026-12-16T10:00:00Z")]
        [DataRow("2026-12-16T10:00:00+00:00")]
        [DataRow("2026-12-16T05:00:00-05:00")]
        public void TryReadPublished_ParsedGitHubDate_KeepsUtcInstant(string published)
        {
            var token = JObject.Parse($"{{\"p\":\"{published}\"}}")["p"];

            Assert.IsTrue(GitHubUpdateChecker.TryReadPublished(token, out var value));
            Assert.AreEqual(new DateTimeOffset(2026, 12, 16, 10, 0, 0, TimeSpan.Zero), value.ToUniversalTime());
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void TryReadPublished_DateTimeOffsetValue_KeepsUtcInstant()
        {
            var token = new JValue(new DateTimeOffset(2026, 12, 16, 19, 0, 0, TimeSpan.FromHours(9)));

            Assert.IsTrue(GitHubUpdateChecker.TryReadPublished(token, out var value));
            Assert.AreEqual(new DateTimeOffset(2026, 12, 16, 10, 0, 0, TimeSpan.Zero), value.ToUniversalTime());
        }

        // IsPastCooldown

        [TestMethod]
        [TestCategory("Unit")]
        public void IsPastCooldown_WellPastCooldown_ReturnsTrue()
        {
            var publishedAt = new JValue(DateTimeOffset.UtcNow.AddDays(-30).ToString("o"));

            Assert.IsTrue(GitHubUpdateChecker.IsPastCooldown(publishedAt));
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void IsPastCooldown_ExactlyThreeDaysOld_ReturnsTrue()
        {
            var publishedAt = new JValue(DateTimeOffset.UtcNow.AddDays(-3).ToString("o"));

            Assert.IsTrue(
                GitHubUpdateChecker.IsPastCooldown(publishedAt),
                "A release exactly three days old has cleared the cooldown window (boundary is inclusive).");
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void IsPastCooldown_JustUnderThreeDays_ReturnsFalse()
        {
            var publishedAt = new JValue(DateTimeOffset.UtcNow.AddDays(-3).AddHours(1).ToString("o"));

            Assert.IsFalse(GitHubUpdateChecker.IsPastCooldown(publishedAt), "A release just under three days old must still be inside the cooldown window.");
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void IsPastCooldown_MissingPublishedAt_ReturnsTrue() => Assert.IsTrue(GitHubUpdateChecker.IsPastCooldown(null), "A missing published_at value is treated as old enough to advertise.");

        [TestMethod]
        [TestCategory("Unit")]
        public void IsPastCooldown_MalformedPublishedAt_ReturnsTrue()
        {
            var publishedAt = new JValue("not-a-date");

            Assert.IsTrue(GitHubUpdateChecker.IsPastCooldown(publishedAt), "An unparseable published_at value is treated as old enough to advertise.");
        }

        // NormalizeVersionTag

        [TestMethod]
        [TestCategory("Unit")]
        public void NormalizeVersionTag_NoPrefix_ReturnsUnchanged() => Assert.AreEqual("1.2.3", GitHubUpdateChecker.NormalizeVersionTag("1.2.3"));

        [TestMethod]
        [TestCategory("Unit")]
        public void NormalizeVersionTag_LowercaseVPrefix_StripsPrefix() => Assert.AreEqual("1.2.3", GitHubUpdateChecker.NormalizeVersionTag("v1.2.3"));

        [TestMethod]
        [TestCategory("Unit")]
        public void NormalizeVersionTag_UppercaseVPrefix_StripsPrefix() => Assert.AreEqual("1.2.3", GitHubUpdateChecker.NormalizeVersionTag("V1.2.3"));

        // CheckAsync

        [TestMethod]
        [TestCategory("Unit")]
        public async Task CheckAsync_StartupCheckDisabled_ReturnsNullWithoutSendingRequest()
        {
            var settingsService = CreateSettingsService(checkForUpdates: false);
            var handler = new FakeHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK));
            var checker = new GitHubUpdateChecker(settingsService, () => handler);

            var result = await checker.CheckAsync();

            Assert.IsNull(result);
            Assert.AreEqual(0, handler.RequestCount);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public async Task CheckAsync_BypassStartupOptOutWhenDisabled_QueriesHttpAndReturnsUpdate()
        {
            var settingsService = CreateSettingsService(checkForUpdates: false);
            var current = GitHubUpdateChecker.ParseVersion(AboutInfoProvider.GetInformationalVersion());
            var newerTag = $"v{current.Major + 1}.0.0";
            var handler = new FakeHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(CreateReleaseJson(newerTag, DateTimeOffset.UtcNow.AddDays(-10)), Encoding.UTF8, "application/json")
            });
            var checker = new GitHubUpdateChecker(settingsService, () => handler);

            var result = await checker.CheckAsync(bypassStartupOptOut: true);

            Assert.IsNotNull(result);
            Assert.IsTrue(result.UpdateAvailable);
            Assert.AreEqual($"{current.Major + 1}.0.0", result.LatestVersion);
            Assert.AreEqual(1, handler.RequestCount);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public async Task CheckAsync_NewerVersionPastCooldown_ReturnsUpdateAvailable()
        {
            var settingsService = CreateSettingsService(checkForUpdates: true);
            var current = GitHubUpdateChecker.ParseVersion(AboutInfoProvider.GetInformationalVersion());
            var newerTag = $"v{current.Major + 1}.0.0";
            var handler = new FakeHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(CreateReleaseJson(newerTag, DateTimeOffset.UtcNow.AddDays(-5)), Encoding.UTF8, "application/json")
            });
            var checker = new GitHubUpdateChecker(settingsService, () => handler);

            var result = await checker.CheckAsync();

            Assert.IsNotNull(result);
            Assert.IsTrue(result.UpdateAvailable);
            Assert.AreEqual($"{current.Major + 1}.0.0", result.LatestVersion);
            Assert.AreEqual("https://github.com/exytral/DisplayProfileManager/releases/latest", result.ReleaseUrl);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public async Task CheckAsync_CurrentVersion_ReturnsUpToDate()
        {
            var settingsService = CreateSettingsService(checkForUpdates: true);
            var current = GitHubUpdateChecker.ParseVersion(AboutInfoProvider.GetInformationalVersion());
            var currentTag = $"v{current.Major}.{current.Minor}.{current.Build}";
            var handler = new FakeHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(CreateReleaseJson(currentTag, DateTimeOffset.UtcNow.AddDays(-10)), Encoding.UTF8, "application/json")
            });
            var checker = new GitHubUpdateChecker(settingsService, () => handler);

            var result = await checker.CheckAsync();

            Assert.IsNotNull(result);
            Assert.IsFalse(result.UpdateAvailable);
            Assert.AreEqual($"{current.Major}.{current.Minor}.{current.Build}", result.LatestVersion);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public async Task CheckAsync_HttpFailure_ReturnsNull()
        {
            var settingsService = CreateSettingsService(checkForUpdates: true);
            var handler = new FakeHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.InternalServerError));
            var checker = new GitHubUpdateChecker(settingsService, () => handler);

            var result = await checker.CheckAsync();

            Assert.IsNull(result);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public async Task CheckAsync_InvalidJson_ReturnsNull()
        {
            var settingsService = CreateSettingsService(checkForUpdates: true);
            var handler = new FakeHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("not-valid-json", Encoding.UTF8, "application/json")
            });
            var checker = new GitHubUpdateChecker(settingsService, () => handler);

            var result = await checker.CheckAsync();

            Assert.IsNull(result);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public async Task CheckAsync_OwnedHandler_DisposedAfterSuccessAndFailure()
        {
            var settingsService = CreateSettingsService(checkForUpdates: true);
            var current = GitHubUpdateChecker.ParseVersion(AboutInfoProvider.GetInformationalVersion());
            var successHandler = new FakeHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    CreateReleaseJson($"v{current.Major + 1}.0.0", DateTimeOffset.UtcNow.AddDays(-5)),
                    Encoding.UTF8,
                    "application/json")
            });
            var failedHandler = new FakeHttpMessageHandler(_ => throw new HttpRequestException("Simulated offline failure"));

            var success = await new GitHubUpdateChecker(settingsService, () => successHandler).CheckAsync();
            var failure = await new GitHubUpdateChecker(settingsService, () => failedHandler).CheckAsync();

            Assert.IsNotNull(success);
            Assert.IsNull(failure);
            Assert.IsTrue(successHandler.Disposed);
            Assert.IsTrue(failedHandler.Disposed);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public async Task CheckAsync_Timeout_ReturnsNull()
        {
            var settingsService = CreateSettingsService(checkForUpdates: true);
            var handler = new FakeHttpMessageHandler(_ => throw new TaskCanceledException("Simulated timeout"));
            var checker = new GitHubUpdateChecker(settingsService, () => handler);

            var result = await checker.CheckAsync();

            Assert.IsNull(result);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public async Task CheckAsync_MissingTagName_ReturnsNull()
        {
            var settingsService = CreateSettingsService(checkForUpdates: true);
            var json = new JObject { ["published_at"] = DateTimeOffset.UtcNow.AddDays(-10).ToString("o") }.ToString();
            var handler = new FakeHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            });
            var checker = new GitHubUpdateChecker(settingsService, () => handler);

            var result = await checker.CheckAsync();

            Assert.IsNull(result);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public async Task CheckAsync_UnparseableTagName_ReturnsNull()
        {
            var settingsService = CreateSettingsService(checkForUpdates: true);
            var handler = new FakeHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(CreateReleaseJson("not-a-version", DateTimeOffset.UtcNow.AddDays(-10)), Encoding.UTF8, "application/json")
            });
            var checker = new GitHubUpdateChecker(settingsService, () => handler);

            var result = await checker.CheckAsync();

            Assert.IsNull(result);
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow(false)]
        [DataRow(true)]
        public async Task CheckAsync_NewerReleaseInsideCooldown_ReturnsUpdateAvailableFalse(bool bypassStartupOptOut)
        {
            var settingsService = CreateSettingsService(checkForUpdates: true);
            var current = GitHubUpdateChecker.ParseVersion(AboutInfoProvider.GetInformationalVersion());
            var newerTag = $"v{current.Major + 1}.0.0";
            var handler = new FakeHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(CreateReleaseJson(newerTag, DateTimeOffset.UtcNow.AddDays(-1)), Encoding.UTF8, "application/json")
            });
            var checker = new GitHubUpdateChecker(settingsService, () => handler);

            var result = await checker.CheckAsync(bypassStartupOptOut);

            Assert.IsNotNull(result);
            Assert.IsFalse(result.UpdateAvailable);
            Assert.AreEqual($"{current.Major + 1}.0.0", result.LatestVersion);
        }
    }

    [TestClass]
    public class AboutUpdateCheckCoordinatorTests
    {
        private sealed class PendingUpdateChecker : IUpdateChecker
        {
            public int Calls { get; private set; }
            public TaskCompletionSource<UpdateCheckResult> Pending { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

            public Task<UpdateCheckResult> CheckAsync(bool bypassStartupOptOut = false)
            {
                Calls++;
                return Pending.Task;
            }
        }

        [TestMethod]
        [TestCategory("Unit")]
        public async Task CheckForUpdatesAndNotifyAsync_OverlappingManualChecks_SharesOnlyPendingRequest()
        {
            var app = (App)RuntimeHelpers.GetUninitializedObject(typeof(App));
            var checker = new PendingUpdateChecker();
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            typeof(App).GetField("_updateChecker", flags).SetValue(app, checker);
            typeof(App).GetField("_settingsService", flags).SetValue(app, GitHubUpdateCheckerTests.CreateSettingsService(checkForUpdates: false));

            var first = app.CheckForUpdatesAndNotifyAsync(notify: false, force: true, bypassStartupOptOut: true);
            var second = app.CheckForUpdatesAndNotifyAsync(notify: false, force: true, bypassStartupOptOut: true);
            int overlappingCalls = checker.Calls;
            checker.Pending.SetResult(new UpdateCheckResult());
            await Task.WhenAll(first, second);
            await app.CheckForUpdatesAndNotifyAsync(notify: false, force: true, bypassStartupOptOut: true);

            Assert.AreEqual(1, overlappingCalls);
            Assert.AreEqual(2, checker.Calls);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public async Task ExecuteUpdateCheckAsync_OptedOutWhilePending_SuppressesAutomaticResultAndNotices()
        {
            var settings = GitHubUpdateCheckerTests.CreateSettingsService(checkForUpdates: true);
            var checker = new PendingUpdateChecker();
            bool noticeShown = false;
            bool balloonShown = false;
            var pending = App.ExecuteUpdateCheckAsync(
                settings,
                checker,
                notify: true,
                bypassStartupOptOut: false,
                _ => noticeShown = true,
                (_, _, _) => balloonShown = true);

            Assert.IsTrue(await settings.SetCheckForUpdatesAsync(false));
            checker.Pending.SetResult(new UpdateCheckResult { UpdateAvailable = true });
            var result = await pending;

            Assert.IsNull(result);
            Assert.IsFalse(noticeShown);
            Assert.IsFalse(balloonShown);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public async Task CheckForUpdatesAndNotifyAsync_OlderAutomaticCheckCompletesLast_KeepsFreshResult()
        {
            var app = (App)RuntimeHelpers.GetUninitializedObject(typeof(App));
            var olderChecker = new PendingUpdateChecker();
            var newerChecker = new PendingUpdateChecker();
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var checkerField = typeof(App).GetField("_updateChecker", flags);
            checkerField.SetValue(app, olderChecker);
            typeof(App).GetField("_settingsService", flags).SetValue(app, GitHubUpdateCheckerTests.CreateSettingsService(checkForUpdates: true));
            var older = app.CheckForUpdatesAndNotifyAsync(notify: false);
            checkerField.SetValue(app, newerChecker);
            var newer = app.CheckForUpdatesAndNotifyAsync(notify: false, force: true);
            var freshResult = new UpdateCheckResult { UpdateAvailable = false };

            newerChecker.Pending.SetResult(freshResult);
            Assert.AreSame(freshResult, await newer);
            olderChecker.Pending.SetResult(new UpdateCheckResult { UpdateAvailable = true });
            var staleResult = await older;

            Assert.IsNull(staleResult);
            Assert.AreSame(freshResult, typeof(App).GetField("_latestUpdateCheckResult", flags).GetValue(app));
        }

        [TestMethod]
        [TestCategory("Unit")]
        public async Task CheckNowAsync_StartupCheckDisabled_BypassesOptOutWithoutTrayBalloon()
        {
            var settingsService = GitHubUpdateCheckerTests.CreateSettingsService(checkForUpdates: false);
            var current = GitHubUpdateChecker.ParseVersion(AboutInfoProvider.GetInformationalVersion());
            var newerTag = $"v{current.Major + 1}.0.0";
            var handler = new GitHubUpdateCheckerTests.FakeHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    GitHubUpdateCheckerTests.CreateReleaseJson(newerTag, DateTimeOffset.UtcNow.AddDays(-10)),
                    Encoding.UTF8,
                    "application/json")
            });
            var checker = new GitHubUpdateChecker(settingsService, () => handler);
            bool trayBalloonShown = false;

            var coordinator = new AboutUpdateCheckCoordinator(() => App.ExecuteUpdateCheckAsync(
                settingsService,
                checker,
                notify: false,
                bypassStartupOptOut: true,
                _ => { },
                (_, _, _) => trayBalloonShown = true));

            var outcome = await coordinator.CheckNowAsync();

            Assert.IsNotNull(outcome);
            Assert.AreEqual(AboutUpdateCheckOutcomeKind.UpdateAvailable, outcome.Kind);
            Assert.AreEqual($"{current.Major + 1}.0.0", outcome.LatestVersion);
            Assert.AreEqual(1, handler.RequestCount);
            Assert.IsFalse(trayBalloonShown);
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow(-0.5, 3)]
        [DataRow(-2.5, 1)]
        [DataRow(-3.5, 0)]
        public void CooldownDaysLeft_RoundsUpToWholeDays(double publishedDaysAgo, int expected)
        {
            Assert.AreEqual(
                expected,
                GitHubUpdateChecker.CooldownDaysLeft(JObject.Parse(GitHubUpdateCheckerTests.CreateReleaseJson(
                    "v1.0.0",
                    DateTimeOffset.UtcNow.AddDays(publishedDaysAgo)))["published_at"]));
        }

        [TestMethod]
        [TestCategory("Unit")]
        public async Task CheckAsync_OlderRecentRelease_ReportsNothing()
        {
            var settingsService = GitHubUpdateCheckerTests.CreateSettingsService(checkForUpdates: true);
            var handler = new GitHubUpdateCheckerTests.FakeHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    GitHubUpdateCheckerTests.CreateReleaseJson("v0.0.1", DateTimeOffset.UtcNow.AddHours(-1)),
                    Encoding.UTF8,
                    "application/json")
            });

            var result = await new GitHubUpdateChecker(settingsService, () => handler).CheckAsync(true);

            Assert.IsNotNull(result);
            Assert.IsFalse(result.UpdateAvailable);
            Assert.AreEqual(0, result.CooldownDaysLeft);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public async Task CheckNowAsync_NewerReleaseInsideCooldown_ReportsDaysLeftWithoutNotice()
        {
            var settingsService = GitHubUpdateCheckerTests.CreateSettingsService(checkForUpdates: true);
            var current = GitHubUpdateChecker.ParseVersion(AboutInfoProvider.GetInformationalVersion());
            var newerTag = $"v{current.Major + 1}.0.0";
            var checker = new GitHubUpdateChecker(settingsService, () => new GitHubUpdateCheckerTests.FakeHttpMessageHandler(_ => new(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    GitHubUpdateCheckerTests.CreateReleaseJson(newerTag, DateTimeOffset.UtcNow.AddDays(-1)),
                    Encoding.UTF8,
                    "application/json")
            }));
            bool noticeShown = false;
            bool trayBalloonShown = false;
            var coordinator = new AboutUpdateCheckCoordinator(() => App.ExecuteUpdateCheckAsync(
                settingsService,
                checker,
                notify: false,
                bypassStartupOptOut: true,
                _ => noticeShown = true,
                (_, _, _) => trayBalloonShown = true));

            var outcome = await coordinator.CheckNowAsync();

            Assert.AreEqual(AboutUpdateCheckOutcomeKind.UpdateInCooldown, outcome.Kind);
            Assert.AreEqual($"{current.Major + 1}.0.0", outcome.LatestVersion);
            Assert.AreEqual($"Version {current.Major + 1}.0.0 is available. Waiting 2 more days is recommended.", outcome.Message);
            Assert.IsFalse(noticeShown);
            Assert.IsFalse(trayBalloonShown);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public async Task ExecuteUpdateCheckAsync_StartupCheckDisabledWithoutBypass_SkipsHttpAndReturnsNull()
        {
            var settingsService = GitHubUpdateCheckerTests.CreateSettingsService(checkForUpdates: false);
            var current = GitHubUpdateChecker.ParseVersion(AboutInfoProvider.GetInformationalVersion());
            var newerTag = $"v{current.Major + 1}.0.0";
            var handler = new GitHubUpdateCheckerTests.FakeHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    GitHubUpdateCheckerTests.CreateReleaseJson(newerTag, DateTimeOffset.UtcNow.AddDays(-10)),
                    Encoding.UTF8,
                    "application/json")
            });
            var checker = new GitHubUpdateChecker(settingsService, () => handler);
            bool trayBalloonShown = false;

            var result = await App.ExecuteUpdateCheckAsync(
                settingsService,
                checker,
                notify: true,
                bypassStartupOptOut: false,
                _ => { },
                (_, _, _) => trayBalloonShown = true);

            Assert.IsNull(result);
            Assert.AreEqual(0, handler.RequestCount);
            Assert.IsFalse(trayBalloonShown);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public async Task ExecuteUpdateCheckAsync_StartupCheckEnabledWithNotify_TriggersTrayBalloon()
        {
            var settingsService = GitHubUpdateCheckerTests.CreateSettingsService(checkForUpdates: true);
            var current = GitHubUpdateChecker.ParseVersion(AboutInfoProvider.GetInformationalVersion());
            var newerTag = $"v{current.Major + 1}.0.0";
            var handler = new GitHubUpdateCheckerTests.FakeHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    GitHubUpdateCheckerTests.CreateReleaseJson(newerTag, DateTimeOffset.UtcNow.AddDays(-10)),
                    Encoding.UTF8,
                    "application/json")
            });
            var checker = new GitHubUpdateChecker(settingsService, () => handler);
            bool noticeShown = false;
            bool trayBalloonShown = false;

            var result = await App.ExecuteUpdateCheckAsync(
                settingsService,
                checker,
                notify: true,
                bypassStartupOptOut: false,
                _ => noticeShown = true,
                (_, _, _) => trayBalloonShown = true);

            Assert.IsNotNull(result);
            Assert.IsTrue(result.UpdateAvailable);
            Assert.IsTrue(noticeShown);
            Assert.IsTrue(trayBalloonShown);
            Assert.AreEqual(1, handler.RequestCount);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public async Task ExecuteUpdateCheckAsync_UpToDateAutomaticResult_RefreshesNoticeWithoutBalloon()
        {
            var settings = GitHubUpdateCheckerTests.CreateSettingsService(checkForUpdates: true);
            var checker = new PendingUpdateChecker();
            var expected = new UpdateCheckResult { UpdateAvailable = false };
            checker.Pending.SetResult(expected);
            UpdateCheckResult presented = null;
            bool balloonShown = false;

            var result = await App.ExecuteUpdateCheckAsync(
                settings,
                checker,
                notify: true,
                bypassStartupOptOut: false,
                update => presented = update,
                (_, _, _) => balloonShown = true);

            Assert.AreSame(expected, result);
            Assert.AreSame(expected, presented);
            Assert.IsFalse(balloonShown);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public async Task CheckNowAsync_UpToDateResult_ReturnsUpToDateOutcome()
        {
            var coordinator = new AboutUpdateCheckCoordinator(() => Task.FromResult(new UpdateCheckResult
            {
                UpdateAvailable = false,
                LatestVersion = "2.4.0",
                ReleaseUrl = "https://github.com/exytral/DisplayProfileManager/releases/latest"
            }));

            var outcome = await coordinator.CheckNowAsync();

            Assert.IsNotNull(outcome);
            Assert.AreEqual(AboutUpdateCheckOutcomeKind.UpToDate, outcome.Kind);
            Assert.AreEqual("You are up to date.", outcome.Message);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public async Task CheckNowAsync_NewerVersionResult_ReturnsUpdateAvailableWithVersionAndUrl()
        {
            const string releaseUrl = "https://github.com/exytral/DisplayProfileManager/releases/latest";
            var coordinator = new AboutUpdateCheckCoordinator(() => Task.FromResult(new UpdateCheckResult
            {
                UpdateAvailable = true,
                LatestVersion = "2.5.0",
                ReleaseUrl = releaseUrl
            }));

            var outcome = await coordinator.CheckNowAsync();

            Assert.IsNotNull(outcome);
            Assert.AreEqual(AboutUpdateCheckOutcomeKind.UpdateAvailable, outcome.Kind);
            Assert.AreEqual("2.5.0", outcome.LatestVersion);
            Assert.AreEqual(releaseUrl, outcome.ReleaseUrl);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public async Task CheckNowAsync_NullResult_ReturnsFailedOutcome()
        {
            var coordinator = new AboutUpdateCheckCoordinator(() => Task.FromResult<UpdateCheckResult>(null));

            var outcome = await coordinator.CheckNowAsync();

            Assert.IsNotNull(outcome);
            Assert.AreEqual(AboutUpdateCheckOutcomeKind.Failed, outcome.Kind);
            Assert.AreEqual("Failed to check for updates.", outcome.Message);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public async Task CheckNowAsync_CheckerThrows_ReturnsFailedOutcomeWithoutThrowing()
        {
            var coordinator = new AboutUpdateCheckCoordinator(() => Task.FromException<UpdateCheckResult>(new InvalidOperationException("Boom")));

            var outcome = await coordinator.CheckNowAsync();

            Assert.IsNotNull(outcome);
            Assert.AreEqual(AboutUpdateCheckOutcomeKind.Failed, outcome.Kind);
            Assert.AreEqual("Failed to check for updates.", outcome.Message);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public async Task CheckNowAsync_SecondClickWhileRunning_DoesNothingAndRestoresBusyState()
        {
            var tcs = new TaskCompletionSource<UpdateCheckResult>();
            int invocationCount = 0;
            var busyStates = new List<bool>();
            var coordinator = new AboutUpdateCheckCoordinator(() =>
            {
                invocationCount++;
                return tcs.Task;
            });

            var firstTask = coordinator.CheckNowAsync(busyStates.Add);
            var secondOutcome = await coordinator.CheckNowAsync(busyStates.Add);

            Assert.IsTrue(coordinator.IsChecking);
            Assert.IsNull(secondOutcome);
            Assert.AreEqual(1, invocationCount);

            tcs.SetResult(new UpdateCheckResult { UpdateAvailable = false });
            var firstOutcome = await firstTask;

            Assert.IsNotNull(firstOutcome);
            Assert.IsFalse(coordinator.IsChecking);
            CollectionAssert.AreEqual(new[] { true, false }, busyStates);
        }
    }

    [TestClass]
    public class SettingsWindowUpdateCheckXamlTests
    {
        [TestMethod]
        [TestCategory("Unit")]
        public void ApplyUpdateCheckResults_UpToDateAfterNewerResult_ClearsObsoleteVersionLink()
        {
            Exception error = null;
            var thread = new Thread(() =>
            {
                try
                {
                    var window = (SettingsWindow)RuntimeHelpers.GetUninitializedObject(typeof(SettingsWindow));
                    var version = new TextBlock();
                    var status = new TextBlock();
                    const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
                    typeof(SettingsWindow).GetField("VersionTextBlock", flags).SetValue(window, version);
                    typeof(SettingsWindow).GetField("UpdateCheckStatusTextBlock", flags).SetValue(window, status);
                    var apply = typeof(SettingsWindow).GetMethod("ApplyAboutUpdateCheckOutcome", flags);
                    var applyAutomatic = typeof(SettingsWindow).GetMethod("ApplyAutomaticUpdateResult", flags);
                    applyAutomatic.Invoke(window, [new UpdateCheckResult
                    {
                        UpdateAvailable = true,
                        LatestVersion = "9.0.0",
                        ReleaseUrl = "https://github.com/exytral/DisplayProfileManager/releases/latest"
                    }]);
                    applyAutomatic.Invoke(window, [new UpdateCheckResult { UpdateAvailable = false }]);

                    Assert.AreEqual(1, version.Inlines.Count);
                    Assert.IsNull(typeof(SettingsWindow).GetField("_latestAvailableUpdate", flags).GetValue(window));

                    apply.Invoke(window, [new AboutUpdateCheckOutcome
                    {
                        Kind = AboutUpdateCheckOutcomeKind.UpdateAvailable,
                        LatestVersion = "9.0.0",
                        ReleaseUrl = "https://github.com/exytral/DisplayProfileManager/releases/latest",
                        Message = "Version 9.0.0 is available."
                    }]);

                    apply.Invoke(window, [new AboutUpdateCheckOutcome
                    {
                        Kind = AboutUpdateCheckOutcomeKind.UpToDate,
                        Message = "You are up to date."
                    }]);

                    Assert.AreEqual("You are up to date.", ((System.Windows.Documents.Run)status.Inlines.FirstInline).Text);
                    Assert.AreEqual(1, version.Inlines.Count);
                    Assert.IsNull(typeof(SettingsWindow).GetField("_latestAvailableUpdate", flags).GetValue(window));

                    typeof(SettingsWindow).GetMethod("ApplyAutomaticUpdateResult", flags).Invoke(window, [new UpdateCheckResult
                    {
                        UpdateAvailable = true,
                        LatestVersion = "9.0.0",
                        ReleaseUrl = "https://github.com/exytral/DisplayProfileManager/releases/latest"
                    }]);

                    Assert.AreEqual(1, version.Inlines.Count);
                    Assert.IsNull(typeof(SettingsWindow).GetField("_latestAvailableUpdate", flags).GetValue(window));
                }
                catch (Exception ex)
                {
                    error = ex;
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();

            if (error != null) throw error;
        }
    }
}
