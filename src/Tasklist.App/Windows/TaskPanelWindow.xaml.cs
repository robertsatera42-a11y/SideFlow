using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Animation;
using Tasklist.App.Models;
using Tasklist.App.Services;

namespace Tasklist.App.Windows;

public partial class TaskPanelWindow : Window
{
    private readonly WindowPlacementService _windowPlacementService;
    private AppSettings _settings = new();
    private bool _isOpen;
    private bool _isDragging;
    private double _dragStartMouseScreenY;
    private double _dragStartTop;

    public TaskPanelWindow(WindowPlacementService windowPlacementService)
    {
        _windowPlacementService = windowPlacementService;
        InitializeComponent();
        PreviewMouseMove += Window_OnPreviewMouseMove;
        PreviewMouseLeftButtonUp += Window_OnPreviewMouseLeftButtonUp;
        LostMouseCapture += Window_OnLostMouseCapture;
    }

    public event EventHandler? CloseRequested;

    public event EventHandler? InstallPluginRequested;

    public event EventHandler<MenuTopChangedEventArgs>? MenuTopChanged;

    public bool IsOpen => _isOpen;

    public void ApplySettings(AppSettings settings)
    {
        _settings = settings;
        var hiddenBounds = _windowPlacementService.GetHiddenPanelBounds(settings);
        var openBounds = _windowPlacementService.GetOpenPanelBounds(settings);
        Width = openBounds.Width;
        Height = openBounds.Height;
        Top = openBounds.Top;
        Left = _isOpen ? openBounds.Left : hiddenBounds.Left;
    }

    public async Task ShowAnimatedAsync()
    {
        if (_isOpen)
        {
            Activate();
            return;
        }

        var hiddenBounds = _windowPlacementService.GetHiddenPanelBounds(_settings);
        var openBounds = _windowPlacementService.GetOpenPanelBounds(_settings);

        Left = hiddenBounds.Left;
        Top = openBounds.Top;
        Width = openBounds.Width;
        Height = openBounds.Height;

        Show();
        Activate();
        _isOpen = true;
        await AnimateLeftAsync(hiddenBounds.Left, openBounds.Left);
    }

    public Task ShowOpenAsync()
    {
        var openBounds = _windowPlacementService.GetOpenPanelBounds(_settings);
        _isOpen = true;
        Left = openBounds.Left;
        Top = openBounds.Top;
        Width = openBounds.Width;
        Height = openBounds.Height;

        Show();
        Activate();
        return Task.CompletedTask;
    }

    public async Task HideAnimatedAsync()
    {
        if (!_isOpen)
        {
            Hide();
            return;
        }

        var openBounds = _windowPlacementService.GetOpenPanelBounds(_settings);
        var hiddenBounds = _windowPlacementService.GetHiddenPanelBounds(_settings);

        _isOpen = false;
        await AnimateLeftAsync(openBounds.Left, hiddenBounds.Left);
        Hide();
    }

    public Task ApplyDockPositionAsync(AppSettings settings)
    {
        _settings = settings;
        var openBounds = _windowPlacementService.GetOpenPanelBounds(_settings);
        Width = openBounds.Width;
        Height = openBounds.Height;
        Top = openBounds.Top;
        Left = _isOpen ? openBounds.Left : _windowPlacementService.GetHiddenPanelBounds(_settings).Left;
        return Task.CompletedTask;
    }

    private async Task AnimateLeftAsync(double from, double to)
    {
        var completion = new TaskCompletionSource<object?>();
        var overshoot = to + (Math.Sign(to - from) * 10);
        var animation = new System.Windows.Media.Animation.DoubleAnimationUsingKeyFrames
        {
        };

        animation.KeyFrames.Add(new System.Windows.Media.Animation.LinearDoubleKeyFrame(from, System.Windows.Media.Animation.KeyTime.FromTimeSpan(TimeSpan.Zero)));
        animation.KeyFrames.Add(new System.Windows.Media.Animation.EasingDoubleKeyFrame(overshoot, System.Windows.Media.Animation.KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(320))));
        animation.KeyFrames.Add(new System.Windows.Media.Animation.EasingDoubleKeyFrame(to, System.Windows.Media.Animation.KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(400))));
        animation.Duration = TimeSpan.FromMilliseconds(400);
        animation.Completed += (_, _) => completion.TrySetResult(null);
        BeginAnimation(LeftProperty, animation);
        await completion.Task;
    }

    private void CloseButton_OnClick(object sender, RoutedEventArgs e)
    {
        CloseRequested?.Invoke(this, EventArgs.Empty);
    }

    private void AddTaskOptionsPopup_OnOpened(object sender, EventArgs e)
    {
        AddTaskOptionsPanel.Opacity = 0;
        AddTaskOptionsPanelTranslateTransform.Y = -4;

        var duration = TimeSpan.FromMilliseconds(150);
        var easing = new QuadraticEase { EasingMode = EasingMode.EaseOut };

        AddTaskOptionsPanel.BeginAnimation(
            OpacityProperty,
            new DoubleAnimation(0, 1, duration) { EasingFunction = easing });

        AddTaskOptionsPanelTranslateTransform.BeginAnimation(
            System.Windows.Media.TranslateTransform.YProperty,
            new DoubleAnimation(-4, 0, duration) { EasingFunction = easing });
    }

    private void InstallPluginButton_OnClick(object sender, RoutedEventArgs e)
    {
        InstallPluginRequested?.Invoke(this, EventArgs.Empty);
    }

    private void DragHandle_OnPreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _isDragging = true;
        _dragStartTop = Top;
        _dragStartMouseScreenY = PointToScreen(e.GetPosition(this)).Y;
        Cursor = System.Windows.Input.Cursors.SizeNS;
        CaptureMouse();
        e.Handled = true;
    }

    private void Window_OnPreviewMouseMove(object sender, WpfMouseEventArgs e)
    {
        if (!_isDragging)
        {
            return;
        }

        var currentMouseScreenY = PointToScreen(e.GetPosition(this)).Y;
        var proposedTop = _dragStartTop + (currentMouseScreenY - _dragStartMouseScreenY);
        var clampedTop = _windowPlacementService.ClampPanelTop(proposedTop);
        var openBounds = _windowPlacementService.GetOpenPanelBounds(_settings);

        Left = openBounds.Left;
        Top = clampedTop;
    }

    private void Window_OnPreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        FinishDrag();
    }

    private void Window_OnLostMouseCapture(object sender, WpfMouseEventArgs e)
    {
        FinishDrag();
    }

    private void FinishDrag()
    {
        if (!_isDragging)
        {
            return;
        }

        _isDragging = false;
        Cursor = null;
        ReleaseMouseCapture();

        var snappedTop = _windowPlacementService.SnapPanelTop(Top);
        var openBounds = _windowPlacementService.GetOpenPanelBounds(_settings);
        Left = openBounds.Left;
        Top = snappedTop;
        MenuTopChanged?.Invoke(this, new MenuTopChangedEventArgs(snappedTop));
    }
}
