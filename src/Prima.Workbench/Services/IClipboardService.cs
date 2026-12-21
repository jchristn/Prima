namespace Prima.Workbench.Services
{
    using System.Threading;
    using System.Threading.Tasks;

    /// <summary>
    /// Copies text to the clipboard.
    /// </summary>
    public interface IClipboardService
    {
        /// <summary>
        /// Copies text to the clipboard.
        /// </summary>
        /// <param name="text">The text.</param>
        /// <param name="token">A token to cancel the request.</param>
        /// <returns>False when no clipboard is available.</returns>
        Task<bool> TrySetTextAsync(string text, CancellationToken token = default);
    }
}
