using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using LiteMonitor.src.Core;
using LiteMonitor.src.Core.Actions;
using LiteMonitor.src.Plugins;
using MessageBox = System.Windows.MessageBox;

namespace LiteMonitor.src.UI.Wpf.ViewModels
{
    public sealed class PluginFieldViewModel : ObservableObject
    {
        private string _value;
        private readonly Action<string> _onChanged;
        public string Label { get; }
        public string Placeholder { get; }
        public bool IsSelect { get; }
        public List<PluginInputOption>? Options { get; }
        public string Prefix { get; }

        public string Value
        {
            get => _value;
            set
            {
                if (_value == value) return;
                _value = value ?? "";
                _onChanged(_value);
                OnPropertyChanged();
            }
        }

        public PluginFieldViewModel(string label, string placeholder, string initial, Action<string> onChanged,
            bool isSelect = false, List<PluginInputOption>? options = null, string prefix = "")
        {
            Label = label;
            Placeholder = placeholder;
            _value = initial ?? "";
            _onChanged = onChanged;
            IsSelect = isSelect;
            Options = options;
            Prefix = prefix;
        }
    }

    public sealed class PluginTargetViewModel : ObservableObject
    {
        public string Title { get; }
        public ObservableCollection<PluginFieldViewModel> Fields { get; } = new();
        public bool CanRemove { get; }
        public RelayCommand RemoveCommand { get; }

        public PluginTargetViewModel(string title, bool canRemove, Action remove)
        {
            Title = title;
            CanRemove = canRemove;
            RemoveCommand = new RelayCommand(remove, () => CanRemove);
        }
    }

    public sealed class PluginGroupViewModel : ObservableObject
    {
        private readonly PluginInstanceConfig _instance;
        private readonly PluginTemplate _template;
        private readonly PluginPageViewModel _owner;
        private bool _enabled;

        public string Title { get; }
        public string Description { get; }
        public bool IsDefault { get; }
        public bool ShowCopy => IsDefault;
        public bool ShowDelete => !IsDefault;
        public ObservableCollection<PluginFieldViewModel> GlobalInputs { get; } = new();
        public ObservableCollection<PluginTargetViewModel> Targets { get; } = new();
        public RelayCommand CopyCommand { get; }
        public RelayCommand DeleteCommand { get; }
        public RelayCommand AddTargetCommand { get; }
        public bool HasTargets { get; }

        public bool Enabled
        {
            get => _enabled;
            set
            {
                if (_enabled == value) return;
                _enabled = value;
                if (_instance.Enabled != value)
                {
                    _instance.Enabled = value;
                    _owner.MarkModified(_instance.Id);
                }
                OnPropertyChanged();
            }
        }

        public string RefreshIntervalText
        {
            get => PluginManager.GetEffectiveInterval(_instance, _template).ToString();
            set
            {
                if (!int.TryParse(value, out int v)) return;
                int minInterval = PluginManager.GetMinimumInterval(_template);
                int safeValue = Math.Max(v, minInterval);
                if (_instance.CustomInterval != safeValue)
                {
                    _instance.CustomInterval = safeValue;
                    _owner.MarkModified(_instance.Id);
                }
                OnPropertyChanged();
            }
        }

        public PluginGroupViewModel(PluginPageViewModel owner, PluginInstanceConfig instance, PluginTemplate template, bool isDefault)
        {
            _owner = owner;
            _instance = instance;
            _template = template;
            IsDefault = isDefault;
            _enabled = instance.Enabled;
            Title = $"{template.Meta.Name} v{template.Meta.Version} (ID: {instance.Id}) by: {template.Meta.Author}";
            Description = template.Meta.Description ?? "";
            CopyCommand = new RelayCommand(() => _owner.CopyInstance(instance));
            DeleteCommand = new RelayCommand(() => _owner.DeleteInstance(instance));

            var globalInputs = template.Inputs.Where(x => x.Scope != "target").ToList();
            var targetInputs = template.Inputs.Where(x => x.Scope == "target").ToList();
            HasTargets = targetInputs.Count > 0;

            foreach (var input in globalInputs)
            {
                string initial = instance.InputValues.ContainsKey(input.Key) ? instance.InputValues[input.Key] : input.DefaultValue;
                var field = new PluginFieldViewModel(
                    input.Label,
                    input.Placeholder ?? "",
                    initial,
                    value =>
                    {
                        instance.InputValues[input.Key] = value;
                        _owner.MarkModified(instance.Id);
                    });
                GlobalInputs.Add(field);
            }

            if (targetInputs.Count > 0)
            {
                instance.Targets ??= new List<Dictionary<string, string>>();
                if (instance.Targets.Count == 0)
                {
                    var defaultTarget = new Dictionary<string, string>();
                    foreach (var input in targetInputs) defaultTarget[input.Key] = input.DefaultValue;
                    instance.Targets.Add(defaultTarget);
                }

                for (int i = 0; i < instance.Targets.Count; i++)
                {
                    int index = i;
                    var targetVals = instance.Targets[i];
                    bool canRemove = instance.Targets.Count > 1;
                    var targetVm = new PluginTargetViewModel(
                        LanguageManager.T("Menu.PluginTargetTitle") + " " + (index + 1),
                        canRemove,
                        () =>
                        {
                            if (index < instance.Targets.Count)
                            {
                                instance.Targets.RemoveAt(index);
                                _owner.MarkModified(instance.Id);
                                _owner.RebuildGroups();
                            }
                        });

                    foreach (var input in targetInputs)
                    {
                        string initial = targetVals.ContainsKey(input.Key) ? targetVals[input.Key] : input.DefaultValue;
                        if (input.Type == "select" && input.Options != null)
                        {
                            var field = new PluginFieldViewModel(
                                input.Label,
                                input.Placeholder ?? "",
                                initial,
                                value =>
                                {
                                    targetVals[input.Key] = value;
                                    _owner.MarkModified(instance.Id);
                                },
                                isSelect: true,
                                options: input.Options,
                                prefix: "  ");
                            targetVm.Fields.Add(field);
                        }
                        else
                        {
                            var field = new PluginFieldViewModel(
                                input.Label,
                                input.Placeholder ?? "",
                                initial,
                                value =>
                                {
                                    targetVals[input.Key] = value;
                                    _owner.MarkModified(instance.Id);
                                },
                                prefix: "  ");
                            targetVm.Fields.Add(field);
                        }
                    }

                    Targets.Add(targetVm);
                }
            }

            AddTargetCommand = new RelayCommand(() =>
            {
                var newTarget = new Dictionary<string, string>();
                foreach (var input in targetInputs) newTarget[input.Key] = input.DefaultValue;
                instance.Targets!.Add(newTarget);
                _owner.MarkModified(instance.Id);
                _owner.RebuildGroups();
            });
        }
    }

