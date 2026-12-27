using System;
using System.Windows;
using System.Windows.Controls;

namespace DisplayProfileManager.UI.Controls
{
    internal sealed class ProfileChoiceCheckBox : CheckBox
    {
        private string _help = string.Empty;
        private string _onText = "On";
        private string _offText = "Off";
        private string _unsetText = "Skip";

        internal event EventHandler ChoiceChanged;

        internal ProfileChoiceCheckBox()
        {
            IsThreeState = true;
            SetResourceReference(StyleProperty, typeof(CheckBox));
            ToolTipService.SetShowOnDisabled(this, true);
            UpdateToolTip();
        }

        internal string Help
        {
            get => _help;
            set { _help = value; UpdateToolTip(); }
        }

        internal string OnText
        {
            get => _onText;
            set { _onText = value; UpdateToolTip(); }
        }

        internal string OffText
        {
            get => _offText;
            set { _offText = value; UpdateToolTip(); }
        }

        internal string UnsetText
        {
            get => _unsetText;
            set { _unsetText = value; UpdateToolTip(); }
        }

        internal static bool? NextChoice(bool? choice)
        {
            // The stock order would turn an unset choice off first
            return choice switch
            {
                null => true,
                true => false,
                false => null
            };
        }

        protected override void OnToggle() => SetCurrentValue(IsCheckedProperty, NextChoice(IsChecked));

        protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
        {
            base.OnPropertyChanged(e);
            if (e.Property != IsCheckedProperty) return;

            UpdateToolTip();
            ChoiceChanged?.Invoke(this, EventArgs.Empty);
        }

        private void UpdateToolTip()
        {
            string choice = IsChecked switch { true => OnText, false => OffText, null => UnsetText };
            ToolTip = string.IsNullOrEmpty(Help) ? choice : $"{choice}. {Help}";
            System.Windows.Automation.AutomationProperties.SetHelpText(this, (string)ToolTip);
        }
    }
}
