using CommunityToolkit.Mvvm.Messaging.Messages;
using Microsoft.Maui.Graphics;

namespace OnlineTelevizor.Messages
{
    public enum VideoGestureType
    {
        LeftSwipe,
        RightSwipe,
        Click,
        DoubleClick,
        RightClick
    }

    public class VideoGestureMessage : ValueChangedMessage<VideoGestureType>
    {
        public VideoGestureMessage(VideoGestureType value) : base(value)
        {
        }
    }

    public class ChangedVideoPositionMessage : ValueChangedMessage<Rect?>
    {
        public ChangedVideoPositionMessage(Rect? value) : base(value)
        {
        }
    }

    public class ChangedVideoVisibilityMessage : ValueChangedMessage<bool>
    {
        public ChangedVideoVisibilityMessage(bool value) : base(value)
        {
        }
    }
}
