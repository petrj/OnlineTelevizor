using LoggerService;
using SledovaniTVAPI;
using OnlineTelevizor.Models;
using OnlineTelevizor.Services;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using System.Threading;

namespace OnlineTelevizor.ViewModels
{
    public class FilterPageViewModel : BaseViewModel
    {
        private TVService _service;
        private static SemaphoreSlim _semaphoreSlim = new SemaphoreSlim(1, 1);

        private GroupFilterItem _selectedGroupItem;
        private TypeFilterItem _selectedTypeItem;

        public ObservableCollection<GroupFilterItem> Groups { get; set; } = new ObservableCollection<GroupFilterItem>();
        public ObservableCollection<FilterItem> Types { get; set; } = new ObservableCollection<FilterItem>();

        public Command RefreshCommand { get; set; }
        public Command ClearFilterCommand { get; set; }

        public GroupFilterItem FirstGroup { get; private set; } = new GroupFilterItem() { Name = "*" };
        public TypeFilterItem FirstType { get; private set; } = new TypeFilterItem() { Name = "*" };

        private bool _toolBarFocused = false;

        public bool ToolBarFocused
        {
            get
            {
                return _toolBarFocused;
            }
            set
            {
                _toolBarFocused = value;
                OnPropertyChanged(nameof(RefreshIcon));
            }
        }

        public string RefreshIcon
        {
            get
            {
                if (ToolBarFocused)
                {
                    return "refreshselected.png";
                }
                else
                {
                    return "refresh.png";
                }
            }
        }

        public string FontSizeForPicker
        {
            get
            {
                return GetScaledSize(12).ToString();
            }
        }

        public string FontSizeForLabel
        {
            get
            {
                return GetScaledSize(14).ToString();
            }
        }

        public string FontSizeForEntry
        {
            get
            {
                return GetScaledSize(12).ToString();
            }
        }

        public string ChannelNameFilter
        {
            get
            {
                return Config.ChannelFilterName;
            }
            set
            {
                Config.ChannelFilterName = value;
                OnPropertyChanged(nameof(ChannelNameFilter));
            }
        }

        public GroupFilterItem SelectedGroupItem
        {
            get
            {
                return _selectedGroupItem;
            }
            set
            {
                _selectedGroupItem = value;
                Config.ChannelFilterGroup = value == null ? "*" : value.Name;

                OnPropertyChanged(nameof(SelectedGroupItem));
            }
        }

        public TypeFilterItem SelectedTypeItem
        {
            get
            {
                return _selectedTypeItem;
            }
            set
            {
                _selectedTypeItem = value;
                Config.ChannelFilterType = value == null ? "*" : value.Name;
                OnPropertyChanged(nameof(SelectedTypeItem));
            }
        }

        public bool ShowOnlyFavouriteChannels
        {
            get
            {
                return Config.ShowOnlyFavouriteChannels;
            }
            set
            {
                Config.ShowOnlyFavouriteChannels = value;

                OnPropertyChanged(nameof(ShowOnlyFavouriteChannels));
            }
        }

        public FilterPageViewModel(ILoggingService loggingService, IOnlineTelevizorConfiguration config, IDialogService dialogService, TVService service)
           : base(loggingService, config, dialogService)
        {
            _service = service;
            _loggingService = loggingService;
            _dialogService = dialogService;
            Config = config;

            ClearFilterCommand = new Command(async () => await ClearFilter());
            RefreshCommand = new Command(async () => await Refresh());
        }

        public void NotifyFontSizeChange()
        {
            OnPropertyChanged(nameof(FontSizeForEntry));
            OnPropertyChanged(nameof(FontSizeForLabel));
            OnPropertyChanged(nameof(FontSizeForPicker));
        }

        private async Task ClearFilter()
        {
            SelectedTypeItem = FirstType;
            SelectedGroupItem = FirstGroup;
            ChannelNameFilter = "";
            ShowOnlyFavouriteChannels = false;

            await Refresh();
        }

