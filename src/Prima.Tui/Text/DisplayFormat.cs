namespace Prima.Tui.Text
{
    using System;

    /// <summary>
    /// Turns sizes and times into short text.
    /// </summary>
    public static class DisplayFormat
    {
        /// <summary>
        /// A size such as "1.5 MB".
        /// </summary>
        /// <param name="text">Supplies the number format.</param>
        /// <param name="bytes">The size.</param>
        /// <returns>The text.</returns>
        public static string Bytes(Localizer text, long bytes)
        {
            ArgumentNullException.ThrowIfNull(text);
            string[] units = new string[] { "B", "KB", "MB", "GB", "TB" };
            double value = Math.Max(0, bytes);
            int unit = 0;
            while (value >= 1024 && unit < units.Length - 1)
            {
                value /= 1024;
                unit++;
            }

            return value.ToString(unit == 0 ? "0" : "0.#", text.Culture) + " " + units[unit];
        }

        /// <summary>
        /// A time such as "5 min ago", or the date when it is more than a week ago.
        /// </summary>
        /// <param name="text">The text catalog.</param>
        /// <param name="time">The time.</param>
        /// <returns>The text.</returns>
        public static string Ago(Localizer text, DateTime time)
        {
            ArgumentNullException.ThrowIfNull(text);
            DateTime utc = time.Kind == DateTimeKind.Local ? time.ToUniversalTime() : time;
            TimeSpan age = DateTime.UtcNow - utc;
            if (age < TimeSpan.FromMinutes(1))
            {
                return text["time.now"];
            }

            if (age < TimeSpan.FromHours(1))
            {
                return text.Format("time.minutes", (int)age.TotalMinutes);
            }

            if (age < TimeSpan.FromDays(1))
            {
                return text.Format("time.hours", (int)age.TotalHours);
            }

            return age < TimeSpan.FromDays(7) ? text.Format("time.days", (int)age.TotalDays) : utc.ToLocalTime().ToString("d", text.Culture);
        }
    }
}
