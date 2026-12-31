using LoggerService;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Xaml;
using OnlineTelevizor.Models;
using OnlineTelevizor.Services;
using OnlineTelevizor.ViewModels;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace OnlineTelevizor.Views
{
    [XamlCompilation(XamlCompilationOptions.Compile)]
    public partial class AboutPage : ContentPage, IOnKeyDown
    {
        private const string WebUrl = "https://onlinetelevizor.petrjanousek.net";
        private const string GitHubUrl = "https://github.com/petrj/OnlineTelevizor";

        private readonly IOnlineTelevizorConfiguration _config;
        private readonly ILoggingService _loggingService;
        private readonly AboutPageViewModel _viewModel;
        private KeyboardFocusableItemList _focusItems;

        public AboutPage(ILoggingService loggingService, IOnlineTelevizorConfiguration config, IDialogService dialogService)
        {
            InitializeComponent();
            _config = config;
            _loggingService = loggingService;

            BindingContext = _viewModel = new AboutPageViewModel(loggingService, config, dialogService);

            BuildFocusableItems();
        }

        private void BuildFocusableItems()
        {
            _focusItems = new KeyboardFocusableItemList();

            _focusItems
                .AddItem(KeyboardFocusableItem.CreateFrom("WebLink", new List<View> { WebLinkLabel }))
                .AddItem(KeyboardFocusableItem.CreateFrom("GitHubLink", new List<View> { GitHubLinkLabel }))
                .AddItem(KeyboardFocusableItem.CreateFrom("Donate", new List<View> { DonateButton }));
        }

        private async Task OpenUrlAsync(string url)
        {
            _loggingService.Info($"AboutPage OpenUrlAsync: {url}");

            try
            {
                await Launcher.OpenAsync(url);
            }
            catch (Exception ex)
            {
                _loggingService.Error(ex, $"Error opening URL: {url}");
            }
        }

        private async void WebLink_Tapped(object sender, EventArgs e)
        {
            await OpenUrlAsync(WebUrl);
        }

        private async void GitHubLink_Tapped(object sender, EventArgs e)
        {
            await OpenUrlAsync(GitHubUrl);
        }

        private async void DonateButton_Clicked(object sender, EventArgs e)
        {
            _loggingService.Info("AboutPage DonateButton_Clicked");

            await _viewModel.Donate();
        }

        public async void OnKeyDown(string key, bool longPress)
        {
            _loggingService.Debug($"AboutPage OnKeyDown {key}{(longPress ? " (long)" : "")}");

            var keyAction = KeyboardDeterminer.GetKeyAction(key);

            switch (keyAction)
            {
                case KeyboardNavigationActionEnum.Right:
                case KeyboardNavigationActionEnum.Down:
                    _focusItems.FocusNextItem();
                    break;

                case KeyboardNavigationActionEnum.Left:
                case KeyboardNavigationActionEnum.Up:
                    _focusItems.FocusPreviousItem();
                    break;

                case KeyboardNavigationActionEnum.OK:
                    switch (_focusItems.FocusedItemName)
                    {
                        case "WebLink":
                            await OpenUrlAsync(WebUrl);
                            break;
                        case "GitHubLink":
                            await OpenUrlAsync(GitHubUrl);
                            break;
                        case "Donate":
                            DonateButton_Clicked(this, EventArgs.Empty);
                            break;
                    }
                    break;

                case KeyboardNavigationActionEnum.Back:
                    await Navigation.PopAsync();
                    break;
            }
        }

        public void OnTextSent(string text)
        {
        }
    }
}
