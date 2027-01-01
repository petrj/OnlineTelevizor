using LibVLCSharp.Shared;
using LoggerService;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Xaml;
using OnlineTelevizor.Models;
using OnlineTelevizor.Resources.Strings;
using OnlineTelevizor.Services;
using OnlineTelevizor.ViewModels;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace OnlineTelevizor.Views
{
    [XamlCompilation(XamlCompilationOptions.Compile)]
    public partial class CastRenderersPage : ContentPage, IOnKeyDown
    {
        private readonly RenderersViewModel _viewModel;
        private MediaPlayer _mediaPlayer;
        private ChannelItem _channel;
        private Command CheckCastingCommand { get; set; }
        private bool _castingStarted = false;
        protected ILoggingService _loggingService;
        protected DialogService _dialogService;

        public CastRenderersPage(ILoggingService loggingService, IOnlineTelevizorConfiguration config)
        {
            InitializeComponent();
            _loggingService = loggingService;
            _dialogService = new DialogService(this);

            BindingContext = _viewModel = new RenderersViewModel(loggingService, config, _dialogService);

            CheckCastingCommand = new Command(async () => await CheckCasting());
            BackgroundCommandWorker.RegisterCommand(CheckCastingCommand, "CheckCastingCommand", 10, 5);
        }

        protected override void OnAppearing()
        {
            base.OnAppearing();
            _viewModel.SelectedItem = null;
        }

        private Task CheckCasting()
        {
            if (_castingStarted && !IsCasting())
            {
                AppMessenger.Send(BaseViewModel.MSG_CastingStopped, _channel.ChannelNumber, this);
                AppMessenger.Send(BaseViewModel.MSG_ToastMessage, AppResources.ToastCastStopped, this);
                _castingStarted = false;
            }
            return Task.CompletedTask;
        }

        private async Task Render(RendererItem item)
        {
            if (item == null || _channel == null)
                return;

            if (!await _dialogService.Confirm(string.Format(AppResources.ConfirmCastToDevice, _channel.Name, item.Name)))
                return;

            MainThread.BeginInvokeOnMainThread(() =>
            {
                using (var media = new Media(_viewModel.LibVLC, new Uri(_channel.Url)))
                {
                    _mediaPlayer = new MediaPlayer(_viewModel.LibVLC);
                    _mediaPlayer.SetRenderer(item);
                    _mediaPlayer.Play(media);
                }

                _castingStarted = true;
            });

            AppMessenger.Send(BaseViewModel.MSG_CastingStarted, _channel, _viewModel);
            AppMessenger.Send(BaseViewModel.MSG_ToastMessage, string.Format(AppResources.ToastCastStarted, _channel.Name, item.Name), this);

            await Navigation.PopAsync();
        }

        public async void OnKeyDown(string key, bool longPress)
        {
            _loggingService.Debug($"CastRenderersPage OnKeyDown {key}{(longPress ? " (long)" : "")}");

            var keyAction = KeyboardDeterminer.GetKeyAction(key);

            switch (keyAction)
            {
                case KeyboardNavigationActionEnum.Right:
                case KeyboardNavigationActionEnum.Down:
                    await _viewModel.SelectNextItem();
                    break;

                case KeyboardNavigationActionEnum.Up:
                case KeyboardNavigationActionEnum.Left:
                    await _viewModel.SelectPreviousItem();
                    break;

                case KeyboardNavigationActionEnum.Back:
                    await Navigation.PopAsync();
                    break;

                case KeyboardNavigationActionEnum.OK:
                    if (_viewModel.SelectedItem != null)
                    {
                        await Render(_viewModel.SelectedItem);
                    }
                    break;
            }
        }

        public void OnTextSent(string text)
        {
        }

        private async void Renderer_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            var item = e.CurrentSelection?.FirstOrDefault() as RendererItem;
            if (item != null)
            {
                await Render(item);
                RenderersView.SelectedItem = null;
            }
        }

        public bool IsCasting()
        {
            return _mediaPlayer != null && _mediaPlayer.IsPlaying;
        }

        public void StopCasting()
        {
            _mediaPlayer?.Stop();
            _castingStarted = false;

            if (_channel != null)
            {
                AppMessenger.Send(BaseViewModel.MSG_CastingStopped, _channel.ChannelNumber, this);
            }
            AppMessenger.Send(BaseViewModel.MSG_ToastMessage, AppResources.ToastCastStopped, this);
        }

        public ChannelItem Channel
        {
            get => _channel;
            set => _channel = value;
        }
    }
}
