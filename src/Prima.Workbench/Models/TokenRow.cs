namespace Prima.Workbench.Models
{
    /// <summary>
    /// One token of an inspected text.
    /// </summary>
    /// <param name="Index">The position, from 0.</param>
    /// <param name="Id">The token's number in the vocabulary.</param>
    /// <param name="Text">The text the token stands for, with line breaks and tabs written as escapes.</param>
    public record TokenRow(int Index, long Id, string Text);
}
