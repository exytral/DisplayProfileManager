using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media.Animation;

namespace DisplayProfileManager.UI.Presentation
{
    internal static class SelectionMotion
    {
        private const double DurationMs = 150.0;

        internal static bool? ClientAreaAnimationOverrideForTests;

        internal static bool IsEnabled => ClientAreaAnimationOverrideForTests ?? SystemParameters.ClientAreaAnimation;

        internal static DoubleAnimation Create(double from, double to)
        {
            return new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(DurationMs), FillBehavior.Stop)
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut }
            };
        }

        internal static void InstallCheckBoxFade()
        {
            var handler = new RoutedEventHandler((sender, _) => FadeChange((CheckBox)sender));
            EventManager.RegisterClassHandler(typeof(CheckBox), ToggleButton.CheckedEvent, handler);
            EventManager.RegisterClassHandler(typeof(CheckBox), ToggleButton.IndeterminateEvent, handler);
            EventManager.RegisterClassHandler(typeof(CheckBox), ToggleButton.UncheckedEvent, handler);
        }

        internal static void FadeChange(CheckBox checkBox)
        {
            // A cleared dash would fade out as a check mark
            bool cleared = checkBox.IsChecked == false;
            if ((cleared && checkBox.IsThreeState) || !IsEnabled || !checkBox.IsLoaded) return;

            if (checkBox.Template?.FindName("CheckFill", checkBox) is UIElement fill)
                fill.BeginAnimation(UIElement.OpacityProperty, cleared ? Create(1.0, 0.0) : Create(0.0, 1.0));
        }
    }
}
