using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;

using Microsoft.VisualStudio.TestTools.UnitTesting;

using DisplayProfileManager.Application;

namespace DisplayProfileManager.Tests.Application
{
    [TestClass]
    public class AboutInfoProviderTests
    {
        [TestMethod]
        [TestCategory("Unit")]
        public void ApplicationVersionMetadata_ProvidersReflectAssemblyMetadata()
        {
            Assembly assembly = typeof(AboutInfoProvider).Assembly;
            string fileVersion = FileVersionInfo.GetVersionInfo(assembly.Location).FileVersion ?? string.Empty;
            string informationalVersion = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? string.Empty;

            Assert.IsFalse(string.IsNullOrWhiteSpace(fileVersion));
            Assert.IsFalse(string.IsNullOrWhiteSpace(informationalVersion));
            Assert.AreEqual(fileVersion, AboutInfoProvider.GetVersion());
            Assert.AreEqual(informationalVersion, AboutInfoProvider.GetInformationalVersion());
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void SystemManagementVersion_MatchesShippedAssemblyMetadata()
        {
            string actual = AboutInfoProvider.Libraries.SystemManagementVersion;
            var assembly = Assembly.Load(new AssemblyName(AboutInfoProvider.Libraries.SystemManagementName));
            string expected = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
            expected = !string.IsNullOrEmpty(expected) ? expected.Split('+')[0] : assembly.GetName().Version?.ToString(3) ?? string.Empty;

            Assert.IsFalse(string.IsNullOrWhiteSpace(actual));
            Assert.AreEqual(expected, actual);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void FormatLibraryDetails_MissingVersion_DoesNotRenderBareVersionPrefix()
        {
            string text = AboutInfoProvider.Libraries.FormatLibraryDetails(string.Empty, "MIT", "Windows system management");

            Assert.AreEqual(" (MIT) - Windows system management", text);
            Assert.IsFalse(text.Contains(" v "));
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void Contributors_All_HaveNamesDescriptionsAndSecureLinks()
        {
            var all = AboutInfoProvider.Contributors.All;

            CollectionAssert.AreEqual(
                new[] { AboutInfoProvider.Contributors.ExytralName, AboutInfoProvider.Contributors.Zac15987Name },
                all.Where(c => c.IsBaseAuthor).Select(c => c.Name).ToArray());
            Assert.AreEqual(all.Count(), all.Select(c => c.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count());
            foreach (var contributor in all)
            {
                Assert.IsTrue(contributor.Name.StartsWith('@'), contributor.Name);
                Assert.IsFalse(string.IsNullOrWhiteSpace(contributor.Description), contributor.Name);
                Assert.IsNotEmpty(contributor.Links, contributor.Name);
                foreach (var link in contributor.Links)
                {
                    Assert.IsFalse(string.IsNullOrWhiteSpace(link.Label), contributor.Name);
                    Assert.AreEqual(Uri.UriSchemeHttps, new Uri(link.Url).Scheme, contributor.Name);
                }
            }
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void Libraries_All_MatchThirdPartyLicenses()
        {
            string notices = File.ReadAllText(Path.Combine(FindRepoRoot(), "THIRD-PARTY-LICENSES.md"));
            string[] headings = notices.Split('\n').Where(line => line.StartsWith("## ", StringComparison.Ordinal)).Select(line => line[3..].Trim()).ToArray();

            CollectionAssert.AreEqual(headings, AboutInfoProvider.Libraries.All.Select(library => library.Name).ToArray());
            string[] licenses = notices
                .Split('\n')
                .Where(line => line.StartsWith("**License**: ", StringComparison.Ordinal))
                .Select(line => line[13..].Trim().Replace('-', ' '))
                .ToArray();
            CollectionAssert.AreEqual(licenses, AboutInfoProvider.Libraries.All.Select(library => $"{library.License.Replace('-', ' ')} License").ToArray());
            Assert.IsTrue(AboutInfoProvider.Libraries.All.All(library => !string.IsNullOrWhiteSpace(library.Description)));
        }

        private static string FindRepoRoot()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null && !File.Exists(Path.Combine(dir.FullName, "DisplayProfileManager.sln")))
                dir = dir.Parent;

            Assert.IsNotNull(dir, "Could not locate repository root.");
            return dir.FullName;
        }
    }
}
