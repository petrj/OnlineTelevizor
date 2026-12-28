using System;
using CommunityToolkit.Mvvm.Messaging;

namespace OnlineTelevizor.Services
{
    public sealed class AppMessage<TPayload>
    {
        public object Sender { get; }
        public TPayload Payload { get; }

        public AppMessage(object sender, TPayload payload)
        {
            Sender = sender;
            Payload = payload;
        }
    }

    /// <summary>
    /// Typed wrapper around CommunityToolkit.Mvvm WeakReferenceMessenger,
    /// replacing legacy Xamarin.Forms MessagingCenter.
    /// </summary>
    public static class AppMessenger
    {
        public static void Subscribe<TPayload>(object recipient, string key, Action<object, TPayload> handler)
        {
            if (recipient == null) throw new ArgumentNullException(nameof(recipient));
            if (handler == null) throw new ArgumentNullException(nameof(handler));

            WeakReferenceMessenger.Default.Register<AppMessage<TPayload>, string>(
                recipient,
                key,
                (_, msg) => handler(msg.Sender, msg.Payload));
        }

        public static void Subscribe<TPayload>(object recipient, string key, Action<TPayload> handler)
        {
            if (recipient == null) throw new ArgumentNullException(nameof(recipient));
            if (handler == null) throw new ArgumentNullException(nameof(handler));

            WeakReferenceMessenger.Default.Register<AppMessage<TPayload>, string>(
                recipient,
                key,
                (_, msg) => handler(msg.Payload));
        }

        public static void Send<TPayload>(string key, TPayload payload, object sender = null)
        {
            WeakReferenceMessenger.Default.Send(new AppMessage<TPayload>(sender, payload), key);
        }

        public static void Send(string key, object sender = null)
        {
            WeakReferenceMessenger.Default.Send(new AppMessage<string>(sender, string.Empty), key);
        }

        public static void Unsubscribe<TPayload>(object recipient, string key)
        {
            if (recipient == null) return;
            WeakReferenceMessenger.Default.Unregister<AppMessage<TPayload>, string>(recipient, key);
        }

        public static void UnsubscribeAll(object recipient)
        {
            if (recipient == null) return;
            WeakReferenceMessenger.Default.UnregisterAll(recipient);
        }
    }
}
