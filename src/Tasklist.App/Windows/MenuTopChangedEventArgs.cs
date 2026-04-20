namespace Tasklist.App.Windows;

public sealed class MenuTopChangedEventArgs : EventArgs
{
    public MenuTopChangedEventArgs(double top)
    {
        Top = top;
    }

    public double Top { get; }
}
