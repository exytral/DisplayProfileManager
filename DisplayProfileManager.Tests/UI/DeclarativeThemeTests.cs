using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;

using Microsoft.VisualStudio.TestTools.UnitTesting;

using DisplayProfileManager.UI.Themes;

namespace DisplayProfileManager.Tests.UI
{
    [TestClass]
    public class DeclarativeThemeTests
    {
        private const string Prefix = "<ResourceDictionary xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\">";

        private const string Six = "<Color x:Key=\"BackgroundColor\">#112233</Color>" +
            "<SolidColorBrush x:Key=\"WindowBackgroundBrush\" Color=\"{StaticResource BackgroundColor}\"/>" +
            "<SolidColorBrush x:Key=\"PrimaryTextBrush\" Color=\"White\"/>" +
            "<SolidColorBrush x:Key=\"ContentBackgroundBrush\" Color=\"Black\"/>" +
            "<SolidColorBrush x:Key=\"BorderBrush\" Color=\"#001122\"/>" +
            "<SolidColorBrush x:Key=\"ButtonBackgroundBrush\" Color=\"#112233\"/>" +
            "<SolidColorBrush x:Key=\"ButtonForegroundBrush\" Color=\"White\"/>";

        private static void Load(string xml, Action<string> check)
        {
            string file = Path.Combine(Path.GetTempPath(), "dpm-theme-synthetic-" + Guid.NewGuid().ToString("N") + ".xaml");
            try
            {
                File.WriteAllText(file, xml, Encoding.UTF8);
                check(file);
            }
            finally
            {
                File.Delete(file);
            }
        }

