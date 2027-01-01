using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;


namespace OnlineTelevizor.Services
{
    public interface IDialogService
    {
        Page DialogPage { get; set; }

        Task<bool> Confirm(string message, string title = null);
        Task Information(string message, string title = null);
        Task ConfirmSingleButton(string message, string title = null, string btnOK = null);
        Task<string> Select(List<string> options, string title = null, string cancel = null);
        Task<string> Prompt(string message, string title = null, string placeholder = null, string initialValue = "", Microsoft.Maui.Keyboard keyboard = null);
    }
}
