using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using PCMonitoring.src.Core;

namespace PCMonitoring.src.SystemServices
{
    /// <summary>

    /// </summary>
    public static class SystemOptimizer
    {
        #region Native Methods
        [DllImport("psapi.dll")]
        private static extern int EmptyWorkingSet(IntPtr hwProc);
        #endregion

        /// <summary>

        /// </summary>
        public static void CleanMemory(Action<int>? onProgress = null)
        {

            onProgress?.Invoke(0);
            GC.Collect(2, GCCollectionMode.Forced, true, true);
            onProgress?.Invoke(5);


            try
            {
                var procs = Process.GetProcesses();
                int total = procs.Length;
                int current = 0;

                if (total == 0) { onProgress?.Invoke(100); return; }

                foreach (var proc in procs)
                {
                    try
                    {
                        using (proc)
                        {
                            if (!proc.HasExited) EmptyWorkingSet(proc.Handle);
                        }
                    }
                    catch
                    {

                    }
                    finally
                    {
                        current++;
                        int p = 5 + (int)((double)current / total * 95);
                        onProgress?.Invoke(Math.Min(p, 100));
                    }
                }
            }
            catch { }
            onProgress?.Invoke(100);
        }

        /// <summary>

        /// </summary>
        public static void TrimWorkingSet()
        {
            try
            {
                using var proc = Process.GetCurrentProcess();
                EmptyWorkingSet(proc.Handle);
            }
            catch { }
        }

        /// <summary>

        /// </summary>

        public static void RunMaintenanceTasks(long secondsCounter)
        {

            if (secondsCounter % 60 == 5)
            {
                TrafficLogger.Save();
            }


            if (secondsCounter % 180 == 30)
            {
                GC.Collect(2, GCCollectionMode.Optimized);
            }


            if (secondsCounter % 300 == 45)
            {
                try
                {
                    using var proc = Process.GetCurrentProcess();

                    if (proc.WorkingSet64 > 30 * 1024 * 1024)
                    {
                        EmptyWorkingSet(proc.Handle);
                    }
                }
                catch { }
            }
        }
    }
}
