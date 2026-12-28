using LoggerService;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Xaml;
using OnlineTelevizor.Models;
using OnlineTelevizor.Services;
using OnlineTelevizor.ViewModels;
using System.Linq;
using System.Threading.Tasks;

namespace OnlineTelevizor.Views
{
    [XamlCompilation(XamlCompilationOptions.Compile)]
    public partial class QualitiesPage : ContentPage, IOnKeyDown
    {
        private readonly StreamQualityViewModel _viewModel;
        private readonly IOnlineTelevizorConfiguration _config;
        protected ILoggingService _loggingService;

        public QualitiesPage(ILoggingService loggingService, IOnlineTelevizorConfiguration config, TVService service)
        {
            InitializeComponent();

            _config = config;
            _loggingService = loggingService;
            var dialogService = new DialogService(this);

            BindingContext = _viewModel = new StreamQualityViewModel(loggingService, config, dialogService, service);
        }

        private void FocusOrUnfocusToolBar()
        {
            _viewModel.ToolBarFocused = !_viewModel.ToolBarFocused;

            if (_viewModel.ToolBarFocused)
            {
                _viewModel.SelectedItem = null;
            }
            else
            {
                MainThread.BeginInvokeOnMainThread(() =>
                {
                    _viewModel.SelectQualityByConfg();
                });
            }
        }

        protected override void OnAppearing()
        {
            base.OnAppearing();
            _viewModel.RefreshCommand.Execute(null);
        }

        private async void Quality_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            var qualityItem = e.CurrentSelection?.FirstOrDefault() as QualityItem;
            if (qualityItem != null)
            {
                await Task.Run(() =>
                {
                    _config.StreamQuality = qualityItem.Id;
                });
            }
        }

        public async void OnKeyDown(string key, bool longPress)
        {
            _loggingService.Debug($"QualitiesPage OnKeyDown {key}{(longPress ? " (long)" : "")}");

            var keyAction = KeyboardDeterminer.GetKeyAction(key);

            switch (keyAction)
            {
                case KeyboardNavigationActionEnum.Right:
                case KeyboardNavigationActionEnum.Left:
                    FocusOrUnfocusToolBar();
                    break;

                case KeyboardNavigationActionEnum.Down:
                    MainThread.BeginInvokeOnMainThread(async () =>
                    {
                        await _viewModel.SelectNextItem();
                    });
                    break;

                case KeyboardNavigationActionEnum.Up:
                    MainThread.BeginInvokeOnMainThread(async () =>
                    {
                        await _viewModel.SelectPreviousItem();
                    });
                    break;

                case KeyboardNavigationActionEnum.OK:
                    if (_viewModel.ToolBarFocused)
                    {
                        _viewModel.RefreshCommand.Execute(null);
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
