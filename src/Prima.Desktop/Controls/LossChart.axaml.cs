namespace Prima.Desktop.Controls
{
    using System;
    using System.Collections.Generic;
    using Avalonia;
    using Avalonia.Controls;
    using LiveChartsCore;
    using LiveChartsCore.Kernel;
    using LiveChartsCore.SkiaSharpView;
    using LiveChartsCore.SkiaSharpView.Painting;
    using Prima.Workbench.Models;
    using SkiaSharp;

    /// <summary>
    /// A line chart of the loss of a running job.
    /// </summary>
    public partial class LossChart : UserControl
    {
        /// <summary>
        /// Defines the <see cref="Points"/> property.
        /// </summary>
        public static readonly StyledProperty<IReadOnlyCollection<LossPoint>?> PointsProperty =
            AvaloniaProperty.Register<LossChart, IReadOnlyCollection<LossPoint>?>(nameof(Points));

        /// <summary>
        /// Defines the <see cref="LineColor"/> property.
        /// </summary>
        public static readonly StyledProperty<string> LineColorProperty =
            AvaloniaProperty.Register<LossChart, string>(nameof(LineColor), string.Empty);

        /// <summary>
        /// The points to draw. The chart follows changes when the collection is observable.
        /// </summary>
        public IReadOnlyCollection<LossPoint>? Points
        {
            get { return GetValue(PointsProperty); }
            set { SetValue(PointsProperty, value); }
        }

        /// <summary>
        /// The line color as a hex string. Empty (the default) follows the theme's accent.
        /// </summary>
        public string LineColor
        {
            get { return GetValue(LineColorProperty); }
            set { SetValue(LineColorProperty, value); }
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="LossChart"/> class.
        /// </summary>
        public LossChart()
        {
            InitializeComponent();
            ApplyTheme();
            ActualThemeVariantChanged += (sender, args) => ApplyTheme();
            ResourcesChanged += (sender, args) => ApplyTheme();
        }

        private void ApplyTheme()
        {
            SKColor labels = FindColor("TextSecondaryBrush", SKColors.Gray);
            Chart.XAxes = new Axis[] { CreateAxis("Batch", labels) };
            Chart.YAxes = new Axis[] { CreateAxis("Loss", labels) };
            UpdateSeries();
        }

        private SKColor FindColor(string key, SKColor fallback)
        {
            if (this.TryFindResource(key, ActualThemeVariant, out object? value) && value is Avalonia.Media.ISolidColorBrush brush)
            {
                return new SKColor(brush.Color.R, brush.Color.G, brush.Color.B, brush.Color.A);
            }

            return fallback;
        }

        /// <inheritdoc/>
        protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
        {
            ArgumentNullException.ThrowIfNull(change);
            base.OnPropertyChanged(change);
            if (Chart != null && (change.Property == PointsProperty || change.Property == LineColorProperty))
            {
                UpdateSeries();
            }
        }

        private static Axis CreateAxis(string name, SKColor labels)
        {
            return new Axis
            {
                Name = name,
                NamePaint = new SolidColorPaint(labels),
                LabelsPaint = new SolidColorPaint(labels),
                MinLimit = 0
            };
        }

        private void UpdateSeries()
        {
            SKColor color = string.IsNullOrEmpty(LineColor) ? FindColor("AccentTextBrush", SKColor.Parse("#1E90FF")) : SKColor.Parse(LineColor);
            Chart.Series = new ISeries[]
            {
                new LineSeries<LossPoint>
                {
                    Values = Points,
                    Mapping = (point, _) => new Coordinate(point.Batch, point.Loss),
                    Fill = null,
                    Stroke = new SolidColorPaint(color, 2),
                    GeometrySize = 4,
                    GeometryStroke = new SolidColorPaint(color, 2),
                    LineSmoothness = 0.3
                }
            };
        }
    }
}
