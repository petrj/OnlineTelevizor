using LoggerService;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Xaml;
using OnlineTelevizor.Models;
using OnlineTelevizor.Services;
using OnlineTelevizor.ViewModels;

namespace OnlineTelevizor.Views
{
    [XamlCompilation(XamlCompilationOptions.Compile)]
    public partial class HelpPage : ContentPage, IOnKeyDown
    {
        private readonly HelpViewModel _viewModel;
        private readonly IOnlineTelevizorConfiguration _config;
        private readonly ILoggingService _loggingService;

        public HelpPage(ILoggingService loggingService, IOnlineTelevizorConfiguration config, IDialogService dialogService, TVService service)
        {
            InitializeComponent();
            _config = config;
            _loggingService = loggingService;

            BindingContext = _viewModel = new HelpViewModel(loggingService, config, dialogService, service);
        }

        public async void OnKeyDown(string key, bool longPress)
        {
            _loggingService.Debug($"HelpPage OnKeyDown {key}{(longPress ? " (long)" : "")}");

            var keyAction = KeyboardDeterminer.GetKeyAction(key);

            switch (keyAction)
            {
                case KeyboardNavigationActionEnum.Down:
                    await mainSCrollView.ScrollToAsync(mainSCrollView.ScrollX, mainSCrollView.ScrollY + 10 * (1 + (int)_config.AppFontSize), false);
                    break;

                case KeyboardNavigationActionEnum.Up:
                    await mainSCrollView.ScrollToAsync(mainSCrollView.ScrollX, mainSCrollView.ScrollY - 10 * (1 + (int)_config.AppFontSize), false);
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
