using LoggerService;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Xaml;
using OnlineTelevizor.Models;
using OnlineTelevizor.Services;
using System;

[assembly: XamlCompilation(XamlCompilationOptions.Compile)]
namespace OnlineTelevizor.Views
{
    public partial class App : Application
    {
        private readonly MainPage _mainPage;
        private DateTime _lastSleep = DateTime.MinValue;
        private readonly ILoggingService _loggingService;
        private readonly IOnlineTelevizorConfiguration _config;
        private string _appVersion = string.Empty;

        public IOnlineTelevizorConfiguration Config => _config;
        public ILoggingService LoggingService => _loggingService;

        public App(IOnlineTelevizorConfiguration config, ILoggingService loggingService)
        {
            InitializeComponent();

            _config = config;
            _loggingService = loggingService;

            LocalizationHelper.ApplyLanguage(_config.AppLanguage);

            _loggingService.Info("App constructor");

            _mainPage = new MainPage(_loggingService, _config);
            _mainPage.SubscribeMessages();
        }

        protected override Window CreateWindow(IActivationState activationState)
        {
            var window = new Window(new NavigationPage(_mainPage))
            {
                Title = "Online Televizor"
            };
            return window;
        }

        public string AppVersion
        {
            get => _appVersion;
            set
            {
                _appVersion = value;
                if (_mainPage != null)
                    _mainPage.AppVersion = value;
            }
        }

        protected override void OnStart()
        {
            _loggingService.Info("OnStart");

            _mainPage.RefreshWithnotification();
        }

        protected override void OnSleep()
        {
            _loggingService.Info("OnSleep");

            if (!_config.PlayOnBackground)
            {
                _mainPage.ActionStop(true);
            }

            _lastSleep = DateTime.Now;
        }

        protected override void OnResume()
        {
            _loggingService.Info("OnResume");

            // refresh only when resume after 1 minute
            if ((DateTime.Now - _lastSleep).TotalMinutes > 1)
            {
                _mainPage.Reset();
                _mainPage.Refresh();
            }
        }

        public void OnDestroy()
        {
            _mainPage.UnsubscribeMessages();
        }
    }
}
