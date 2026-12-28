using System;
using System.Globalization;
using System.Text.Json;

namespace PCMonitoring.src.Plugins.Native
{
    /// <summary>

    /// </summary>
    public static class NewYearNative
    {
        public static string GetCountdownJson(DateTime today)
        {
            today = today.Date;
            var newYear = new DateTime(today.Year, 1, 1);
            if (newYear < today) newYear = newYear.AddYears(1);

            return JsonSerializer.Serialize(new
            {
                name = "Новый год",
                date = newYear.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                rest = (newYear - today).Days
            });
        }
    }
}