        private static void AssertRejected(string resources, string message)
        {
            Load(Prefix + resources + "</ResourceDictionary>", file =>
            {
                var error = Assert.ThrowsExactly<InvalidDataException>(() => ThemeStore.ReadDeclarativeTheme(file));
                Assert.AreEqual(message, error.Message);
            });
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void SafeColorsReferencesAndShadow_AreParsedAsData()
        {
            string xml = Prefix +
                         Six +
                         "<DropShadowEffect x:Key=\"CardShadow\" Color=\"Black\" ShadowDepth=\"2\" Opacity=\"0.15\" BlurRadius=\"8\" Direction=\"270\"/></ResourceDictionary>";
            Load(xml, file => Assert.AreEqual(8, ThemeStore.ReadDeclarativeTheme(file).Count));
        }

        [TestMethod]
        [TestCategory("Unit")]
        public async System.Threading.Tasks.Task SyntheticImportDiscoveryAndReload_UseDeclarativeParser()
        {
            string root = Path.Combine(Path.GetTempPath(), "dpm-theme-root-" + Guid.NewGuid().ToString("N"));
            string external = Path.Combine(Path.GetTempPath(), "dpm-theme-source-" + Guid.NewGuid().ToString("N") + ".xaml");
            try
            {
                Directory.CreateDirectory(root);
                File.WriteAllText(external, Prefix + Six + "</ResourceDictionary>");
                var store = new ThemeStore(root);
                string imported = await store.ImportThemeAsync(external);
                Assert.IsNotNull(imported);
                Assert.IsTrue(store.IsUserTheme(imported));
                Assert.IsNotNull(store.LoadUserTheme(imported));
                var themes = new System.Collections.Generic.Dictionary<string, System.Windows.ResourceDictionary>();
                store.LoadThemesFromFolder(themes);
                Assert.IsTrue(themes.ContainsKey(imported));
            }
            finally
            {
                if (File.Exists(external))
                    File.Delete(external);
                if (Directory.Exists(root))
                    Directory.Delete(root, true);
            }
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void IsUsableUserTheme_AcceptsOnlyCompleteThemesInTheFolder()
        {
            string root = Path.Combine(Path.GetTempPath(), "dpm-theme-root-" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(root);
                File.WriteAllText(Path.Combine(root, "Complete.xaml"), Prefix + Six + "</ResourceDictionary>");
                File.WriteAllText(Path.Combine(root, "Incomplete.xaml"), Prefix + "<Color x:Key=\"BackgroundColor\">#112233</Color></ResourceDictionary>");
                File.WriteAllText(Path.Combine(root, "Broken.xaml"), "not a theme");
                var store = new ThemeStore(root);

                Assert.IsTrue(store.IsUsableUserTheme("Complete"));
                Assert.IsFalse(store.IsUsableUserTheme("Incomplete"));
                Assert.IsFalse(store.IsUsableUserTheme("Broken"));
                Assert.IsFalse(store.IsUsableUserTheme("Missing"));
            }
            finally
            {
                if (Directory.Exists(root))
                    Directory.Delete(root, true);
            }
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void FiveAccentTokens_UseDistinctInjectedPaletteValues()
        {
            string[] tokens = ["AccentColor", "AccentColorDark1", "AccentColorDark2", "AccentColorLight1", "AccentColorLight2"];
            var colors = new System.Collections.Generic.Dictionary<string, System.Windows.Media.Color>();
            for (int i = 0; i < tokens.Length; i++)
                colors[tokens[i]] = System.Windows.Media.Color.FromRgb((byte)(10 + i), (byte)(20 + i), (byte)(30 + i));

            string xml = Prefix + Six;
            foreach (string name in tokens)
                xml += "<SolidColorBrush x:Key=\"" + name + "Brush\" Color=\"{DynamicResource {x:Static SystemColors." + name + "Key}}\"/>";
            xml += "</ResourceDictionary>";

            var dict = ThemeStore.ReadDeclarativeThemeBytes(Encoding.UTF8.GetBytes(xml), token => colors[token]);
            foreach (string name in tokens)
            {
                Assert.AreEqual(colors[name], ((System.Windows.Media.SolidColorBrush)dict[name + "Brush"]).Color);
            }
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void PackagedColorThemes_ParseAndDefineTheSameKeys()
        {
            string root = AppContext.BaseDirectory;
            while (root != null && !File.Exists(Path.Combine(root, "DisplayProfileManager", "UI", "Themes", "Light.xaml")))
                root = Directory.GetParent(root)?.FullName;

            Assert.IsNotNull(root, "Source theme fixture root not found");
            string[] expectedKeys = null;
            foreach (string name in new[] { "Light", "Dark", "Black" })
            {
                var dict = ThemeStore.ReadDeclarativeTheme(Path.Combine(root, "DisplayProfileManager", "UI", "Themes", name + ".xaml"));
                string[] keys = [.. dict.Keys.Cast<object>().Select(key => key.ToString()).Order(StringComparer.Ordinal)];
                expectedKeys ??= keys;
                CollectionAssert.AreEqual(expectedKeys, keys, name);
            }

            string[] themeFiles = ["Light.xaml", "Dark.xaml", "Black.xaml"];
            string[] sources = [.. Directory.GetFiles(Path.Combine(root, "DisplayProfileManager", "UI"), "*.xaml", SearchOption.AllDirectories)
                .Where(file => !themeFiles.Contains(Path.GetFileName(file)))
                .Select(File.ReadAllText)];
            var defined = sources.SelectMany(xaml => Regex.Matches(xaml, @"x:Key=""(\w+)""")).Select(m => m.Groups[1].Value).Concat(expectedKeys).ToHashSet();
            string[] missing = [.. sources
                .SelectMany(xaml => Regex.Matches(xaml, @"\{DynamicResource (\w+)\}"))
                .Select(m => m.Groups[1].Value)
                .Distinct()
                .Where(key => !defined.Contains(key))];
            Assert.IsEmpty(missing, string.Join(", ", missing));
        }

        [TestMethod]
        [TestCategory("Unit")]
        [DataRow("<Button x:Key=\"Unexpected\"/>", "Unsupported theme object type")]
        [DataRow("<SolidColorBrush x:Key=\"Extra\" Color=\"{Binding Path=Foo}\"/>", "Unsupported color expression")]
        [DataRow("<ResourceDictionary.MergedDictionaries/>", "Invalid or duplicate resource key")]
        [DataRow("<SolidColorBrush x:Key=\"Extra\" Color=\"{StaticResource Missing}\"/>", "Unresolved color resource")]
        [DataRow("<SolidColorBrush x:Key=\"Extra\" Color=\"{DynamicResource {x:Static SystemColors.WindowColorKey}}\"/>", "Unsupported system color")]
        [DataRow("<SolidColorBrush x:Key=\"Extra\" Color=\"Black\" Opacity=\"2\"/>", "Invalid numeric theme value")]
        [DataRow("<SolidColorBrush x:Key=\"Extra\" Color=\"NotAColor\"/>", "Invalid color")]
        [DataRow("<SolidColorBrush x:Key=\"BorderBrush\" Color=\"Black\"/>", "Invalid or duplicate resource key")]
        [DataRow("<SolidColorBrush x:Key=\"Extra\"/>", "Brush has no color")]
        public void InvalidResources_AreRejected(string resource, string message) => AssertRejected(Six + resource, message);

        [TestMethod]
        [TestCategory("Unit")]
        public void ExternalEntities_AreRejected() => Load("<!DOCTYPE x [<!ENTITY e SYSTEM \"file:///x\">]>" + Prefix + Six + "</ResourceDictionary>", file => Assert.ThrowsExactly<XmlException>(() => ThemeStore.ReadDeclarativeTheme(file)));

        [TestMethod]
        [TestCategory("Unit")]
        public void MissingOversizedAndTooManyResources_AreRejected()
        {
            AssertRejected(string.Empty, "Theme is missing required resources");
            AssertRejected(Six + new string(' ', 131072), "Theme exceeds the size limit");
            AssertRejected(Six + string.Concat(Enumerable.Range(0, 128).Select(i => $"<Color x:Key=\"Extra{i}\">Black</Color>")), "Too many theme resources");
        }
    }
}
