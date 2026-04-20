using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Animation;
using Tasklist.App.Models;
using Tasklist.App.Services;

namespace Tasklist.App.Windows;

public partial class EdgeBarWindow : Window
{
    private readonly WindowPlacementService _windowPlacementService;
    private double _baseWidth = 35;
    private OpenMode _openMode = OpenMode.Click;
    private AppSettings _settings = new();
    private bool _isDragging;
    private bool _hasDragged;
    private double _dragStartMouseScreenY;
    private double _dragStartTop;

    public EdgeBarWindow(WindowPlacementService windowPlacementService)
    {
        _windowPlacementService = windowPlacementService;
        InitializeComponent();
        MouseEnter += OnMouseEnter;
        MouseLeave += OnMouseLeave;
        PreviewMouseLeftButtonDown += OnPreviewMouseLeftButtonDown;
        PreviewMouseMove += OnPreviewMouseMove;
        PreviewMouseLeftButtonUp += OnPreviewMouseLeftButtonUp;
        LostMouseCapture += OnLostMouseCapture;
    }

    public event EventHandler? ToggleRequested;

    public event EventHandler? HoverRequested;

    public event EventHandler<MenuTopChangedEventArgs>? MenuTopChanged;

    public void ApplySettings(AppSettings settings)
    {
        _settings = settings;
        _openMode = settings.OpenMode;
        _baseWidth = settings.BarWidth;
        Width = _baseWidth;
        Height = 60;
        RootBorder.CornerRadius = new CornerRadius(0, 12, 12, 0);
        TabRotateTransform.Angle = 90;
    }

    private void OnMouseEnter(object sender, WpfMouseEventArgs e)
    {
        AnimateWidth(_baseWidth + 10);

        if (_openMode == OpenMode.Hover)
        {
            HoverRequested?.Invoke(this, EventArgs.Empty);
        }
    }

    private void OnMouseLeave(object sender, WpfMouseEventArgs e)
    {
        AnimateWidth(_baseWidth);
    }

    private void AnimateWidth(double targetWidth)
    {
        var animation = new DoubleAnimation
        {
            To = targetWidth,
            Duration = TimeSpan.FromMilliseconds(140)
        };

        BeginAnimation(WidthProperty, animation);
    }

    private void OnPreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _isDragging = true;
        _hasDragged = false;
        _dragStartTop = Top;
        _dragStartMouseScreenY = PointToScreen(e.GetPosition(this)).Y;
        Cursor = System.Windows.Input.Cursors.SizeNS;
        CaptureMouse();
        e.Handled = true;
    }

    private void OnPreviewMouseMove(object sender, WpfMouseEventArgs e)
    {
        if (!_isDragging)
        {
            return;
        }

        var currentMouseScreenY = PointToScreen(e.GetPosition(this)).Y;
        var offsetY = currentMouseScreenY - _dragStartMouseScreenY;
        if (Math.Abs(offsetY) >= 4)
        {
            _hasDragged = true;
        }

        var proposedTop = _dragStartTop + offsetY;
        var clampedTop = _windowPlacementService.ClampPanelTop(proposedTop);
        var edgeBounds = _windowPlacementService.GetEdgeBarBounds(_settings);

        Left = edgeBounds.Left;
        Top = clampedTop;
    }

    private void OnPreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        FinishInteraction();
        e.Handled = true;
    }

    private void OnLostMouseCapture(object sender, WpfMouseEventArgs e)
    {
        FinishInteraction();
    }

    private void FinishInteraction()
    {
        if (!_isDragging)
        {
            return;
        }

        _isDragging = false;
        Cursor = null;
        ReleaseMouseCapture();

        if (_hasDragged)
        {
            var snappedTop = _windowPlacementService.SnapPanelTop(Top);
            var edgeBounds = _windowPlacementService.GetEdgeBarBounds(_settings);
            Left = edgeBounds.Left;
            Top = snappedTop;
            MenuTopChanged?.Invoke(this, new MenuTopChangedEventArgs(snappedTop));
            return;
        }

        ToggleRequested?.Invoke(this, EventArgs.Empty);
    }
}
