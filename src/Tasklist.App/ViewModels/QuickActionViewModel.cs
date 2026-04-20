using Tasklist.App.Infrastructure;
using Tasklist.App.Models;

namespace Tasklist.App.ViewModels;

public sealed class QuickActionViewModel : ObservableObject
{
    public QuickActionViewModel(QuickAction model)
    {
        Model = model;
    }

    public QuickAction Model { get; }

    public string Title => Model.Title;
}
