using Tasklist.App.Infrastructure;
using Tasklist.App.Models;

namespace Tasklist.App.ViewModels;

public sealed class ProjectOptionViewModel : ObservableObject
{
    public ProjectOptionViewModel(Project project)
    {
        Id = project.Id;
        Name = project.Name;
        Color = project.Color;
        SortOrder = project.SortOrder;
    }

    public Guid Id { get; }

    public string Name { get; }

    public string Color { get; }

    public int SortOrder { get; }
}
