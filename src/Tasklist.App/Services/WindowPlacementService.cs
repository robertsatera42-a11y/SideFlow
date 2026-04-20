using System.Windows;
using System.Windows.Forms;
using Tasklist.App.Models;

namespace Tasklist.App.Services;

public sealed class WindowPlacementService
{
    private const double PanelWidth = 320;
    private const double PanelHeight = 450;
    private const double TabHeight = 60;

    public Rect GetPrimaryWorkArea()
    {
        var workingArea = Screen.PrimaryScreen?.WorkingArea ?? Screen.GetWorkingArea(new System.Drawing.Point(0, 0));
        return new Rect(workingArea.Left, workingArea.Top, workingArea.Width, workingArea.Height);
    }

    public Rect GetEdgeBarBounds(AppSettings settings)
    {
        var workArea = GetPrimaryWorkArea();
        var left = workArea.Left;
        var top = GetDockTop(settings);

        return new Rect(left, top, settings.BarWidth, TabHeight);
    }

    public Rect GetOpenPanelBounds(AppSettings settings)
    {
        var workArea = GetPrimaryWorkArea();
        var left = workArea.Left;
        var top = GetDockTop(settings);

        return new Rect(left, top, PanelWidth, PanelHeight);
    }

    public Rect GetHiddenPanelBounds(AppSettings settings)
    {
        var openBounds = GetOpenPanelBounds(settings);
        return new Rect(openBounds.Left - openBounds.Width, openBounds.Top, openBounds.Width, openBounds.Height);
    }

    public double ClampPanelTop(double top)
    {
        var workArea = GetPrimaryWorkArea();
        var maxTop = Math.Max(workArea.Top, workArea.Bottom - PanelHeight);
        return Math.Clamp(top, workArea.Top, maxTop);
    }

    public double SnapPanelTop(double top)
    {
        return Math.Round(ClampPanelTop(top));
    }

    private double GetDockTop(AppSettings settings)
    {
        var workArea = GetPrimaryWorkArea();
        var centeredTop = workArea.Top + ((workArea.Height - PanelHeight) / 2);
        return SnapPanelTop(settings.MenuTop ?? centeredTop);
    }
}
