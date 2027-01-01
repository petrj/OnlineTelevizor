using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using OnlineTelevizor.Services;
using OnlineTelevizor.ViewModels;

namespace OnlineTelevizor.Platforms.Android
{
    [Service(Label = "OnlineTelevizorService", ForegroundServiceType = ForegroundService.TypeMediaPlayback, Exported = false)]
    public class OnlineTelevizorService : Service
    {
        public override IBinder OnBind(Intent intent) => null;

        public override void OnTaskRemoved(Intent rootIntent)
        {
            AppMessenger.Send(BaseViewModel.MSG_StopPlayInternalNotification, this);
            AppMessenger.Send(BaseViewModel.MSG_StopRecordNotificationMessage, this);

            base.OnTaskRemoved(rootIntent);
        }
    }
}
