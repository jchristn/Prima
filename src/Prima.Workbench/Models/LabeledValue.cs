namespace Prima.Workbench.Models
{
    /// <summary>
    /// A label with a value, for lists of facts.
    /// </summary>
    /// <param name="Label">What the value is.</param>
    /// <param name="Value">The value as text.</param>
    public record LabeledValue(string Label, string Value);
}
