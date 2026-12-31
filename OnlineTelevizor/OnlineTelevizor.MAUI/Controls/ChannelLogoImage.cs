using System;
using System.Collections.Concurrent;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Controls;
using SkiaSharp;

namespace OnlineTelevizor.Controls
{
    /// <summary>
    /// Loads channel logos on demand and makes nearly-black logos visible on dark backgrounds.
    /// Processed PNG bytes are held in a small in-memory cache only.
    /// </summary>
    public class ChannelLogoImage : Image
    {
        private const int MaxCachedImages = 48;
        private static readonly HttpClient HttpClient = new HttpClient();
        private static readonly ConcurrentDictionary<string, byte[]> ImageCache = new ConcurrentDictionary<string, byte[]>();
        private static readonly ConcurrentQueue<string> CacheOrder = new ConcurrentQueue<string>();

        private CancellationTokenSource loadCancellation;

        public static readonly BindableProperty LogoUrlProperty = BindableProperty.Create(
            nameof(LogoUrl), typeof(string), typeof(ChannelLogoImage), default(string),
            propertyChanged: (bindable, oldValue, newValue) => ((ChannelLogoImage)bindable).LoadLogo((string)newValue));

        public string LogoUrl
        {
            get => (string)GetValue(LogoUrlProperty);
            set => SetValue(LogoUrlProperty, value);
        }

        private async void LoadLogo(string url)
        {
            loadCancellation?.Cancel();
            loadCancellation?.Dispose();
            loadCancellation = new CancellationTokenSource();
            var token = loadCancellation.Token;

            if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url, UriKind.Absolute, out var uri))
            {
                Source = null;
                return;
            }

            if (ImageCache.TryGetValue(url, out var cached))
            {
                SetBytes(cached);
                return;
            }

            // Fetch once, then use these bytes for both analysis and display.
            Source = null;

            try
            {
                var input = await HttpClient.GetByteArrayAsync(uri, token).ConfigureAwait(false);
                var output = await Task.Run(() => MakeDarkLogoVisible(input), token).ConfigureAwait(false);
                if (token.IsCancellationRequested)
                    return;

                AddToCache(url, output);
                MainThread.BeginInvokeOnMainThread(() =>
                {
                    if (!token.IsCancellationRequested && LogoUrl == url)
                        SetBytes(output);
                });
            }
            catch (OperationCanceledException)
            {
            }
            catch
            {
                // Fall back to MAUI's loader if the processing request fails.
                MainThread.BeginInvokeOnMainThread(() =>
                {
                    if (!token.IsCancellationRequested && LogoUrl == url)
                        Source = ImageSource.FromUri(uri);
                });
            }
        }

        private void SetBytes(byte[] bytes)
        {
            Source = ImageSource.FromStream(() => new MemoryStream(bytes, writable: false));
        }

        private static byte[] MakeDarkLogoVisible(byte[] encoded)
        {
            using (var bitmap = SKBitmap.Decode(encoded))
            {
                if (bitmap == null || bitmap.Width < 1 || bitmap.Height < 1)
                    return encoded;

                int visible = 0;
                int nearlyBlack = 0;
                for (int y = 0; y < bitmap.Height; y++)
                {
                    for (int x = 0; x < bitmap.Width; x++)
                    {
                        var pixel = bitmap.GetPixel(x, y);
                        if (pixel.Alpha < 24)
                            continue;

                        visible++;
                        if (pixel.Red <= 48 && pixel.Green <= 48 && pixel.Blue <= 48)
                            nearlyBlack++;
                    }
                }

                // Ignore empty/mostly transparent files and recolor only logos that are almost entirely black.
                if (visible == 0 || nearlyBlack < visible * 0.92)
                    return encoded;

                for (int y = 0; y < bitmap.Height; y++)
                {
                    for (int x = 0; x < bitmap.Width; x++)
                    {
                        var pixel = bitmap.GetPixel(x, y);
                        if (pixel.Alpha == 0)
                            continue;

                        // Preserve antialiasing by turning dark gray edge pixels into translucent white.
                        int brightness = Math.Max(pixel.Red, Math.Max(pixel.Green, pixel.Blue));
                        if (brightness <= 96)
                        {
                            byte alpha = (byte)(pixel.Alpha * (255 - brightness) / 255);
                            bitmap.SetPixel(x, y, new SKColor(255, 255, 255, alpha));
                        }
                    }
                }

                using (var image = SKImage.FromBitmap(bitmap))
                using (var data = image.Encode(SKEncodedImageFormat.Png, 100))
                    return data.ToArray();
            }
        }

        private static void AddToCache(string url, byte[] bytes)
        {
            if (ImageCache.TryAdd(url, bytes))
                CacheOrder.Enqueue(url);

            while (ImageCache.Count > MaxCachedImages && CacheOrder.TryDequeue(out var oldest))
                ImageCache.TryRemove(oldest, out _);
        }
    }
}
