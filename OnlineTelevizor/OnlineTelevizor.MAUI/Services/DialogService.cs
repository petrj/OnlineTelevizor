using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Controls;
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

        public async Task<bool> Confirm(string message, string title = "Potvrzení")
        {
            var dp = await GetReadyPageAsync();
            if (dp == null)
                return false;

            return await dp.DisplayAlertAsync(title, message, "Ano", "Ne");
        }

        public async Task ConfirmSingleButton(string message, string title = "Potvrzení", string btnOK = "OK")
        {
            var dp = await GetReadyPageAsync();
            if (dp == null)
                return;

            await dp.DisplayAlertAsync(title, message, btnOK);
        }

        public async Task Information(string message, string title = "Informace")
        {
            var dp = await GetReadyPageAsync();
            if (dp == null)
                return;

            await dp.DisplayAlertAsync(title, message, "OK");
        }

        public async Task<string> Select(List<string> options, string title = "Výběr", string cancel = "Zpět")
        {
            var dp = await GetReadyPageAsync();
            if (dp == null)
                return cancel;

            return await dp.DisplayActionSheetAsync(title, cancel, null, options.ToArray());
        }
    }
}