    public sealed class PluginPageViewModel : SettingsPageViewModel
    {
        private readonly HashSet<string> _modifiedInstanceIds = new();
        private readonly Settings _draft;
        public ObservableCollection<PluginGroupViewModel> Groups { get; } = new();
        public bool HasNoPlugins => Groups.Count == 0;
        public override string Title => "🧩 " + LanguageManager.T("Menu.Plugins");
        public string PluginGuideUrl => "https://github.com/tichdog/LiteMonitorRu/blob/master/resources/plugins/PLUGIN_DEV_GUIDE.md";
        public RelayCommand OpenGuideCommand => new(() =>
        {
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(PluginGuideUrl) { UseShellExecute = true });
            }
            catch { }
        });

        public PluginPageViewModel(Settings draft, SettingsViewModel? host = null) : base(draft, host)
        {
            _draft = draft;
        }

        public override void OnShow()
        {
            RebuildGroups();
        }

        public void MarkModified(string id) => _modifiedInstanceIds.Add(id);

        public void RebuildGroups()
        {
            Groups.Clear();
            OnPropertyChanged(nameof(HasNoPlugins));
            var templates = PluginManager.Instance.GetAllTemplates();
            var instances = _draft.PluginInstances;
            if (instances == null || instances.Count == 0) return;

            foreach (var grp in instances.GroupBy(i => i.TemplateId))
            {
                var tmpl = templates.FirstOrDefault(t => t.Id == grp.Key);
                if (tmpl == null) continue;
                var list = grp.ToList();
                for (int i = 0; i < list.Count; i++)
                {
                    Groups.Add(new PluginGroupViewModel(this, list[i], tmpl, i == 0));
                }
            }
            OnPropertyChanged(nameof(HasNoPlugins));
        }

        public void CopyInstance(PluginInstanceConfig source)
        {
            var newInst = new PluginInstanceConfig
            {
                Id = Guid.NewGuid().ToString("N").Substring(0, 8),
                TemplateId = source.TemplateId,
                Enabled = source.Enabled,
                InputValues = new Dictionary<string, string>(source.InputValues),
                CustomInterval = source.CustomInterval
            };
            if (source.Targets != null)
            {
                foreach (var t in source.Targets)
                    newInst.Targets.Add(new Dictionary<string, string>(t));
            }
            SettingsChanger.AddPlugin(_draft, newInst);
            _modifiedInstanceIds.Add(newInst.Id);
            RebuildGroups();
        }

        public void DeleteInstance(PluginInstanceConfig inst)
        {
            if (MessageBox.Show(LanguageManager.T("Menu.PluginDeleteConfirm"), LanguageManager.T("Menu.OK"),
                    MessageBoxButton.YesNo) == MessageBoxResult.Yes)
            {
                SettingsChanger.RemovePlugin(_draft, inst);
                _modifiedInstanceIds.Add(inst.Id);
                RebuildGroups();
            }
        }

        public override void Save()
        {
            if (_modifiedInstanceIds.Count == 0) return;
            var instances = _draft.PluginInstances;
            if (instances == null) return;
            foreach (var id in _modifiedInstanceIds)
            {
                var inst = instances.FirstOrDefault(x => x.Id == id);
                PluginManager.Instance.RestartInstance(id, inst);
            }
            _modifiedInstanceIds.Clear();
        }
    }
}
