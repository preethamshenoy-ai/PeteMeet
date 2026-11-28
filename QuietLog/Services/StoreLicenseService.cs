using System;
using System.Threading.Tasks;
using Windows.Services.Store;

namespace QuietLog.Services;

public sealed class StoreLicenseService
{
    // Replace with your 12-character Durable Add-On Store ID from Microsoft Partner Center
    private const string StoreProAddonId = "9NXXXXXXXXXX";
    private StoreContext? _storeContext;

    private StoreContext GetStoreContext() => _storeContext ??= StoreContext.GetDefault();

    public async Task<bool> IsProUnlockedAsync()
    {
        try
        {
            var license = await GetStoreContext().GetAppLicenseAsync();
            foreach (var addOn in license.AddOnLicenses)
            {
                if (addOn.Value.SkuStoreId.StartsWith(StoreProAddonId, StringComparison.OrdinalIgnoreCase)
                    && addOn.Value.IsActive)
                {
                    return true;
                }
            }
        }
        catch
        {
            // Local unpackaged debug run fallback
        }
        return false;
    }

    public async Task<bool> PurchaseProAsync(IntPtr windowHandle)
    {
        var context = GetStoreContext();
        WinRT.Interop.InitializeWithWindow.Initialize(context, windowHandle);
        var result = await context.RequestPurchaseAsync(StoreProAddonId);
        return result.Status is StorePurchaseStatus.Succeeded or StorePurchaseStatus.AlreadyPurchased;
    }
}
