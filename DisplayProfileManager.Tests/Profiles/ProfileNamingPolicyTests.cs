using System;
using System.Collections.Generic;
using System.Linq;

using Microsoft.VisualStudio.TestTools.UnitTesting;

using DisplayProfileManager.Profiles.Models;
using DisplayProfileManager.Profiles.Policy;

namespace DisplayProfileManager.Tests.Profiles
{
    [TestClass]
    public class ProfileNamingPolicyTests
    {
        [TestMethod]
        [TestCategory("Unit")]
        [Timeout(5000)]
        public void SaturatedMarkerChainTerminatesWithDistinctBoundedName()
        {
            var saturated = string.Concat(Enumerable.Repeat(" (123)", 10));
            var result = ProfileNamingPolicy.GetUniqueProfileName([new Profile(saturated)], saturated);
            Assert.AreNotEqual(saturated, result);
            Assert.IsTrue(result.Length <= 60);
            Assert.AreEqual("… (1)", result);
            Assert.AreNotEqual(saturated, ProfileNamingPolicy.GetDuplicateProfileName([new Profile(saturated)], saturated));
        }

        [TestMethod]
        [TestCategory("Unit")]
        [Timeout(5000)]
        public void RepeatedCopyChainsAndCaseInsensitiveCollisionsProgress()
        {
            var chain = string.Concat(Enumerable.Repeat(" - Copy", 12));
            var profiles = new List<Profile> { new(chain), new("… (1)") };
            var result = ProfileNamingPolicy.GetUniqueProfileName(profiles, chain);
            Assert.AreNotEqual(chain, result);
            Assert.IsTrue(result.Length <= 60);
            var ordinary = ProfileNamingPolicy.GetDuplicateProfileName([new Profile("Profile"), new Profile("PROFILE - COPY")], "Profile");
            Assert.AreEqual("Profile - Copy (1)", ordinary);
        }

        [TestMethod]
        [TestCategory("Unit")]
        [Timeout(5000)]
        public void NearLimitAndOccupiedPoolsRemainFinite()
        {
            foreach (var count in new[] { 59, 60, 61 })
            {
                var name = new string('B', count);
                var taken = new List<Profile> { new(name) };
                var first = ProfileNamingPolicy.GetUniqueProfileName(taken, name);
                Assert.IsTrue(first.Length <= 60);
                taken.Add(new Profile(first));
                var second = ProfileNamingPolicy.GetUniqueProfileName(taken, name);
                Assert.AreNotEqual(first, second);
                Assert.IsTrue(second.Length <= 60);
            }
        }

        [TestMethod]
        [TestCategory("Unit")]
        [Timeout(5000)]
        public void ActualAstralCutoffNeverSplitsSurrogatePair()
        {
            var stem = new string('A', 54) + "😀" + new string('Z', 4);
            var result = ProfileNamingPolicy.GetUniqueProfileName([new Profile(stem)], stem);
            Assert.IsTrue(result.Length <= 60);
            AssertWellFormed(result);
        }

        [TestMethod]
        [TestCategory("Unit")]
        [Timeout(5000)]
        public void RepeatedTruncatedAliasUsesCompactFreeCandidate()
        {
            var stem = string.Concat(Enumerable.Repeat(" (123)", 9)) + " (12)";
            var occupiedAlias = stem + " ";
            var result = ProfileNamingPolicy.GetUniqueProfileName([new Profile(stem), new Profile(occupiedAlias)], stem);
            Assert.AreEqual("… (1)", result);
            Assert.IsTrue(result.Length <= 60);
        }

        [TestMethod]
        [TestCategory("Unit")]
        [Timeout(5000)]
        public void FullyOccupiedTenThousandCandidatesFailWithFiniteException()
        {
            var profiles = Enumerable.Range(1, 10000).Select(n => new Profile($"Profile ({n})")).ToList();
            profiles.Add(new Profile("Profile"));
            Assert.ThrowsExactly<InvalidOperationException>(() => ProfileNamingPolicy.GetUniqueProfileName(profiles, "Profile"));
        }

        [TestMethod]
        [TestCategory("Unit")]
        [Timeout(5000)]
        public void OnePassEnumerableIsNotReEnumerated()
        {
            var reads = 0;
            IEnumerable<Profile> Source()
            {
                reads++;
                if (reads != 1)
                {
                    throw new InvalidOperationException("Repeated enumeration");
                }
                yield return new Profile("Profile");
                yield return new Profile("Profile (1)");
            }
            Assert.AreEqual("Profile (2)", ProfileNamingPolicy.GetUniqueProfileName(Source(), "Profile"));
            Assert.AreEqual(1, reads);
        }

        [TestMethod]
        [TestCategory("Unit")]
        [Timeout(5000)]
        public void GiantMarkerChainAstralDuplicatePreservesCopyAndUtf16()
        {
            var name = new string('G', 59) + "😀" + string.Concat(Enumerable.Repeat(" (123)", 9));
            var result = ProfileNamingPolicy.GetDuplicateProfileName([new Profile(name)], name);
            Assert.IsTrue(result.Length <= 60);
            Assert.IsTrue(result.EndsWith(" - Copy", StringComparison.Ordinal));
            Assert.AreNotEqual(name, result);
            AssertWellFormed(result);
            AssertWellFormed(ProfileNamingPolicy.Compose(name, " - Copy"));
        }

        [TestMethod]
        [TestCategory("Unit")]
        [Timeout(5000)]
        public void AllMarkerDuplicateRetainsCopySuffix()
        {
            var name = string.Concat(Enumerable.Repeat(" (123)", 9)) + " (12)";
            var result = ProfileNamingPolicy.GetDuplicateProfileName([new Profile(name)], name);
            Assert.IsTrue(result.Length <= 60);
            Assert.IsTrue(result.EndsWith(" - Copy", StringComparison.Ordinal));
            Assert.AreNotEqual(name, result);
        }

        [TestMethod]
        [TestCategory("Unit")]
        [Timeout(5000)]
        public void GiantMarkerCopyCollisionRetainsNumberedCopyConvention()
        {
            var name = new string('G', 59) + "😀" + string.Concat(Enumerable.Repeat(" (123)", 9));
            var first = ProfileNamingPolicy.Compose(name, " - Copy");
            var result = ProfileNamingPolicy.GetDuplicateProfileName([new Profile(name), new Profile(first)], name);
            Assert.IsTrue(result.Length <= 60);
            Assert.IsTrue(result.EndsWith(" (1)", StringComparison.Ordinal));
            AssertWellFormed(result);
        }

        private static void AssertWellFormed(string value)
        {
            for (int i = 0; i < value.Length; i++)
            {
                if (char.IsHighSurrogate(value[i]))
                {
                    Assert.IsTrue(i + 1 < value.Length && char.IsLowSurrogate(value[i + 1]));
                    i++;
                }
                else
                {
                    Assert.IsFalse(char.IsLowSurrogate(value[i]));
                }
            }
        }
    }
}
