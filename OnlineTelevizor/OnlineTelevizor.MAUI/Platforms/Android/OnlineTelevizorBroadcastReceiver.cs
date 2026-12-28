using Android.App;
using Android.Content;
using OnlineTelevizor.Services;
using OnlineTelevizor.ViewModels;
using System;

namespace OnlineTelevizor.Platforms.Android
{
    [BroadcastReceiver(Enabled = true, Exported = true)]
    [IntentFilter(new[] { "net.petrjanousek.net.OnlineTelevizorBroadcastReceiver" })]
    public class OnlineTelevizorBroadcastReceiver : BroadcastReceiver
    {
        public override void OnReceive(Context context, Intent intent)
        {
            try
            {
                if (intent?.Action == "Stop")
                {
                    AppMessenger.Send(BaseViewModel.MSG_StopPlay, this);
                }
                else if (intent?.Action == "Quit")
                {
                    AppMessenger.Send(BaseViewModel.MSG_StopPlayInternalNotificationAndQuit, this);
                }
                else if (intent?.Action == "StopRecord")
                {
                    AppMessenger.Send(BaseViewModel.MSG_StopRecord, this);
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine(ex);
            }
        }
    }
}
