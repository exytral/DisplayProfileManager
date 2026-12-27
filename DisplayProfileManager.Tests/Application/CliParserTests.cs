using Microsoft.VisualStudio.TestTools.UnitTesting;

using DisplayProfileManager.Application;
using DisplayProfileManager.Profiles.Models;

namespace DisplayProfileManager.Tests.Application
{
    [TestClass]
    public class CliParserTests
    {
        [TestMethod]
        [TestCategory("Unit")]
        [DataRow("/theme")]
        [DataRow("--theme")]
        public void Parse_ThemeFollowedByProfile_DoesNotConsumeProfileFlagAsValue(string theme)
        {
            var options = CliParser.Parse([theme, "/profile", "Profile"]);

            Assert.IsTrue(options.IsTheme);
            Assert.IsNull(options.Theme);
            Assert.IsTrue(options.IsProfile);
            Assert.AreEqual("Profile", options.Profile);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void Parse_SlashFormsWithValues_StillParseValues()
        {
            var options = CliParser.Parse(["/theme", "Theme", "/profile", "Profile"]);

            Assert.AreEqual("Theme", options.Theme);
            Assert.AreEqual("Profile", options.Profile);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void IsValueFor_DashAndSlashOptions_AreBothRejectedAsValues()
        {
            Assert.IsFalse(CliParser.IsValueFor("--profile"));
            Assert.IsFalse(CliParser.IsValueFor("/profile"));
            Assert.IsFalse(CliParser.IsValueFor(null));
            Assert.IsTrue(CliParser.IsValueFor("Profile"));
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void Normalize_StripsLeadingDashesAndSlashes()
        {
            Assert.AreEqual("profile", CliParser.Normalize("--profile"));
            Assert.AreEqual("profile", CliParser.Normalize("-profile"));
            Assert.AreEqual("profile", CliParser.Normalize("/profile"));
            Assert.AreEqual("profile", CliParser.Normalize("profile"));
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void Normalize_IsCaseInsensitive() => Assert.AreEqual("profile", CliParser.Normalize("--PROFILE"));

        [TestMethod]
        [TestCategory("Unit")]
        public void Normalize_EmptyInputDoesNotThrow()
        {
            Assert.AreEqual(string.Empty, CliParser.Normalize(null));
            Assert.AreEqual(string.Empty, CliParser.Normalize("   "));
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void Matches_AcceptsAnyPrefixOfFlag()
        {
            foreach (var prefix in new[] { "p", "pr", "pro", "prof", "profile" })
            {
                Assert.IsTrue(CliParser.Matches(prefix, "profile"), $"'{prefix}' should match profile");
            }
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void Matches_RejectsNonPrefix()
        {
            Assert.IsFalse(CliParser.Matches("px", "profile"));
            Assert.IsFalse(CliParser.Matches("rofile", "profile"));
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void Matches_RejectsSomethingLongerThanFlag() => Assert.IsFalse(CliParser.Matches("profiles", "profile"));

        [TestMethod]
        [TestCategory("Unit")]
        public void Matches_DoesNotConfuseFlagsSharingNoFirstLetter()
        {
            Assert.IsFalse(CliParser.Matches("t", "profile"));
            Assert.IsTrue(CliParser.Matches("t", "theme"));
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void IsRefresh_AcceptsBothSpellingsAndShortForm()
        {
            foreach (var arg in new[] { "ref", "refresh", "rel", "reload", "r" })
            {
                Assert.IsTrue(CliParser.IsRefresh(arg), $"'{arg}' should be refresh");
            }
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void IsRefresh_DoesNotSwallowOtherRFlags() => Assert.IsFalse(CliParser.IsRefresh("rotate"));

        [TestMethod]
        [TestCategory("Unit")]
        public void IsValueFor_AcceptsProfileNameStartingWithDigitOrSpace() => Assert.IsTrue(CliParser.IsValueFor("0Test Profile"));

        [TestMethod]
        [TestCategory("Unit")]
        public void Parse_EmptyArgsYieldsNoIntent()
        {
            var o = CliParser.Parse([]);

            Assert.IsFalse(o.WantsExistingInstance);
            Assert.AreEqual(ShellAction.None, o.ShellAction);
            Assert.AreEqual(0, o.CommandQueue.Count);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void Parse_ExitQueuesCommand()
        {
            var o = CliParser.Parse(["--exit"]);

            Assert.IsTrue(o.IsExit);
            Assert.IsTrue(o.WantsExistingInstance);
            CollectionAssert.AreEqual(new[] { "CMD:EXIT" }, o.CommandQueue);
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow("--refresh")]
        [DataRow("-r")]
        [DataRow("/reload")]
        public void Parse_RefreshQueuesCommand(string argument)
        {
            var o = CliParser.Parse([argument]);

            Assert.IsTrue(o.IsRefresh);
            Assert.IsTrue(o.WantsExistingInstance);
            CollectionAssert.AreEqual(new[] { "CMD:REFRESH" }, o.CommandQueue);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void Parse_UnshellIgnoresLaterArguments()
        {
            var o = CliParser.Parse(["--unshell", "--profile", "A"]);

            Assert.AreEqual(ShellAction.Unregister, o.ShellAction);
            Assert.IsNull(o.Profile);
            Assert.IsEmpty(o.CommandQueue);
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow("", false, null)]
        [DataRow(null, false, null)]
        [DataRow("CMD:EXIT", false, null)]
        [DataRow("PROFILE:", true, "")]
        [DataRow("PROFILE-SOURCE:Profile", true, "Profile")]
        public void TryParseProfileCommand_WithoutSource_UsesCommandLine(string value, bool expected, string expectedProfile)
        {
            Assert.AreEqual(expected, CliParser.TryParseProfileCommand(value, out string profile, out ApplySource source));
            Assert.AreEqual(expectedProfile, profile);
            Assert.AreEqual(ApplySource.CommandLine, source);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void Parse_ProfileQueuesExactlyOneCommand()
        {
            var o = CliParser.Parse(["--profile", "Profile"]);

            Assert.AreEqual("Profile", o.Profile);
            Assert.AreEqual(ApplySource.CommandLine, o.ProfileSource);
            Assert.AreEqual(1, o.CommandQueue.Count, "PROFILE was queued twice at one point");
            Assert.AreEqual("PROFILE:Profile", o.CommandQueue[0]);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void Parse_HeadlessWithoutSourceHint_RemainsCommandLine()
        {
            var o = CliParser.Parse(["--headless", "Profile"]);

            Assert.AreEqual(ApplySource.CommandLine, o.ProfileSource);
            Assert.AreEqual("PROFILE:Profile", o.CommandQueue[0]);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void Parse_DesktopContextMenuHint_CarriesTypedSourceIntoIpc()
        {
            var o = CliParser.Parse(["--headless", "Profile", "--source", "DesktopContextMenu"]);

            Assert.IsFalse(o.DevMode);
            Assert.AreEqual(ApplySource.DesktopContextMenu, o.ProfileSource);
            Assert.AreEqual("PROFILE-SOURCE:DesktopContextMenu:Profile", o.CommandQueue[0]);
            Assert.IsTrue(CliParser.TryParseProfileCommand(o.CommandQueue[0], out string profile, out ApplySource source));
            Assert.AreEqual("Profile", profile);
            Assert.AreEqual(ApplySource.DesktopContextMenu, source);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void Parse_StartMenuShortcutHint_CarriesTypedSourceIntoIpc()
        {
            var o = CliParser.Parse(["--profile", "Profile", "--source", "StartMenuShortcut"]);

            Assert.AreEqual(ApplySource.StartMenuShortcut, o.ProfileSource);
            Assert.AreEqual("PROFILE-SOURCE:StartMenuShortcut:Profile", o.CommandQueue[0]);
            Assert.IsTrue(CliParser.TryParseProfileCommand(o.CommandQueue[0], out string profile, out ApplySource source));
            Assert.AreEqual("Profile", profile);
            Assert.AreEqual(ApplySource.StartMenuShortcut, source);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void Parse_UnknownSourceHint_FallsBackToCommandLine()
        {
            var o = CliParser.Parse(["--profile", "Profile", "--source", "QuickSwitch"]);

            Assert.AreEqual(ApplySource.CommandLine, o.ProfileSource);
            Assert.AreEqual("PROFILE:Profile", o.CommandQueue[0]);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void TryParseProfileCommand_LegacyAndMalformedSource_FallBackToCommandLine()
        {
            Assert.IsTrue(CliParser.TryParseProfileCommand("PROFILE:Profile", out string legacyProfile, out ApplySource legacySource));
            Assert.AreEqual("Profile", legacyProfile);
            Assert.AreEqual(ApplySource.CommandLine, legacySource);

            Assert.IsTrue(CliParser.TryParseProfileCommand("PROFILE-SOURCE:Unknown:Profile", out string malformedProfile, out ApplySource malformedSource));
            Assert.AreEqual("Profile", malformedProfile);
            Assert.AreEqual(ApplySource.CommandLine, malformedSource);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void Parse_DevRedirect_UsesSameSourceBearingProfileCommand()
        {
            var o = CliParser.Parse(["--dev", "--profile", "Profile", "--source", "StartMenuShortcut"]);

            Assert.IsTrue(o.DevMode);
            Assert.AreEqual("PROFILE-SOURCE:StartMenuShortcut:Profile", o.CommandQueue[0]);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void Parse_ProfileAndHeadlessTogetherStillQueueOnce()
        {
            var o = CliParser.Parse(["--profile", "A", "--headless"]);

            Assert.AreEqual(1, o.CommandQueue.Count);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void Parse_DeveloperShellAction_IsExplicitAndShortCircuits()
        {
            var o = CliParser.Parse(["--shell-dev", "--profile", "A"]);

            Assert.AreEqual(ShellAction.RegisterDeveloper, o.ShellAction);
            Assert.IsNull(o.Profile);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void Parse_DeveloperDesktopContextInvocation_PreservesSourceThroughDevRouting()
        {
            var o = CliParser.Parse(["--dev", "--headless", "Profile", "--source", "DesktopContextMenu"]);

            Assert.IsTrue(o.DevMode);
            Assert.AreEqual(ApplySource.DesktopContextMenu, o.ProfileSource);
            Assert.AreEqual("PROFILE-SOURCE:DesktopContextMenu:Profile", o.CommandQueue[0]);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void Parse_ShellActionShortCircuits()
        {
            var o = CliParser.Parse(["--shell", "--profile", "A"]);

            Assert.AreEqual(ShellAction.Register, o.ShellAction);
            Assert.IsNull(o.Profile);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void Parse_FlagFollowedByFlagDoesNotConsumeIt()
        {
            var o = CliParser.Parse(["--profile", "--tray"]);

            Assert.IsNull(o.Profile);
            Assert.IsTrue(o.StartInTray, "--tray must still be parsed as its own flag");
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void Parse_ThemeWithoutValueQueuesEmptyTheme()
        {
            var o = CliParser.Parse(["--theme"]);

            Assert.IsTrue(o.IsTheme);
            Assert.AreEqual("THEME:", o.CommandQueue[0]);
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow(false, true, "--refresh")]
        [DataRow(false, true, "--theme")]
        [DataRow(false, false, "--theme", "Dark")]
        [DataRow(true, false, "--theme", "Dark", "--profile", "Profile A")]
        [DataRow(true, false, "--theme", "Dark", "--headless", "Profile A")]
        [DataRow(true, false, "--headless", "Profile A", "--theme")]
        [DataRow(true, false, "--refresh", "--profile", "Profile A")]
        [DataRow(true, false, "--refresh", "--headless", "Profile A")]
        public void Parse_CombinedFlags_KeepTheRequestedProfile(bool wantsProfile, bool onlyActsOnRunningInstance, params string[] args)
        {
            var o = CliParser.Parse(args);

            Assert.AreEqual(wantsProfile, o.WantsProfile);
            Assert.AreEqual(onlyActsOnRunningInstance, o.OnlyActsOnRunningInstance);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void Parse_DevModeIsNotExistingInstanceRequest()
        {
            var o = CliParser.Parse(["--dev"]);

            Assert.IsTrue(o.DevMode);
            Assert.IsFalse(o.WantsExistingInstance);
        }
    }
}
