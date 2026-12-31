using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Controls;
using OnlineTelevizor.Resources.Strings;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace OnlineTelevizor.Services
{
    public class DialogService : IDialogService
    {
        public DialogService(Page page = null)
        {
            DialogPage = page;
        }

        public Page DialogPage { get; set; }

        private async Task<Page> GetReadyPageAsync()
        {
            return await MainThread.InvokeOnMainThreadAsync(async () =>
            {
                var dp = DialogPage ?? Application.Current?.Windows.FirstOrDefault()?.Page;
                if (dp == null)
                    return null;

                if (!dp.IsLoaded)
                {
                    var tcs = new TaskCompletionSource<bool>();
                    void OnLoaded(object sender, EventArgs e)
                    {
                        dp.Loaded -= OnLoaded;
                        tcs.TrySetResult(true);
                    }

                    dp.Loaded += OnLoaded;
                    if (dp.IsLoaded)
                    {
                        dp.Loaded -= OnLoaded;
                        tcs.TrySetResult(true);
                    }

                    await tcs.Task;
                }

                return dp;
            });
        }

        public async Task<bool> Confirm(string message, string title = null)
        {
            var dp = await GetReadyPageAsync();
            if (dp == null)
                return false;

            return await dp.DisplayAlertAsync(title ?? AppResources.DialogConfirmTitle, message, AppResources.CommonYes, AppResources.CommonNo);
        }

        public async Task ConfirmSingleButton(string message, string title = null, string btnOK = null)
        {
            var dp = await GetReadyPageAsync();
            if (dp == null)
                return;

            await dp.DisplayAlertAsync(title ?? AppResources.DialogConfirmTitle, message, btnOK ?? AppResources.CommonOK);
        }

        public async Task Information(string message, string title = null)
        {
            var dp = await GetReadyPageAsync();
            if (dp == null)
                return;

            await dp.DisplayAlertAsync(title ?? AppResources.DialogInfoTitle, message, AppResources.CommonOK);
        }

        public async Task<string> Select(List<string> options, string title = null, string cancel = null)
        {
            var dp = await GetReadyPageAsync();
            if (dp == null)
                return cancel ?? AppResources.CommonCancel;

            return await dp.DisplayActionSheetAsync(title ?? AppResources.DialogSelectTitle, cancel ?? AppResources.CommonCancel, null, options.ToArray());
        }

        public async Task<string> Prompt(string message, string title = null, string placeholder = null, string initialValue = "", Microsoft.Maui.Keyboard keyboard = null)
        {
            var dp = await GetReadyPageAsync();
            if (dp == null)
                return null;

            return await dp.DisplayPromptAsync(
                title ?? AppResources.DialogSelectTitle,
                message,
                AppResources.CommonOK,
                AppResources.CommonCancel,
                placeholder,
                -1,
                keyboard,
                initialValue);
        }
    }
}
