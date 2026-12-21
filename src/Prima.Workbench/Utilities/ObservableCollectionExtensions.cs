namespace Prima.Workbench.Utilities
{
    using System;
    using System.Collections.Generic;
    using System.Collections.ObjectModel;
    using System.Threading.Tasks;

    /// <summary>
    /// Helpers for filling lists that a screen shows.
    /// </summary>
    public static class ObservableCollectionExtensions
    {
        /// <summary>
        /// Replaces all items at once.
        /// </summary>
        /// <typeparam name="T">The item type.</typeparam>
        /// <param name="collection">The list to fill.</param>
        /// <param name="items">The new items.</param>
        public static void ReplaceWith<T>(this ObservableCollection<T> collection, IEnumerable<T> items)
        {
            ArgumentNullException.ThrowIfNull(collection);
            ArgumentNullException.ThrowIfNull(items);

            List<T> snapshot = new List<T>(items);
            collection.Clear();
            foreach (T item in snapshot)
            {
                collection.Add(item);
            }
        }

        /// <summary>
        /// Reads all items first and then replaces the old ones, so that two overlapping loads cannot add items twice.
        /// </summary>
        /// <typeparam name="T">The item type.</typeparam>
        /// <param name="collection">The list to fill.</param>
        /// <param name="source">The new items.</param>
        /// <returns>A task that completes when the list is filled.</returns>
        public static async Task ReplaceWithAsync<T>(this ObservableCollection<T> collection, IAsyncEnumerable<T> source)
        {
            ArgumentNullException.ThrowIfNull(source);

            List<T> items = new List<T>();
            await foreach (T item in source)
            {
                items.Add(item);
            }

            collection.ReplaceWith(items);
        }
    }
}
