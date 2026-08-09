namespace Tasklist.Mobile.Models;

public sealed class MobileProject
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = string.Empty;
    public string Color { get; set; } = "#3B82F6";
    public int SortOrder { get; set; }

    public override string ToString()
    {
        return Name;
    }
}
