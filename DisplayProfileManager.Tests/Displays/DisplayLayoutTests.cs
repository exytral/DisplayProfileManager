using System.Collections.Generic;

using Microsoft.VisualStudio.TestTools.UnitTesting;

using DisplayProfileManager.Displays;
using DisplayProfileManager.Displays.Models;

using static DisplayProfileManager.Displays.Interop.DisplayConfigNative;

namespace DisplayProfileManager.Tests.Displays
{
    [TestClass]
    public class DisplayLayoutTests
    {
        private const uint Active = (uint)DisplayConfigPathInfoFlags.Active;

        private readonly List<QueryDisplayConfigFlags> _queries = [];
        private readonly List<SetDisplayConfigFlags> _sets = [];
        private DisplayConfigPathInfo[] _paths;
        private DisplayConfigModeInfo[] _modes;
        private DisplayConfigPathInfo[] _sentPaths;
        private DisplayConfigModeInfo[] _sentModes;
        private int _queryResult;
        private int _setResult;

        [TestInitialize]
        public void ConnectTwoDisplays()
        {
            _paths = [Path(0, 100), Path(1, 200)];
            _modes = [Source(0, 0, 1920, 1080), Target(60), Source(1, 1920, 2560, 1440), Target(144)];
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void MatchingLayout_IsNotSetAgain()
        {
            Assert.IsTrue(Apply(true, Left(), Right()));
            Assert.IsEmpty(_sets);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void Windows10_NeverUsesVirtualRefreshRateFlags()
        {
            Assert.IsTrue(Apply(false, Left(refreshRate: 75), Right()));
            Assert.AreEqual(QueryDisplayConfigFlags.AllPaths, _queries[0]);
            Assert.AreEqual(0u, (uint)(_sets[0] & SetDisplayConfigFlags.VirtualRefreshRateAware));
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void Windows11_KeepsVirtualRefreshRatesInQueryAndSet()
        {
            Assert.IsTrue(Apply(true, Left(refreshRate: 75), Right()));
            Assert.AreEqual(QueryDisplayConfigFlags.AllPaths | QueryDisplayConfigFlags.VirtualRefreshRateAware, _queries[0]);
            Assert.AreEqual(SetDisplayConfigFlags.VirtualRefreshRateAware, _sets[0] & SetDisplayConfigFlags.VirtualRefreshRateAware);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void ChangedMode_IsSentWithTheOtherDisplayUntouched()
        {
            Assert.IsTrue(Apply(true, Left(width: 1280, height: 720, refreshRate: 75), Right()));
            Assert.AreEqual((1280u, 720u), (_sentModes[0].modeInfo.sourceMode.width, _sentModes[0].modeInfo.sourceMode.height));
            Assert.AreEqual(75000u, _sentModes[1].modeInfo.targetMode.targetVideoSignalInfo.vSyncFreq.Numerator);
            Assert.AreEqual((2560u, 1440u), (_sentModes[2].modeInfo.sourceMode.width, _sentModes[2].modeInfo.sourceMode.height));
            Assert.AreEqual((Active, Active), (_sentPaths[0].flags, _sentPaths[1].flags));
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void Positions_AreRelativeToThePrimaryDisplay()
        {
            var left = Left();
            var right = Right();
            (left.IsPrimary, right.IsPrimary) = (false, true);

            Assert.IsTrue(Apply(true, left, right));
            Assert.AreEqual(-1920, _sentModes[0].modeInfo.sourceMode.position.x);
            Assert.AreEqual(0, _sentModes[2].modeInfo.sourceMode.position.x);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void DisabledDisplay_IsTurnedOff()
        {
            var right = Right();
            right.IsEnabled = false;

            Assert.IsTrue(Apply(true, Left(), right));
            Assert.AreEqual((Active, 0u), (_sentPaths[0].flags, _sentPaths[1].flags));
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void FailedQuery_ReportsTheErrorAndSetsNothing()
        {
            _queryResult = 87;

            Assert.IsFalse(Apply(true, Left(refreshRate: 75), Right(), 87));
            Assert.IsEmpty(_sets);
        }

        [TestMethod]
        [TestCategory("Unit")]
        public void FailedSet_ReportsTheError()
        {
            _setResult = 31;

            Assert.IsFalse(Apply(true, Left(refreshRate: 75), Right(), 31));
            Assert.HasCount(1, _sets);
        }

        private bool Apply(bool isWindows11OrGreater, DisplayConfigInfo left, DisplayConfigInfo right, int expectedError = 0)
        {
            bool applied = DisplayConfigService.ApplyDisplayLayoutCore([left, right], isWindows11OrGreater, Query, Set, out int error);
            Assert.AreEqual(expectedError, error);
            return applied;
        }

        private int Query(
            QueryDisplayConfigFlags flags,
            out uint pathCount,
            out DisplayConfigPathInfo[] paths,
            out uint modeCount,
            out DisplayConfigModeInfo[] modes)
        {
            _queries.Add(flags);
            (paths, modes) = (_paths, _modes);
            (pathCount, modeCount) = ((uint)paths.Length, (uint)modes.Length);
            return _queryResult;
        }

        private int Set(uint pathCount, DisplayConfigPathInfo[] paths, uint modeCount, DisplayConfigModeInfo[] modes, SetDisplayConfigFlags flags)
        {
            _sets.Add(flags);
            (_sentPaths, _sentModes) = (paths, modes);
            return _setResult;
        }

        private static DisplayConfigInfo Left(int width = 1920, int height = 1080, double refreshRate = 60)
        {
            return new()
            {
                SourceId = 0,
                TargetId = 100,
                IsEnabled = true,
                IsPrimary = true,
                Width = width,
                Height = height,
                RefreshRate = refreshRate
            };
        }

        private static DisplayConfigInfo Right()
        {
            return new()
            {
                SourceId = 1,
                TargetId = 200,
                IsEnabled = true,
                Width = 2560,
                Height = 1440,
                RefreshRate = 144,
                DisplayPositionX = 1920
            };
        }

        private static DisplayConfigPathInfo Path(uint sourceId, uint targetId)
        {
            var path = new DisplayConfigPathInfo { flags = Active };
            path.sourceInfo.id = sourceId;
            path.sourceInfo.modeInfoIdx = sourceId * 2;
            path.targetInfo.id = targetId;
            path.targetInfo.rotation = 1;
            path.targetInfo.modeInfoIdx = sourceId * 2 + 1;
            return path;
        }

        private static DisplayConfigModeInfo Source(uint id, int x, uint width, uint height)
        {
            var mode = new DisplayConfigModeInfo { id = id };
            mode.modeInfo.sourceMode.width = width;
            mode.modeInfo.sourceMode.height = height;
            mode.modeInfo.sourceMode.position.x = x;
            return mode;
        }

        private static DisplayConfigModeInfo Target(uint refreshRate)
        {
            var mode = new DisplayConfigModeInfo();
            mode.modeInfo.targetMode.targetVideoSignalInfo.vSyncFreq.Numerator = refreshRate * 1000;
            mode.modeInfo.targetMode.targetVideoSignalInfo.vSyncFreq.Denominator = 1000;
            return mode;
        }
    }
}
