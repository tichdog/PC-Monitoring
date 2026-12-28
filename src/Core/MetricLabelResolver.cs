using PCMonitoring.src.SystemServices.InfoService;

namespace PCMonitoring.src.Core
{
    public static class MetricLabelResolver
    {
        /// <summary>


        /// </summary>
        public static string ResolveLabel(MonitorItemConfig config)
        {
            if (config == null) return "";


            if (!string.IsNullOrEmpty(config.UserLabel))
                return config.UserLabel;



            // [Optimization] Use cached key if available
            string dynKey = !string.IsNullOrEmpty(config.CachedPropLabelKey)
                ? config.CachedPropLabelKey
                : "PROP.Label." + config.Key;

            string dynVal = InfoService.Instance.GetValue(dynKey);



            if (!string.IsNullOrEmpty(dynVal))
                return dynVal;



            if (!string.IsNullOrEmpty(config.DynamicLabel))
                return config.DynamicLabel;


            return "";
        }

        /// <summary>


        /// </summary>
        public static string ResolveShortLabel(MonitorItemConfig config)
        {
            if (config == null) return "";


            if (!string.IsNullOrEmpty(config.TaskbarLabel))
                return config.TaskbarLabel;


            string dynKey = !string.IsNullOrEmpty(config.CachedPropShortLabelKey)
                ? config.CachedPropShortLabelKey
                : "PROP.ShortLabel." + config.Key;

            string dynVal = InfoService.Instance.GetValue(dynKey);
            if (!string.IsNullOrEmpty(dynVal))
                return dynVal;


            if (!string.IsNullOrEmpty(config.DynamicTaskbarLabel))
                return config.DynamicTaskbarLabel;

            return "";
        }
    }
}