using LoggerService;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Devices;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace OnlineTelevizor.Services
{
    public static class BackgroundCommandWorker
    {
        private static readonly Dictionary<string, CancellationTokenSource> _commandNameToCancellationTokens = new Dictionary<string, CancellationTokenSource>();

        /// <summary>
        /// Running command in background
        /// </summary>
        /// <param name="command"></param>
        /// <param name="repeatIntervalSeconds">0 and negative for no repeat</param>
        /// <param name="delaySeconds">start delay</param>
        public static void RegisterCommand(Command command, string name, int repeatIntervalSeconds = 5, int delaySeconds = 0)
        {
            RegisterCommand(command, name, null, repeatIntervalSeconds, delaySeconds);
        }

        /// <summary>
        /// Running command in background
        /// </summary>
        /// <param name="command"></param>
        /// <param name="repeatIntervalSeconds">0 and negative for no repeat</param>
        /// <param name="delaySeconds">start delay</param>
        public static void RegisterCommand(Command command, string name, ILoggingService loggingService, int repeatIntervalSeconds = 5, int delaySeconds = 0)
        {
            if (_commandNameToCancellationTokens.ContainsKey(name))
            {
                loggingService?.Info("Command is already registered");

                _commandNameToCancellationTokens[name].Cancel();
                _commandNameToCancellationTokens.Remove(name);
            }

            var cancelToken = new CancellationTokenSource();

            loggingService?.Info("Registering new background command");

            _commandNameToCancellationTokens.Add(name, cancelToken);

            Task.Run(async () =>
            {
                try
                {
                    if (delaySeconds > 0)
                        await Task.Delay(delaySeconds * 1000, cancelToken.Token);

                    do
                    {
                        loggingService?.Info("Executing command");

                        if (DeviceInfo.Platform == DevicePlatform.WinUI)
                        {
                            MainThread.BeginInvokeOnMainThread(() =>
                            {
                                command.Execute(null);
                            });
                        }
                        else
                        {
                            command.Execute(null);
                        }

                        if (repeatIntervalSeconds <= 0)
                        {
                            break;
                        }

                        await Task.Delay(repeatIntervalSeconds * 1000, cancelToken.Token);
                    } while (!cancelToken.IsCancellationRequested);
                }
                catch (TaskCanceledException)
                {
                    // expected on cancellation
                }
            }, cancelToken.Token);
        }

        /// <summary>
        /// Running command in background
        /// </summary>
        /// <param name="command"></param>
        /// <param name="delaySeconds">start delay</param>
        public static void RunCommandWithDelay(Command command, int delaySeconds, ILoggingService loggingService = null)
        {
            loggingService?.Info($"Running command in background with delay {delaySeconds} seconds");

            Task.Run(async () =>
            {
                if (delaySeconds > 0)
                    await Task.Delay(delaySeconds * 1000);

                if (DeviceInfo.Platform == DevicePlatform.WinUI)
                {
                    MainThread.BeginInvokeOnMainThread(() =>
                    {
                        command.Execute(null);
                    });
                }
                else
                {
                    command.Execute(null);
                }
            });
        }

        public static void UnregisterCommands(ILoggingService loggingService = null)
        {
            loggingService?.Info("StopBackgroundThreads");

            foreach (var nameAndtoken in _commandNameToCancellationTokens)
            {
                nameAndtoken.Value.Cancel();
            }

            _commandNameToCancellationTokens.Clear();
        }
    }
}
