using Microsoft.Maui.Controls;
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

        private Page GetActivePage()
        {
            return DialogPage ?? Application.Current?.Windows.FirstOrDefault()?.Page;
        }

        public async Task<bool> Confirm(string message, string title = "Potvrzení")
        {
            var dp = GetActivePage();
            return await dp.DisplayAlertAsync(title, message, "Ano", "Ne");
        }

        public async Task ConfirmSingleButton(string message, string title = "Potvrzení", string btnOK = "OK")
        {
            var dp = GetActivePage();
            await dp.DisplayAlertAsync(title, message, btnOK);
        }

        public async Task Information(string message, string title = "Informace")
        {
            var dp = GetActivePage();
            await dp.DisplayAlertAsync(title, message, "OK");
        }

        public async Task<string> Select(List<string> options, string title = "Výběr", string cancel = "Zpět")
        {
            var dp = GetActivePage();
            return await dp.DisplayActionSheetAsync(title, cancel, null, options.ToArray());
        }
    }
}
