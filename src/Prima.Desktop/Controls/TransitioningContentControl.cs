using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Styling;
using System;

namespace Prima.Desktop.Controls;

/// <summary>
/// A ContentControl that animates transitions when content changes.
/// </summary>
public class TransitioningContentControl : ContentControl
{
    private Control? _previousContent;
    private bool _isAnimating;

    public static readonly StyledProperty<TimeSpan> TransitionDurationProperty =
        AvaloniaProperty.Register<TransitioningContentControl, TimeSpan>(
            nameof(TransitionDuration),
            TimeSpan.FromMilliseconds(200));

    public static readonly StyledProperty<TransitionType> TransitionProperty =
        AvaloniaProperty.Register<TransitioningContentControl, TransitionType>(
            nameof(Transition),
            TransitionType.Fade);

    public TimeSpan TransitionDuration
    {
        get => GetValue(TransitionDurationProperty);
        set => SetValue(TransitionDurationProperty, value);
    }

    public TransitionType Transition
    {
        get => GetValue(TransitionProperty);
        set => SetValue(TransitionProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == ContentProperty && !_isAnimating)
        {
            var oldContent = change.OldValue as Control;
            var newContent = change.NewValue as Control;

            if (oldContent != null && newContent != null)
            {
                AnimateTransition(oldContent, newContent);
            }
            else if (newContent != null)
            {
                // First content, just fade in
                AnimateIn(newContent);
            }
        }
    }

    private async void AnimateTransition(Control oldContent, Control newContent)
    {
        _isAnimating = true;
        _previousContent = oldContent;

        try
        {
            // Set initial state for new content
            newContent.Opacity = 0;

            if (Transition == TransitionType.SlideLeft)
            {
                newContent.RenderTransform = new Avalonia.Media.TranslateTransform(50, 0);
            }
            else if (Transition == TransitionType.SlideRight)
            {
                newContent.RenderTransform = new Avalonia.Media.TranslateTransform(-50, 0);
            }

            // Create fade in animation for new content
            var fadeInAnimation = new Animation
            {
                Duration = TransitionDuration,
                Easing = new CubicEaseOut(),
                Children =
                {
                    new KeyFrame
                    {
                        Cue = new Cue(0),
                        Setters = { new Setter(OpacityProperty, 0.0) }
                    },
                    new KeyFrame
                    {
                        Cue = new Cue(1),
                        Setters = { new Setter(OpacityProperty, 1.0) }
                    }
                }
            };

            await fadeInAnimation.RunAsync(newContent);

            // Reset transform
            newContent.RenderTransform = null;
        }
        finally
        {
            _isAnimating = false;
            _previousContent = null;
        }
    }

    private async void AnimateIn(Control content)
    {
        _isAnimating = true;

        try
        {
            content.Opacity = 0;

            var fadeInAnimation = new Animation
            {
                Duration = TransitionDuration,
                Easing = new CubicEaseOut(),
                Children =
                {
                    new KeyFrame
                    {
                        Cue = new Cue(0),
                        Setters = { new Setter(OpacityProperty, 0.0) }
                    },
                    new KeyFrame
                    {
                        Cue = new Cue(1),
                        Setters = { new Setter(OpacityProperty, 1.0) }
                    }
                }
            };

            await fadeInAnimation.RunAsync(content);
        }
        finally
        {
            _isAnimating = false;
        }
    }
}

public enum TransitionType
{
    None,
    Fade,
    SlideLeft,
    SlideRight
}
