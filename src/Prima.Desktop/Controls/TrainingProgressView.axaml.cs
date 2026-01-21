using Avalonia;
using Avalonia.Controls;
using LiveChartsCore;
using LiveChartsCore.SkiaSharpView;
using System.Windows.Input;

namespace Prima.Desktop.Controls;

public partial class TrainingProgressView : UserControl
{
    public static readonly StyledProperty<int> CurrentEpochProperty =
        AvaloniaProperty.Register<TrainingProgressView, int>(nameof(CurrentEpoch));

    public static readonly StyledProperty<int> TotalEpochsProperty =
        AvaloniaProperty.Register<TrainingProgressView, int>(nameof(TotalEpochs));

    public static readonly StyledProperty<int> CurrentBatchProperty =
        AvaloniaProperty.Register<TrainingProgressView, int>(nameof(CurrentBatch));

    public static readonly StyledProperty<int> TotalBatchesProperty =
        AvaloniaProperty.Register<TrainingProgressView, int>(nameof(TotalBatches));

    public static readonly StyledProperty<double> EpochProgressProperty =
        AvaloniaProperty.Register<TrainingProgressView, double>(nameof(EpochProgress));

    public static readonly StyledProperty<double> BatchProgressProperty =
        AvaloniaProperty.Register<TrainingProgressView, double>(nameof(BatchProgress));

    public static readonly StyledProperty<float> CurrentLossProperty =
        AvaloniaProperty.Register<TrainingProgressView, float>(nameof(CurrentLoss));

    public static readonly StyledProperty<float> AverageLossProperty =
        AvaloniaProperty.Register<TrainingProgressView, float>(nameof(AverageLoss));

    public static readonly StyledProperty<float> TokensPerSecondProperty =
        AvaloniaProperty.Register<TrainingProgressView, float>(nameof(TokensPerSecond));

    public static readonly StyledProperty<string?> ElapsedTimeProperty =
        AvaloniaProperty.Register<TrainingProgressView, string?>(nameof(ElapsedTime), "00:00:00");

    public static readonly StyledProperty<string?> EstimatedRemainingProperty =
        AvaloniaProperty.Register<TrainingProgressView, string?>(nameof(EstimatedRemaining), "--:--:--");

    public static readonly StyledProperty<bool> IsPausedProperty =
        AvaloniaProperty.Register<TrainingProgressView, bool>(nameof(IsPaused));

    public static readonly StyledProperty<ISeries[]?> LossChartSeriesProperty =
        AvaloniaProperty.Register<TrainingProgressView, ISeries[]?>(nameof(LossChartSeries));

    public static readonly StyledProperty<Axis[]?> LossChartXAxesProperty =
        AvaloniaProperty.Register<TrainingProgressView, Axis[]?>(nameof(LossChartXAxes));

    public static readonly StyledProperty<Axis[]?> LossChartYAxesProperty =
        AvaloniaProperty.Register<TrainingProgressView, Axis[]?>(nameof(LossChartYAxes));

    public static readonly StyledProperty<ICommand?> PauseCommandProperty =
        AvaloniaProperty.Register<TrainingProgressView, ICommand?>(nameof(PauseCommand));

    public static readonly StyledProperty<ICommand?> ResumeCommandProperty =
        AvaloniaProperty.Register<TrainingProgressView, ICommand?>(nameof(ResumeCommand));

    public static readonly StyledProperty<ICommand?> StopCommandProperty =
        AvaloniaProperty.Register<TrainingProgressView, ICommand?>(nameof(StopCommand));

    public int CurrentEpoch
    {
        get => GetValue(CurrentEpochProperty);
        set => SetValue(CurrentEpochProperty, value);
    }

    public int TotalEpochs
    {
        get => GetValue(TotalEpochsProperty);
        set => SetValue(TotalEpochsProperty, value);
    }

    public int CurrentBatch
    {
        get => GetValue(CurrentBatchProperty);
        set => SetValue(CurrentBatchProperty, value);
    }

    public int TotalBatches
    {
        get => GetValue(TotalBatchesProperty);
        set => SetValue(TotalBatchesProperty, value);
    }

    public double EpochProgress
    {
        get => GetValue(EpochProgressProperty);
        set => SetValue(EpochProgressProperty, value);
    }

    public double BatchProgress
    {
        get => GetValue(BatchProgressProperty);
        set => SetValue(BatchProgressProperty, value);
    }

    public float CurrentLoss
    {
        get => GetValue(CurrentLossProperty);
        set => SetValue(CurrentLossProperty, value);
    }

    public float AverageLoss
    {
        get => GetValue(AverageLossProperty);
        set => SetValue(AverageLossProperty, value);
    }

    public float TokensPerSecond
    {
        get => GetValue(TokensPerSecondProperty);
        set => SetValue(TokensPerSecondProperty, value);
    }

    public string? ElapsedTime
    {
        get => GetValue(ElapsedTimeProperty);
        set => SetValue(ElapsedTimeProperty, value);
    }

    public string? EstimatedRemaining
    {
        get => GetValue(EstimatedRemainingProperty);
        set => SetValue(EstimatedRemainingProperty, value);
    }

    public bool IsPaused
    {
        get => GetValue(IsPausedProperty);
        set => SetValue(IsPausedProperty, value);
    }

    public ISeries[]? LossChartSeries
    {
        get => GetValue(LossChartSeriesProperty);
        set => SetValue(LossChartSeriesProperty, value);
    }

    public Axis[]? LossChartXAxes
    {
        get => GetValue(LossChartXAxesProperty);
        set => SetValue(LossChartXAxesProperty, value);
    }

    public Axis[]? LossChartYAxes
    {
        get => GetValue(LossChartYAxesProperty);
        set => SetValue(LossChartYAxesProperty, value);
    }

    public ICommand? PauseCommand
    {
        get => GetValue(PauseCommandProperty);
        set => SetValue(PauseCommandProperty, value);
    }

    public ICommand? ResumeCommand
    {
        get => GetValue(ResumeCommandProperty);
        set => SetValue(ResumeCommandProperty, value);
    }

    public ICommand? StopCommand
    {
        get => GetValue(StopCommandProperty);
        set => SetValue(StopCommandProperty, value);
    }

    public TrainingProgressView()
    {
        InitializeComponent();
    }
}
