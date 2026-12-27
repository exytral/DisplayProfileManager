using System;
using System.Threading.Tasks;

namespace DisplayProfileManager.Application
{
    internal enum AboutUpdateCheckOutcomeKind
    {
        UpToDate,
        UpdateAvailable,
        UpdateInCooldown,
        Failed
    }

    internal sealed class AboutUpdateCheckOutcome
    {
        public AboutUpdateCheckOutcomeKind Kind { get; init; }
        public string LatestVersion { get; init; } = string.Empty;
        public string ReleaseUrl { get; init; } = string.Empty;
        public string Message { get; init; } = string.Empty;
    }

    internal sealed class AboutUpdateCheckCoordinator
    {
        private readonly Func<Task<UpdateCheckResult>> _checkAsync;
        private bool _isChecking;

        public AboutUpdateCheckCoordinator(Func<Task<UpdateCheckResult>> checkAsync) => _checkAsync = checkAsync ?? throw new ArgumentNullException(nameof(checkAsync));

        public bool IsChecking => _isChecking;

        public async Task<AboutUpdateCheckOutcome> CheckNowAsync(Action<bool> setBusy = null)
        {
            if (_isChecking)
            {
                return null;
            }

            _isChecking = true;
            setBusy?.Invoke(true);
            try
            {
                var result = await _checkAsync();
                return InterpretResult(result);
            }
            catch
            {
                return new AboutUpdateCheckOutcome
                {
                    Kind = AboutUpdateCheckOutcomeKind.Failed,
                    Message = "Failed to check for updates."
                };
            }
            finally
            {
                _isChecking = false;
                setBusy?.Invoke(false);
            }
        }

        internal static AboutUpdateCheckOutcome InterpretResult(UpdateCheckResult result)
        {
            if (result == null)
            {
                return new AboutUpdateCheckOutcome
                {
                    Kind = AboutUpdateCheckOutcomeKind.Failed,
                    Message = "Failed to check for updates."
                };
            }

            if (result.UpdateAvailable)
            {
                return new AboutUpdateCheckOutcome
                {
                    Kind = AboutUpdateCheckOutcomeKind.UpdateAvailable,
                    LatestVersion = result.LatestVersion ?? string.Empty,
                    ReleaseUrl = result.ReleaseUrl ?? string.Empty,
                    Message = $"Version {result.LatestVersion} is available."
                };
            }

            if (result.CooldownDaysLeft > 0)
            {
                string days = result.CooldownDaysLeft == 1 ? "1 more day" : $"{result.CooldownDaysLeft} more days";
                return new AboutUpdateCheckOutcome
                {
                    Kind = AboutUpdateCheckOutcomeKind.UpdateInCooldown,
                    LatestVersion = result.LatestVersion ?? string.Empty,
                    ReleaseUrl = result.ReleaseUrl ?? string.Empty,
                    Message = $"Version {result.LatestVersion} is available. Waiting {days} is recommended."
                };
            }

            return new AboutUpdateCheckOutcome
            {
                Kind = AboutUpdateCheckOutcomeKind.UpToDate,
                LatestVersion = result.LatestVersion ?? string.Empty,
                ReleaseUrl = result.ReleaseUrl ?? string.Empty,
                Message = "You are up to date."
            };
        }
    }
}