        private async Task Refresh()
        {
            await _semaphoreSlim.WaitAsync();

            IsBusy = true;

            // Clearing Pickers leads to clearing config value via SelectedTypeItem
            var selectedGroupConfig = Config.ChannelFilterGroup;
            var selectedTypeConfig = Config.ChannelFilterType;

            try
            {
                Groups.Clear();
                Types.Clear();

                FirstGroup.Count = 0;
                FirstType.Count = 0;

                var groupToItem = new Dictionary<string, GroupFilterItem>(StringComparer.OrdinalIgnoreCase);
                var typeToItem = new Dictionary<string, TypeFilterItem>(StringComparer.OrdinalIgnoreCase);

                var channels = await _service.GetChannels();

                foreach (var ch in channels)
                {
                    FirstGroup.Count++;
                    FirstType.Count++;

                    if (string.IsNullOrWhiteSpace(ch.Group))
                    {
                        AddOrIncrementGroup(groupToItem, string.Empty);
                    }
                    else
                    {
                        var seenGroups = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                        foreach (var rawGroup in ch.Group.Split(';', StringSplitOptions.RemoveEmptyEntries))
                        {
                            var grpName = rawGroup.Trim();
                            if (!string.IsNullOrEmpty(grpName) && seenGroups.Add(grpName))
                            {
                                AddOrIncrementGroup(groupToItem, grpName);
                            }
                        }

                        if (seenGroups.Count == 0)
                        {
                            AddOrIncrementGroup(groupToItem, string.Empty);
                        }
                    }

                    var channelType = string.IsNullOrWhiteSpace(ch.Type) ? string.Empty : ch.Type.Trim();
                    if (!typeToItem.TryGetValue(channelType, out var tp))
                    {
                        tp = new TypeFilterItem()
                        {
                            Name = channelType,
                            Count = 1
                        };

                        typeToItem.Add(channelType, tp);
                    }
                    else
                    {
                        tp.Count++;
                    }
                }

                Groups.Add(FirstGroup);
                foreach (var grp in groupToItem.Values
                    .OrderBy(g => string.IsNullOrEmpty(g.Name) ? 1 : 0)
                    .ThenBy(g => g.GUIName, StringComparer.OrdinalIgnoreCase))
                {
                    Groups.Add(grp);
                }

                // selecting available after create ALL Groups
                if (selectedGroupConfig != null)
                {
                    foreach (var grp in Groups)
                    {
                        if (string.Equals(grp.Name, selectedGroupConfig, StringComparison.OrdinalIgnoreCase))
                        {
                            SelectedGroupItem = grp;
                            break;
                        }
                    }
                }

                Types.Add(FirstType);
                foreach (var tp in typeToItem.Values.OrderBy(t => t.GUIName, StringComparer.OrdinalIgnoreCase))
                    Types.Add(tp);

                if (selectedTypeConfig != null)
                {
                    foreach (var kvp in typeToItem)
                    {
                        if (string.Equals(kvp.Key, selectedTypeConfig, StringComparison.OrdinalIgnoreCase))
                        {
                            SelectedTypeItem = kvp.Value;
                            break;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                _loggingService.Error(ex, "Error while refreshing filter page data");
            }
            finally
            {
                IsBusy = false;
                OnPropertyChanged(nameof(IsBusy));

                if (SelectedTypeItem == null)
                    SelectedTypeItem = FirstType;

                if (SelectedGroupItem == null)
                    SelectedGroupItem = FirstGroup;

                _semaphoreSlim.Release();
            }
        }

        private static void AddOrIncrementGroup(Dictionary<string, GroupFilterItem> groupToItem, string groupName)
        {
            if (!groupToItem.TryGetValue(groupName, out var item))
            {
                item = new GroupFilterItem()
                {
                    Name = groupName,
                    Count = 1
                };
                groupToItem.Add(groupName, item);
            }
            else
            {
                item.Count++;
            }
        }
    }
}
