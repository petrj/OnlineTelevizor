using LoggerService;
using Microsoft.Maui.ApplicationModel;
using OnlineTelevizor.Models;
using OnlineTelevizor.Resources.Strings;
using OnlineTelevizor.Services;
using Plugin.InAppBilling;
using System;
using System.Threading.Tasks;

namespace OnlineTelevizor.ViewModels
{
    public class AboutPageViewModel : BaseViewModel
    {
        public AboutPageViewModel(ILoggingService loggingService, IOnlineTelevizorConfiguration config, IDialogService dialogService)
            : base(loggingService, config, dialogService)
        {
        }

        public string AppVersionText => $"{AppResources.AboutVersion}: {AppInfo.Current.VersionString}";

        public async Task<bool> Donate(string productId = "donation.2027.1")
        {
            _loggingService.Info($"Donate {productId}");

            IInAppBilling billing = null;
            try
            {
                if (!CrossInAppBilling.IsSupported)
                {
                    _loggingService.Info("Billing system is not supported on this device");
                    AppMessenger.Send(BaseViewModel.MSG_ToastMessage, AppResources.BillingNotSupported, this);
                    return false;
                }

                billing = CrossInAppBilling.Current;

                var connected = await billing.ConnectAsync();
                if (!connected)
                {
                    _loggingService.Info("Connection to billing failed");
                    AppMessenger.Send(BaseViewModel.MSG_ToastMessage, AppResources.BillingConnectionFailed, this);
                    return false;
                }

                // Trigger purchase flow
                var purchase = await billing.PurchaseAsync(productId, ItemType.InAppPurchase);

                if (purchase == null)
                {
                    _loggingService.Info("User canceled billing or error");
                    AppMessenger.Send(BaseViewModel.MSG_ToastMessage, AppResources.BillingConnectionFailed, this);
                    return false;
                }

                if (purchase.State == PurchaseState.Purchased)
                {
                    // Completed purchase -> Consume it so user can donate again
                    await billing.ConsumePurchaseAsync(productId, purchase.PurchaseToken);

                    _loggingService.Info("Billing OK");
                    AppMessenger.Send(BaseViewModel.MSG_ToastMessage, AppResources.BillingThankYou, this);
                    return true;
                }
                else if (purchase.State == PurchaseState.PaymentPending)
                {
                    _loggingService.Info("Pending");
                    AppMessenger.Send(BaseViewModel.MSG_ToastMessage, AppResources.BillingPaymentPending, this);
                    return false;
                }
                else
                {
                    return false;
                }
            }
            catch (InAppBillingPurchaseException pex)
            {
                if (pex.PurchaseError == PurchaseError.UserCancelled)
                {
                    _loggingService.Info("Payment cancelled");
                    return false;
                }

                _loggingService.Error(pex, "In-app billing purchase error");
                AppMessenger.Send(BaseViewModel.MSG_ToastMessage, pex.Message, this);
                return false;
            }
            catch (Exception ex)
            {
                _loggingService.Error(ex, "Donate error");
                AppMessenger.Send(BaseViewModel.MSG_ToastMessage, ex.Message, this);
                return false;
            }
            finally
            {
                if (billing != null)
                {
                    await billing.DisconnectAsync();
                }
            }
        }
    }
}
