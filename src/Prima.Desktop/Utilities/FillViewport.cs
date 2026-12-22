namespace Prima.Desktop.Utilities
{
    using System;
    using Avalonia;
    using Avalonia.Controls;
    using Avalonia.Layout;
    using Avalonia.VisualTree;

    /// <summary>
    /// Lets a control on a scrolling page grow into the height the page leaves free, so it gets taller as the
    /// window does. The control never gets smaller than its <see cref="Layoutable.MinHeight"/>; when the page is
    /// taller than the window, it keeps that height and the page scrolls as before.
    /// </summary>
    /// <example>
    /// <code>&lt;ctl:LossChart MinHeight="200" util:FillViewport.IsEnabled="True" /&gt;</code>
    /// </example>
    public static class FillViewport
    {
        /// <summary>
        /// Whether the control grows into the free height of the nearest <see cref="ScrollViewer"/> around it.
        /// </summary>
        public static readonly AttachedProperty<bool> IsEnabledProperty =
            AvaloniaProperty.RegisterAttached<Control, bool>("IsEnabled", typeof(FillViewport));

        private static readonly AttachedProperty<Action?> UnsubscribeProperty =
            AvaloniaProperty.RegisterAttached<Control, Action?>("Unsubscribe", typeof(FillViewport));

        static FillViewport()
        {
            IsEnabledProperty.Changed.AddClassHandler<Control>(OnIsEnabledChanged);
        }

        /// <summary>
        /// Gets whether the control fills the free height.
        /// </summary>
        /// <param name="control">The control.</param>
        /// <returns>True when it fills the free height.</returns>
        public static bool GetIsEnabled(Control control)
        {
            ArgumentNullException.ThrowIfNull(control);
            return control.GetValue(IsEnabledProperty);
        }

        /// <summary>
        /// Sets whether the control fills the free height.
        /// </summary>
        /// <param name="control">The control.</param>
        /// <param name="value">True to fill the free height.</param>
        public static void SetIsEnabled(Control control, bool value)
        {
            ArgumentNullException.ThrowIfNull(control);
            control.SetValue(IsEnabledProperty, value);
        }

        private static void OnIsEnabledChanged(Control control, AvaloniaPropertyChangedEventArgs e)
        {
            if (e.NewValue is true)
            {
                control.AttachedToVisualTree += OnAttached;
                control.DetachedFromVisualTree += OnDetached;
                if (control.IsAttachedToVisualTree())
                {
                    Attach(control);
                }
            }
            else
            {
                control.AttachedToVisualTree -= OnAttached;
                control.DetachedFromVisualTree -= OnDetached;
                Detach(control);
                control.ClearValue(Layoutable.HeightProperty);
            }
        }

        private static void OnAttached(object? sender, VisualTreeAttachmentEventArgs e)
        {
            if (sender is Control control)
            {
                Attach(control);
            }
        }

        private static void OnDetached(object? sender, VisualTreeAttachmentEventArgs e)
        {
            if (sender is Control control)
            {
                Detach(control);
            }
        }

        private static void Attach(Control control)
        {
            Detach(control);
            ScrollViewer? host = control.FindAncestorOfType<ScrollViewer>();
            if (host == null)
            {
                return;
            }

            if (double.IsNaN(control.Height))
            {
                control.Height = control.MinHeight;
            }

            // A layout pass is when the window, or anything on the page, can have changed size.
            EventHandler laidOut = (sender, args) => Resize(control, host);
            host.LayoutUpdated += laidOut;
            control.SetValue(UnsubscribeProperty, () => host.LayoutUpdated -= laidOut);
        }

        private static void Detach(Control control)
        {
            Action? unsubscribe = control.GetValue(UnsubscribeProperty);
            if (unsubscribe != null)
            {
                unsubscribe();
                control.ClearValue(UnsubscribeProperty);
            }
        }

        private static void Resize(Control control, ScrollViewer host)
        {
            if (!control.IsEffectivelyVisible || host.Viewport.Height <= 0 || host.Content is not Layoutable page)
            {
                return;
            }

            // The scroll extent is never smaller than the window, so the page's own height is what shows the free room.
            // The control can have the window's height less everything else on the page.
            double current = double.IsNaN(control.Height) ? control.Bounds.Height : control.Height;
            double rest = page.DesiredSize.Height - current;
            double wanted = Math.Max(control.MinHeight, Math.Floor(host.Viewport.Height - rest));
            if (Math.Abs(wanted - current) >= 1)
            {
                control.Height = wanted;
            }
        }
    }
}
