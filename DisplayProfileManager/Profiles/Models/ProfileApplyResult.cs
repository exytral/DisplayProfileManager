using System;
using System.Collections.Generic;

namespace DisplayProfileManager.Profiles.Models
{
    public enum ApplySource { Unknown, Window, Tray, Hotkey, QuickSwitch, CommandLine, DesktopContextMenu, StartMenuShortcut, Startup }

    public class ProfileAppliedEventArgs(
        Profile profile,
        ApplySource source,
        long durationMilliseconds,
        string warningSummary = null,
        string noticeSummary = null) : EventArgs
    {
        public Profile Profile { get; } = profile;
        public ApplySource Source { get; } = source;
        public long DurationMilliseconds { get; } = durationMilliseconds;
        public string WarningSummary { get; } = warningSummary ?? string.Empty;
        public string NoticeSummary { get; } = noticeSummary ?? string.Empty;
    }

    public class ProfileApplyFailedEventArgs(Profile profile, ApplySource source, ProfileApplyResult result) : EventArgs
    {
        public Profile Profile { get; } = profile;
        public ApplySource Source { get; } = source;
        public ProfileApplyResult Result { get; } = result;
    }

    public class ProfileApplyResult
    {
        public bool Success { get; set; }
        public bool PrimaryChanged { get; set; }
        public bool DisplayConfigApplied { get; set; }
        public bool ResolutionChanged { get; set; }
        public bool DpiChanged { get; set; }
        public bool AudioSuccess { get; set; }
        public List<string> AudioNotConnected { get; set; } = [];

        public List<string> DisplaysNotConnected { get; set; } = [];

        public string RollbackSummary { get; set; } = string.Empty;

        public bool StoppedAtDisplays { get; set; }
        public bool MouseSuccess { get; set; } = true;
        public bool VrrSuccess { get; set; } = true;
        public bool WallpaperSuccess { get; set; } = true;
        public bool AdvancedColorSuccess { get; set; } = true;
        public bool ColorProfileSuccess { get; set; } = true;
        public bool CurrentProfilePersisted { get; set; } = true;
    }
}
