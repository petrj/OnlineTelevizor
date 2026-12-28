using LoggerService;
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
    public partial class TimerPage : ContentPage, IOnKeyDown
    {
        private readonly TimerPageViewModel _viewModel;
        private KeyboardFocusableItemList _focusItems;

        public TimerPage(ILoggingService loggingService, IOnlineTelevizorConfiguration config, IDialogService dialogService)
        {
            InitializeComponent();

            BindingContext = _viewModel = new TimerPageViewModel(loggingService, config, dialogService);

            BuildFocusableItems();
        }

        private void BuildFocusableItems()
        {
            _focusItems = new KeyboardFocusableItemList();

            _focusItems
                .AddItem(KeyboardFocusableItem.CreateFrom("Minus", new List<View> { MinusButton }))
                .AddItem(KeyboardFocusableItem.CreateFrom("Plus", new List<View> { PlusButton }));
        }

        public async void OnKeyDown(string key, bool longPress)
        {
            var keyAction = KeyboardDeterminer.GetKeyAction(key);

            switch (keyAction)
            {
                case KeyboardNavigationActionEnum.Right:
                case KeyboardNavigationActionEnum.Left:
                case KeyboardNavigationActionEnum.Down:
                case KeyboardNavigationActionEnum.Up:
                    _focusItems.FocusNextItem();
                    break;

                case KeyboardNavigationActionEnum.Back:
                    await Navigation.PopAsync();
                    break;

                case KeyboardNavigationActionEnum.OK:
                    switch (_focusItems.FocusedItemName)
                    {
                        case "Minus": DecreaseTime(); break;
                        case "Plus": IncreaseTime(); break;
                    }
                    break;
            }
        }

        public void OnTextSent(string text)
        {
        }

        protected override void OnAppearing()
        {
            base.OnAppearing();
            _viewModel.TimerMinutes = 0;
        }

        private void IncreaseTime()
        {
            _viewModel.TimerMinutes += _viewModel.TimerMinutes < 50 ? 5 : 10;
        }

        private void DecreaseTime()
        {
            _viewModel.TimerMinutes -= _viewModel.TimerMinutes < 50 ? 5 : 10;
        }

        public decimal TimerMinutes => _viewModel.TimerMinutes;
    }
}
