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
            AvaloniaProperty.Register<LossChart, string>(nameof(LineColor), "#1E90FF");

        /// <summary>
        /// The points to draw. The chart follows changes when the collection is observable.
        /// </summary>
        public IReadOnlyCollection<LossPoint>? Points
        {
            get { return GetValue(PointsProperty); }
            set { SetValue(PointsProperty, value); }
        }

        /// <summary>
        /// The line color as a hex string. Default is "#1E90FF".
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
            Chart.XAxes = new Axis[] { CreateAxis("Batch") };
            Chart.YAxes = new Axis[] { CreateAxis("Loss") };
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

        private static Axis CreateAxis(string name)
        {
            return new Axis
            {
                Name = name,
                NamePaint = new SolidColorPaint(SKColors.Gray),
                LabelsPaint = new SolidColorPaint(SKColors.Gray),
                MinLimit = 0
            };
        }

        private void UpdateSeries()
        {
            SKColor color = SKColor.Parse(LineColor);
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
