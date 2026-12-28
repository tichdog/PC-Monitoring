using System;
using System.Collections.Generic;
using System.Globalization;

namespace PCMonitoring.src.SystemServices
{
    public readonly struct PresentMonFrame
    {
        public int ProcessId { get; init; }
        public double TimeSeconds { get; init; }
        public bool Dropped { get; init; }
        public double MsBetweenPresents { get; init; }
        public double MsBetweenDisplayChange { get; init; }
    }

    public readonly struct FrameTimingSample
    {
        public double TimeSeconds { get; init; }
        /// <summary>Time since previous displayed frame (ms); 0 when not available.</summary>
        public double FrameMs { get; init; }
    }

    /// <summary>
    /// Metadata for PresentMon CSV columns (Runtime, Dropped, timing, display-change interval).
    /// </summary>
    public sealed class PresentMonColumns
    {
        public int ProcessIdIndex { get; init; }
        public int DroppedIndex { get; init; }
        public int TimeIndex { get; init; }
        public int MsBetweenPresentsIndex { get; init; }
        public int MsBetweenDisplayChangeIndex { get; init; }
    }

    /// <summary>
    /// Parser and rolling-FPS math for PresentMon's -output_stdout CSV stream.
    /// FPS is computed from real frame timing/display-change intervals (dropped presents are ignored),
    /// not from counting lines per wall-clock timer tick.
    /// </summary>
    public static class PresentMonCsv
    {
        public static List<string> SplitLine(string line)
        {
            var fields = new List<string>(16);
            if (string.IsNullOrEmpty(line)) return fields;
            var current = new System.Text.StringBuilder();
            bool inQuotes = false;
            for (int i = 0; i < line.Length; i++)
            {
                char c = line[i];
                if (inQuotes)
                {
                    if (c == '"')
                    {
                        if (i + 1 < line.Length && line[i + 1] == '"')
                        {
                            current.Append('"');
                            i++;
                        }
                        else
                        {
                            inQuotes = false;
                        }
                    }
                    else
                    {
                        current.Append(c);
                    }
                }
                else if (c == '"')
                {
                    inQuotes = true;
                }
                else if (c == ',')
                {
                    fields.Add(current.ToString());
                    current.Clear();
                }
                else
                {
                    current.Append(c);
                }
            }
            fields.Add(current.ToString());
            return fields;
        }

        public static bool TryParseHeader(string line, out PresentMonColumns? columns)
        {
            columns = null;
            if (string.IsNullOrWhiteSpace(line)) return false;
            if (!line.StartsWith("Application,", StringComparison.OrdinalIgnoreCase)) return false;
            var fields = SplitLine(line);
            int pid = -1, dropped = -1, time = -1, presents = -1, display = -1;
            for (int i = 0; i < fields.Count; i++)
            {
                string name = fields[i].Trim();
                if (name.Equals("ProcessID", StringComparison.OrdinalIgnoreCase)) pid = i;
                else if (name.Equals("Dropped", StringComparison.OrdinalIgnoreCase)) dropped = i;
                else if (name.Equals("TimeInSeconds", StringComparison.OrdinalIgnoreCase)) time = i;
                else if (name.Equals("msBetweenPresents", StringComparison.OrdinalIgnoreCase)) presents = i;
                else if (name.Equals("msBetweenDisplayChange", StringComparison.OrdinalIgnoreCase)) display = i;
            }
            if (pid < 0 || time < 0) return false;
            columns = new PresentMonColumns
            {
                ProcessIdIndex = pid,
                DroppedIndex = dropped,
                TimeIndex = time,
                MsBetweenPresentsIndex = presents,
                MsBetweenDisplayChangeIndex = display
            };
            return true;
        }

        private static bool TryParseDouble(string s, out double value)
        {
            return double.TryParse(s.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value)
                   && double.IsFinite(value);
        }

        public static bool TryParseFrame(string line, PresentMonColumns columns, out PresentMonFrame frame)
        {
            frame = default;
            if (string.IsNullOrWhiteSpace(line)) return false;
            var fields = SplitLine(line);
            int maxIndex = Math.Max(Math.Max(columns.ProcessIdIndex, columns.TimeIndex), 0);
            if (columns.DroppedIndex >= 0) maxIndex = Math.Max(maxIndex, columns.DroppedIndex);
            if (columns.MsBetweenPresentsIndex >= 0) maxIndex = Math.Max(maxIndex, columns.MsBetweenPresentsIndex);
            if (columns.MsBetweenDisplayChangeIndex >= 0) maxIndex = Math.Max(maxIndex, columns.MsBetweenDisplayChangeIndex);
            if (fields.Count <= maxIndex) return false;
            if (!int.TryParse(fields[columns.ProcessIdIndex].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int pid) || pid <= 0)
                return false;
            if (!TryParseDouble(fields[columns.TimeIndex], out double time)) return false;

            bool dropped = false;
            if (columns.DroppedIndex >= 0)
            {
                string d = fields[columns.DroppedIndex].Trim();
                dropped = d == "1" || d.Equals("true", StringComparison.OrdinalIgnoreCase);
            }
            double presents = 0, display = 0;
            if (columns.MsBetweenPresentsIndex >= 0 && !TryParseDouble(fields[columns.MsBetweenPresentsIndex], out presents))
                presents = 0;
            if (columns.MsBetweenDisplayChangeIndex >= 0 && !TryParseDouble(fields[columns.MsBetweenDisplayChangeIndex], out display))
                display = 0;

            frame = new PresentMonFrame
            {
                ProcessId = pid,
                TimeSeconds = time,
                Dropped = dropped,
                MsBetweenPresents = presents,
                MsBetweenDisplayChange = display
            };
            return true;
        }

        /// <summary>
        /// Computes FPS over a trailing window using displayed-frame intervals when available,
        /// otherwise falls back to accepted-frame timestamp spacing.
        /// </summary>
        public static double ComputeRollingFps(IEnumerable<FrameTimingSample> samples, double newestTime, double windowSeconds = 1.25)
        {
            if (samples == null || windowSeconds <= 0) return 0;
            double cutoff = newestTime - windowSeconds;
            int displayedCount = 0;
            double displayedSumMs = 0;
            int acceptedCount = 0;
            double firstTime = double.NaN;
            double lastTime = double.NaN;

            foreach (var sample in samples)
            {
                if (sample.TimeSeconds < cutoff || sample.TimeSeconds > newestTime + 0.5) continue;
                acceptedCount++;
                if (double.IsNaN(firstTime) || sample.TimeSeconds < firstTime) firstTime = sample.TimeSeconds;
                if (double.IsNaN(lastTime) || sample.TimeSeconds > lastTime) lastTime = sample.TimeSeconds;
                if (sample.FrameMs > 0.05 && sample.FrameMs < 1000.0)
                {
                    displayedCount++;
                    displayedSumMs += sample.FrameMs;
                }
            }

            if (displayedCount >= 2 && displayedSumMs > 0)
            {
                double fps = 1000.0 * displayedCount / displayedSumMs;
                // Display-change intervals on the first frame of a window can include a bit of the
                // previous interval; keep result within sane bounds.
                return Math.Clamp(fps, 0.0, 1000.0);
            }

            if (acceptedCount >= 2 && !double.IsNaN(firstTime) && !double.IsNaN(lastTime) && lastTime > firstTime + 0.001)
            {
                return Math.Clamp((acceptedCount - 1) / (lastTime - firstTime), 0.0, 1000.0);
            }

            return 0;
        }
    }
}
