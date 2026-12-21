namespace Prima.Workbench.Models;

/// <summary>
/// Represents a recently accessed file or folder for quick access lists.
/// </summary>
public class RecentItem
{
    /// <summary>
    /// Gets or sets the full path to the file or folder.
    /// </summary>
    public string Path { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the display name for the item.
    /// </summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the Unix timestamp (seconds since epoch) when the item was last accessed.
    /// </summary>
    public long AccessedAt { get; set; }
}
