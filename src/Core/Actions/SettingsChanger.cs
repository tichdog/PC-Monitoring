using System.Linq;
using PCMonitoring.src.Core;
using System.Reflection;
using System.Collections.Generic;
namespace PCMonitoring.src.Core.Actions
{
    /// <summary>



    /// </summary>
    public static class SettingsChanger
    {
        /// <summary>


        /// </summary>
        public static void Merge(Settings live, Settings draft)
        {
            if (live == null || draft == null) return;



            var runtimeProps = new HashSet<string>
            {


                "LastAutoNetwork", "LastAutoDisk",
                "ScreenDevice", "MaxLimitTipShown",


                "TotalUpload", "TotalDownload",
                "SessionUploadBytes", "SessionDownloadBytes",


                "LastAutoSaveTime", "LastAlertTime",
                "CustomMonitor"
            };

            var props = typeof(Settings).GetProperties(BindingFlags.Public | BindingFlags.Instance);
            foreach (var p in props)
            {
                if (!p.CanWrite || !p.CanRead) continue;


                if (runtimeProps.Contains(p.Name)) continue;


                if (p.Name == "MonitorItems")
                {
                    UpdateMonitorList(live, draft.MonitorItems, draft.HorizontalFollowsTaskbar);
                    continue;
                }
                if (p.Name == "PluginInstances")
                {

                    var json = System.Text.Json.JsonSerializer.Serialize(draft.PluginInstances);
                    live.PluginInstances = System.Text.Json.JsonSerializer.Deserialize<List<PluginInstanceConfig>>(json) ?? new List<PluginInstanceConfig>();
                    continue;
                }
                if (p.Name == "Thresholds")
                {

                    var json = System.Text.Json.JsonSerializer.Serialize(draft.Thresholds);
                    live.Thresholds = System.Text.Json.JsonSerializer.Deserialize<ThresholdsSet>(json) ?? new ThresholdsSet();
                    continue;
                }

                 if (p.Name == "GroupAliases")
                {
                     live.GroupAliases = new Dictionary<string, string>(draft.GroupAliases);
                     continue;
                }



                var val = p.GetValue(draft);
                p.SetValue(live, val);
            }
        }

        /// <summary>


        /// </summary>
        public static void UpdateMonitorList(Settings target, List<MonitorItemConfig> workingList, bool horizontalFollowsTaskbar)
        {
            if (target == null || workingList == null) return;

            target.HorizontalFollowsTaskbar = horizontalFollowsTaskbar;



            var json = System.Text.Json.JsonSerializer.Serialize(workingList);
            var safeWorkingList = System.Text.Json.JsonSerializer.Deserialize<List<MonitorItemConfig>>(json)
                                  ?? new List<MonitorItemConfig>();



            var liveMap = target.MonitorItems.ToDictionary(x => x.Key);
            foreach (var item in safeWorkingList)
            {
                if (liveMap.TryGetValue(item.Key, out var liveItem))
                {
                    item.DynamicLabel = liveItem.DynamicLabel;
                    item.DynamicTaskbarLabel = liveItem.DynamicTaskbarLabel;
                }
            }


            var activeKeys = new HashSet<string>(target.MonitorItems.Select(x => x.Key));


            var mergedList = safeWorkingList.Where(x => activeKeys.Contains(x.Key)).ToList();


            var workingKeys = new HashSet<string>(safeWorkingList.Select(x => x.Key));
            var newItems = target.MonitorItems.Where(x => !workingKeys.Contains(x.Key)).ToList();

            if (newItems.Count > 0)
            {
                mergedList.AddRange(newItems);
            }

            target.MonitorItems = mergedList;
        }

        /// <summary>


        /// </summary>
        public static void RebaseDraftMonitorItems(Settings live, Settings draft)
        {
            if (live?.MonitorItems == null || draft == null) return;



            var json = System.Text.Json.JsonSerializer.Serialize(live.MonitorItems);
            var newItems = System.Text.Json.JsonSerializer.Deserialize<List<MonitorItemConfig>>(json)
                           ?? new List<MonitorItemConfig>();



            var liveMap = live.MonitorItems.ToDictionary(x => x.Key);

            foreach (var item in newItems)
            {
                if (liveMap.TryGetValue(item.Key, out var liveItem))
                {
                    item.DynamicLabel = liveItem.DynamicLabel;
                    item.DynamicTaskbarLabel = liveItem.DynamicTaskbarLabel;
                }
            }

            draft.MonitorItems = newItems;
        }

        /// <summary>

        /// </summary>
        public static void AddPlugin(Settings target, PluginInstanceConfig plugin)
        {
            if (target == null || plugin == null) return;
            target.PluginInstances.Add(plugin);
        }

        /// <summary>

        /// </summary>
        public static void RemovePlugin(Settings target, PluginInstanceConfig plugin)
        {
            if (target == null || plugin == null) return;
            target.PluginInstances.Remove(plugin);
        }
    }
}
