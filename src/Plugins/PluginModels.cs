using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace PCMonitoring.src.Plugins
{
    // ==========================================

    // ==========================================
    public class PluginTemplate
    {
        [JsonPropertyName("id")]
        public string Id { get; set; } = "";

        [JsonPropertyName("meta")]
        public PluginMeta Meta { get; set; } = new();

        [JsonPropertyName("inputs")]
        public List<PluginInput> Inputs { get; set; } = new();

        [JsonPropertyName("execution")]
        public PluginExecution Execution { get; set; } = new();

        [JsonPropertyName("outputs")]
        public List<PluginOutput> Outputs { get; set; } = new();

        [JsonPropertyName("display")]
        public PluginDisplay Display { get; set; } = new();
    }

    public class PluginDisplay
    {

        [JsonPropertyName("label")]
        public string Label { get; set; } = "";


        [JsonPropertyName("short_label")]
        public string ShortLabel { get; set; } = "";
    }

    public class PluginMeta
    {
        [JsonPropertyName("name")]
        public string Name { get; set; } = "";

        [JsonPropertyName("version")]
        public string Version { get; set; } = "1.0.0";

        [JsonPropertyName("author")]
        public string Author { get; set; } = "";

        [JsonPropertyName("description")]
        public string Description { get; set; } = "";

        [JsonPropertyName("url")]
        public string Url { get; set; } = "";
    }

    public class PluginInput
    {
        [JsonPropertyName("key")]
        public string Key { get; set; } = "";

        [JsonPropertyName("label")]
        public string Label { get; set; } = "";

        [JsonPropertyName("type")]
        public string Type { get; set; } = "text"; // text, password, select...

        [JsonPropertyName("default")]
        public string DefaultValue { get; set; } = "";

        [JsonPropertyName("placeholder")]
        public string Placeholder { get; set; } = "";

        [JsonPropertyName("options")]
        public List<PluginInputOption>? Options { get; set; }

        // Scope: "global" (default) or "target"


        [JsonPropertyName("scope")]
        public string Scope { get; set; } = "global";
    }

    public class PluginExecution
    {
        [JsonPropertyName("type")]
        public string Type { get; set; } = "api_json"; // api_json, api_text, chain

        [JsonPropertyName("method")]
        public string Method { get; set; } = "GET"; // GET, POST

        [JsonPropertyName("interval")]
        public int Interval { get; set; } = 60;

        [JsonPropertyName("min_interval")]
        public int MinInterval { get; set; } = 0;

        [JsonPropertyName("url")]
        public string Url { get; set; } = "";

        [JsonPropertyName("body")]
        public string Body { get; set; } = "";

        [JsonPropertyName("headers")]
        public Dictionary<string, string>? Headers { get; set; }

        [JsonPropertyName("extract")]
        public Dictionary<string, string> Extract { get; set; } = new();

        [JsonPropertyName("process")]
        public List<PluginTransform>? Process { get; set; }

        [JsonPropertyName("steps")]
        public List<PluginExecutionStep>? Steps { get; set; }
    }

    public class PluginExecutionStep
    {
        [JsonPropertyName("id")]
        public string Id { get; set; } = "";

        [JsonPropertyName("url")]
        public string Url { get; set; } = "";

        [JsonPropertyName("method")]
        public string Method { get; set; } = "GET";

        [JsonPropertyName("body")]
        public string Body { get; set; } = "";

        [JsonPropertyName("headers")]
        public Dictionary<string, string>? Headers { get; set; }

        [JsonPropertyName("response_encoding")]
        public string ResponseEncoding { get; set; } = "utf-8"; // utf-8, gbk

        [JsonPropertyName("response_format")]
        public string ResponseFormat { get; set; } = "json"; // json, jsonp, text

        [JsonPropertyName("extract")]
        public Dictionary<string, string> Extract { get; set; } = new(); // Variables to extract

        [JsonPropertyName("process")]
        public List<PluginTransform>? Process { get; set; }

        [JsonPropertyName("cache_minutes")]
        public int CacheMinutes { get; set; } = 0; // 0=No Cache, -1=Forever

        [JsonPropertyName("skip_if_set")]
        public string SkipIfSet { get; set; } = ""; // If context[SkipIfSet] is present & not empty, skip this step


        [JsonPropertyName("continue_on_error")]
        public bool ContinueOnError { get; set; } = false;

        [JsonPropertyName("proxy")]
        public string Proxy { get; set; } = ""; // Optional: "host:port" for proxy
    }

    public class PluginTransform
    {
        [JsonPropertyName("var")]
        public string TargetVar { get; set; } = "";

        [JsonPropertyName("source")]
        public string SourceVar { get; set; } = "";

        [JsonPropertyName("function")]
        public string Function { get; set; } = "regex_replace";

        // For regex_replace
        [JsonPropertyName("pattern")]
        public string Pattern { get; set; } = "";
        [JsonPropertyName("to")]
        public string To { get; set; } = "";

        // For map
        [JsonPropertyName("map")]
        public Dictionary<string, string>? Map { get; set; }

        // [New] Simplified Key-Value Map for Thresholds (e.g. { "0": "0", "80": "2" })
        [JsonPropertyName("value_map")]
        public Dictionary<string, string>? ValueMap { get; set; }
    }

    public class PluginOutput
    {
        [JsonPropertyName("key")]
        public string Key { get; set; } = "";

        [JsonPropertyName("label")]
        public string Label { get; set; } = "";

        [JsonPropertyName("short_label")]
        public string ShortLabel { get; set; } = "";

        [JsonPropertyName("format_val")]
        public string Format { get; set; } = "";

        [JsonPropertyName("color")]
        public string Color { get; set; } = "";

        [JsonPropertyName("unit")]
        public string Unit { get; set; } = "";
    }

    public class PluginInputOption
    {
        [JsonPropertyName("label")]
        public string Label { get; set; } = "";

        [JsonPropertyName("value")]
        public string Value { get; set; } = "";
    }

    // [Optimization] Cache keys to avoid string concatenation in hot loops
    public class PluginOutputKeys
    {
        public string InjectKey = "";
        public string InjectColorKey = "";
        public string InjectUnitKey = "";
        public string PropLabelKey = "";
        public string PropShortKey = "";
    }
}
