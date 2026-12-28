using System.Collections.Generic;

namespace PCMonitoring
{
    public class GroupLayoutInfo
    {
        public string GroupName { get; set; }
        public string Label { get; set; } = "";
        public bool HideTitle { get; set; } = false;
        public List<MetricItem> Items { get; set; }

        public GroupLayoutInfo(string name, List<MetricItem> items)
        {
            GroupName = name;
            Items = items;
        }
    }
}
