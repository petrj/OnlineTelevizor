using Android.App;
using Android.Content;
using AndroidX.Core.App;
using OnlineTelevizor.Resources.Strings;
using System;

namespace OnlineTelevizor.Platforms.Android
{
    public class NotificationHelper : ContextWrapper
    {
        public const string ChannelId = "default_channel";
        private const string ChannelName = "Default Channel";

        private NotificationManager _notificationManager;

        private NotificationManager NotificationManager =>
            _notificationManager ??= (NotificationManager)GetSystemService(NotificationService);

        public NotificationHelper(Context context) : base(context)
        {
            if (OperatingSystem.IsAndroidVersionAtLeast(26))
            {
                var channel = new NotificationChannel(ChannelId, ChannelName, NotificationImportance.Low)
                {
                    LockscreenVisibility = NotificationVisibility.Public
                };

                channel.EnableVibration(false);
                channel.SetSound(null, null);

                NotificationManager?.CreateNotificationChannel(channel);
            }
        }

        public void ShowPlayNotification(int notificationId, string title, string body, string detail)
        {
            var appContext = global::Android.App.Application.Context;
            var launchIntent = appContext.PackageManager?.GetLaunchIntentForPackage(appContext.PackageName);
            launchIntent?.SetFlags(ActivityFlags.SingleTop | ActivityFlags.ClearTop);

            var pendingIntentFlags = PendingIntentFlags.CancelCurrent | PendingIntentFlags.Immutable;
            var contentPendingIntent = PendingIntent.GetActivity(appContext, notificationId, launchIntent, pendingIntentFlags);

            var stopIntent = new Intent(appContext, typeof(OnlineTelevizorBroadcastReceiver)).SetAction("Stop");
            var stopPendingIntent = PendingIntent.GetBroadcast(appContext, notificationId + 1, stopIntent, pendingIntentFlags);

            var quitIntent = new Intent(appContext, typeof(OnlineTelevizorBroadcastReceiver)).SetAction("Quit");
            var quitPendingIntent = PendingIntent.GetBroadcast(appContext, notificationId + 2, quitIntent, pendingIntentFlags);

            var notification = new NotificationCompat.Builder(ApplicationContext, ChannelId)
                .SetContentTitle(body)
                .SetContentText(detail)
                .SetSubText(title)
                .SetSmallIcon(Resource.Drawable.smallicon)
                .SetAutoCancel(false)
                .SetOngoing(true)
                .SetSound(null)
                .SetVibrate(new long[] { 0 })
                .AddAction(new NotificationCompat.Action(Resource.Drawable.stop, AppResources.CommonStop, stopPendingIntent))
                .AddAction(new NotificationCompat.Action(Resource.Drawable.quit, AppResources.CommonQuit, quitPendingIntent))
                .SetVisibility(NotificationCompat.VisibilityPublic)
                .SetContentIntent(contentPendingIntent)
                .Build();

            NotificationManager?.Notify(notificationId, notification);
        }

        public void ShowRecordNotification(int notificationId, string title, string body, string detail)
        {
            var appContext = global::Android.App.Application.Context;
            var launchIntent = appContext.PackageManager?.GetLaunchIntentForPackage(appContext.PackageName);
            launchIntent?.SetFlags(ActivityFlags.SingleTop | ActivityFlags.ClearTop);

            var pendingIntentFlags = PendingIntentFlags.CancelCurrent | PendingIntentFlags.Immutable;
            var contentPendingIntent = PendingIntent.GetActivity(appContext, notificationId, launchIntent, pendingIntentFlags);

            var stopIntent = new Intent(appContext, typeof(OnlineTelevizorBroadcastReceiver)).SetAction("StopRecord");
            var stopPendingIntent = PendingIntent.GetBroadcast(appContext, notificationId + 1000, stopIntent, pendingIntentFlags);

            var notification = new NotificationCompat.Builder(ApplicationContext, ChannelId)
                .SetContentTitle(body)
                .SetContentText(detail)
                .SetSubText(title)
                .SetSmallIcon(Resource.Drawable.smallicon)
                .SetAutoCancel(false)
                .SetOngoing(true)
                .SetSound(null)
                .SetVibrate(new long[] { 0 })
                .AddAction(new NotificationCompat.Action(Resource.Drawable.stop, AppResources.NotificationStopRecording, stopPendingIntent))
                .SetVisibility(NotificationCompat.VisibilityPublic)
                .SetContentIntent(contentPendingIntent)
                .Build();

            NotificationManager?.Notify(notificationId, notification);
        }

        public void CloseNotification(int notificationId)
        {
            NotificationManager?.Cancel(notificationId);
        }
    }
}
