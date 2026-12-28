using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace DisplayProfileManager.UI.Presentation
{
    public static class SegmentSlideBehavior
    {
        public static readonly DependencyProperty IsEnabledProperty = DependencyProperty.RegisterAttached(
            "IsEnabled",
            typeof(bool),
            typeof(SegmentSlideBehavior),
            new PropertyMetadata(false, OnIsEnabledChanged));

        private static readonly DependencyProperty PreviousBoundsProperty = DependencyProperty.RegisterAttached(
            "PreviousBounds",
            typeof(Rect),
            typeof(SegmentSlideBehavior),
            new PropertyMetadata(Rect.Empty));

        public static bool GetIsEnabled(DependencyObject element) => (bool)element.GetValue(IsEnabledProperty);
        public static void SetIsEnabled(DependencyObject element, bool value) => element.SetValue(IsEnabledProperty, value);

        private static void OnIsEnabledChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is not Border selector) return;

            selector.RemoveHandler(ToggleButton.UncheckedEvent, (RoutedEventHandler)Selector_Unchecked);
            selector.RemoveHandler(ToggleButton.CheckedEvent, (RoutedEventHandler)Selector_Checked);
            if ((bool)e.NewValue)
            {
                selector.AddHandler(ToggleButton.UncheckedEvent, (RoutedEventHandler)Selector_Unchecked);
                selector.AddHandler(ToggleButton.CheckedEvent, (RoutedEventHandler)Selector_Checked);
            }
        }

        private static void Selector_Unchecked(object sender, RoutedEventArgs e)
        {
            var selector = (Border)sender;
            HideNextDivider(e.OriginalSource, false);
            selector.SetValue(PreviousBoundsProperty, GetBounds(selector, FindSelection(e.OriginalSource)));
            selector.Dispatcher.BeginInvoke(() => selector.ClearValue(PreviousBoundsProperty));
        }

        private static void Selector_Checked(object sender, RoutedEventArgs e)
        {
            var selector = (Border)sender;
            HideNextDivider(e.OriginalSource, true);
            var from = (Rect)selector.GetValue(PreviousBoundsProperty);
            selector.ClearValue(PreviousBoundsProperty);

            var selection = FindSelection(e.OriginalSource);
            if (selection == null) return;

            selection.RenderTransform = Transform.Identity;
            var to = GetBounds(selector, selection);
            if (from.IsEmpty || to.IsEmpty || !SelectionMotion.IsEnabled) return;

            var scale = new ScaleTransform();
            var translate = new TranslateTransform();
            selection.RenderTransform = new TransformGroup { Children = { scale, translate } };
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, SelectionMotion.Create(from.Width / to.Width, 1.0));
            translate.BeginAnimation(TranslateTransform.XProperty, SelectionMotion.Create(from.X - to.X, 0.0));
        }

        private static void HideNextDivider(object source, bool hide)
        {
            if (source is not RadioButton { Parent: Panel panel } segment) return;

            int index = panel.Children.IndexOf(segment) + 1;
            if (index == panel.Children.Count || panel.Children[index] is not RadioButton next) return;

            next.ApplyTemplate();
            if (next.Template?.FindName("Separator", next) is not UIElement divider) return;

            if (hide)
                divider.Visibility = Visibility.Hidden;
            else
                divider.ClearValue(UIElement.VisibilityProperty);
        }

        private static FrameworkElement FindSelection(object source) => source is RadioButton segment ? segment.Template?.FindName("Selection", segment) as FrameworkElement : null;

        private static Rect GetBounds(Border selector, FrameworkElement selection)
        {
            return selection is { ActualWidth: > 0 } && selector.IsAncestorOf(selection)
                ? selection.TransformToAncestor(selector).TransformBounds(new Rect(selection.RenderSize))
                : Rect.Empty;
        }
    }
}
