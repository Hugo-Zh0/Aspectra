using System.Windows;
using System.Windows.Controls;

namespace Aspectra
{
    /// <summary>
    /// An attached property whose animation drives ScrollViewer.ScrollToVerticalOffset,
    /// so the scroll position can be animated smoothly (VerticalOffset itself is read-only
    /// and can't be animated directly).
    /// </summary>
    public static class ScrollAnimationBehavior
    {
        public static readonly DependencyProperty VerticalOffsetProperty =
            DependencyProperty.RegisterAttached(
                "VerticalOffset", typeof(double), typeof(ScrollAnimationBehavior),
                new PropertyMetadata(0.0, OnVerticalOffsetChanged));

        public static void SetVerticalOffset(DependencyObject target, double value) =>
            target.SetValue(VerticalOffsetProperty, value);

        public static double GetVerticalOffset(DependencyObject target) =>
            (double)target.GetValue(VerticalOffsetProperty);

        private static void OnVerticalOffsetChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is ScrollViewer viewer)
                viewer.ScrollToVerticalOffset((double)e.NewValue);
        }
    }
}
