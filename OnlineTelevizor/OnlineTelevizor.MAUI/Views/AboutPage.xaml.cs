using LoggerService;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Xaml;
using OnlineTelevizor.Models;
using OnlineTelevizor.Services;
using OnlineTelevizor.ViewModels;
using System;
using System.Collections.Generic;

namespace OnlineTelevizor.Views
{
    [XamlCompilation(XamlCompilationOptions.Compile)]
    public partial class AboutPage : ContentPage, IOnKeyDown
    {
        private readonly IOnlineTelevizorConfiguration _config;
        private readonly ILoggingService _loggingService;
        private readonly BaseViewModel _viewModel;
        private KeyboardFocusableItemList _focusItems;

        public AboutPage(ILoggingService loggingService, IOnlineTelevizorConfiguration config, IDialogService dialogService)
        {
            InitializeComponent();
            _config = config;
            _loggingService = loggingService;

            BindingContext = _viewModel = new BaseViewModel(loggingService, config, dialogService);

            BuildFocusableItems();
        }

        private void BuildFocusableItems()
        {
            _focusItems = new KeyboardFocusableItemList();

            _focusItems
                .AddItem(KeyboardFocusableItem.CreateFrom("Donate", new List<View> { DonateButton }));
        }

        private async void DonateButton_Clicked(object sender, EventArgs e)
        {
            _loggingService.Info("AboutPage DonateButton_Clicked");

            try
            {
                await Launcher.OpenAsync("https://onlinetelevizor.petrjanousek.net");
            }
            catch (Exception ex)
            {
                _loggingService.Error(ex, "Error opening donate URL");
            }
        }

        public async void OnKeyDown(string key, bool longPress)
        {
            _loggingService.Debug($"AboutPage OnKeyDown {key}{(longPress ? " (long)" : "")}");

            var keyAction = KeyboardDeterminer.GetKeyAction(key);

            switch (keyAction)
            {
                case KeyboardNavigationActionEnum.Right:
                case KeyboardNavigationActionEnum.Left:
                case KeyboardNavigationActionEnum.Down:
                case KeyboardNavigationActionEnum.Up:
                    _focusItems.FocusNextItem();
                    break;

                case KeyboardNavigationActionEnum.OK:
                    if (_focusItems.FocusedItemName == "Donate")
                    {
                        DonateButton_Clicked(this, EventArgs.Empty);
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
