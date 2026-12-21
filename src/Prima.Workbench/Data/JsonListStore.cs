namespace Prima.Workbench.Data
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;

    /// <summary>
    /// A list kept in a JSON file. The desktop app and the terminal app can be open at the same time on the same file, so
    /// the list is read again whenever the file has changed, and files are replaced in one step.
    /// </summary>
    /// <typeparam name="T">The type of the items.</typeparam>
    public class JsonListStore<T>
    {
        private readonly string _FilePath;
        private FileStamp? _LastSeen;

        /// <summary>
        /// Initializes a new instance of the <see cref="JsonListStore{T}"/> class.
        /// </summary>
        /// <param name="filePath">The JSON file. It does not have to exist.</param>
        public JsonListStore(string filePath)
        {
            ArgumentException.ThrowIfNullOrEmpty(filePath);
            _FilePath = filePath;
        }

        /// <summary>
        /// Returns the current list, or the items in the file when it changed since the last load or save.
        /// </summary>
        /// <param name="current">The list in memory.</param>
        /// <param name="token">A token to cancel the read.</param>
        /// <returns>The list to use from now on.</returns>
        public async Task<List<T>> LoadAsync(List<T> current, CancellationToken token = default)
        {
            ArgumentNullException.ThrowIfNull(current);

            FileStamp? stamp = FileStamp.Read(_FilePath);
            if (stamp == null || stamp.Equals(_LastSeen))
            {
                return current;
            }

            string json = await File.ReadAllTextAsync(_FilePath, token).ConfigureAwait(false);
            List<T> loaded = JsonSerializer.Deserialize<List<T>>(json) ?? new List<T>();
            _LastSeen = stamp;
            return loaded;
        }

        /// <summary>
        /// Writes the list to the file.
        /// </summary>
        /// <param name="items">The items to write.</param>
        /// <param name="token">A token to cancel the write.</param>
        /// <returns>A task that completes when the file has been replaced.</returns>
        public async Task SaveAsync(List<T> items, CancellationToken token = default)
        {
            ArgumentNullException.ThrowIfNull(items);

            string json = JsonSerializer.Serialize(items, new JsonSerializerOptions { WriteIndented = true });
            await AtomicFile.WriteAllTextAsync(_FilePath, json, token).ConfigureAwait(false);
            _LastSeen = FileStamp.Read(_FilePath);
        }
    }
}
