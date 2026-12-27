using System.Collections.Generic;
using System.Linq;

using DisplayProfileManager.Profiles.Models;

namespace DisplayProfileManager.UI.Presentation
{
    public static class ProfileApplyFormatter
    {
        internal static string GetApplyWarningSummary(ProfileApplyResult result)
        {
            if (result == null)
            {
                return string.Empty;
            }

            var failures = new List<string>();
            if (!result.VrrSuccess) failures.Add("Variable Refresh Rate");
            if (!result.AdvancedColorSuccess) failures.Add("Advanced Color");
            if (!result.ColorProfileSuccess) failures.Add("Color Profile");
            if (!result.DpiChanged) failures.Add("DPI");
            if (!result.WallpaperSuccess) failures.Add("Wallpaper");
            if (!result.AudioSuccess) failures.Add("Audio");
            if (!result.MouseSuccess) failures.Add("Mouse");
            if (!result.CurrentProfilePersisted) failures.Add("Current Profile Marker");

            return string.Join(", ", failures);
        }

        internal static string GetApplyNoticeSummary(ProfileApplyResult result) => result?.AudioNotConnected is { Count: > 0 } missing ? $"{string.Join(", ", missing)} not connected, skipped" : string.Empty;

        internal static string AppendApplySummaries(string message, string warningSummary, string noticeSummary)
        {
            if (!string.IsNullOrEmpty(warningSummary))
                message += $" — {warningSummary} failed to apply";

            return string.IsNullOrEmpty(noticeSummary) ? message : $"{message} — {noticeSummary}";
        }

        internal static string GetApplyFailureStatus(string profileName, ApplySource source, ProfileApplyResult result) => GetApplyFailureStatusVariants(profileName, source, result)[0].Full;

        internal static IReadOnlyList<StatusText> GetApplyFailureStatusVariants(string profileName, ApplySource source, ProfileApplyResult result)
        {
            string via = source switch
            {
                ApplySource.Tray => " from tray",
                ApplySource.Hotkey => " by hotkey",
                ApplySource.QuickSwitch => " by Quick Switch",
                ApplySource.CommandLine => " via CLI",
                ApplySource.DesktopContextMenu => " from desktop context menu",
                ApplySource.StartMenuShortcut => " from Start menu",
                ApplySource.Startup => " at startup",
                _ => string.Empty
            };

            string head = result is { StoppedAtDisplays: true } ? $"Failed to switch to '{profileName}'{via}" : $"'{profileName}' failed{via}";
            string rollback = string.IsNullOrEmpty(result?.RollbackSummary) ? null : result.RollbackSummary;
            StatusText Compose(string cause)
            {
                string outcome = string.Join(StatusPresenter.Separator, new[] { cause, rollback }.Where(p => p != null));
                return new StatusText(head, outcome.Length == 0 ? null : outcome);
            }

            if (result?.DisplaysNotConnected is { Count: > 0 } missing)
            {
                var variants = new List<StatusText> { Compose($"{string.Join(", ", missing)} not connected, nothing changed") };
                if (missing.Count > 1)
                    variants.Add(Compose($"{missing[0]} and {missing.Count - 1} more not connected, nothing changed"));
                variants.Add(Compose(missing.Count == 1
                    ? "1 display not connected, nothing changed"
                    : $"{missing.Count} displays not connected, nothing changed"));
                return variants;
            }

            return [Compose(result is { StoppedAtDisplays: true } or { DisplayConfigApplied: false } ? "display layout failed" : null)];
        }

        internal static string GetApplySourceLabel(ApplySource source)
        {
            return source switch
            {
                ApplySource.Window => "Applied",
                ApplySource.Tray => "Applied from tray",
                ApplySource.Hotkey => "Applied by hotkey",
                ApplySource.QuickSwitch => "Applied by Quick Switch",
                ApplySource.CommandLine => "Applied via CLI",
                ApplySource.DesktopContextMenu => "Applied from desktop context menu",
                ApplySource.StartMenuShortcut => "Applied from Start menu",
                ApplySource.Startup => "Applied at startup",
                _ => "Applied"
            };
        }

        public static string GetApplyResultErrorMessage(string profileName, ProfileApplyResult result)
        {
            string afterFailure = string.IsNullOrEmpty(result.RollbackSummary) ? string.Empty : $"\nAfter the failure: {result.RollbackSummary}.";

            if (result.StoppedAtDisplays)
            {
                if (result.DisplaysNotConnected is { Count: > 0 } missing)
                {
                    return $"Failed to switch to '{profileName}'.\n\nNot connected: {string.Join(", ", missing)}.\nNothing was changed.";
                }

                return $"Failed to switch to '{profileName}'.\n\n" +
                       "The display layout could not be applied, so the rest of the profile was skipped." +
                       afterFailure;
            }

            string errorDetails =
                $"Failed to apply profile '{profileName}'.\n" +
                $"Some settings may not have been applied correctly.\n\n" +
                $"Variable Refresh Rate: {result.VrrSuccess},\n" +
                $"Display Layout: {result.DisplayConfigApplied},\n" +
                $"Advanced Color: {result.AdvancedColorSuccess},\n" +
                $"Color Profile: {result.ColorProfileSuccess},\n" +
                $"DPI: {result.DpiChanged},\n" +
                $"Wallpaper: {result.WallpaperSuccess},\n" +
                $"Audio: {result.AudioSuccess},\n" +
                $"Mouse: {result.MouseSuccess}" + afterFailure;

            return errorDetails;
        }
    }
}
