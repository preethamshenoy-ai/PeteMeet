using System;
using System.Reflection;
using System.Threading.Tasks;
using Windows.Services.Store;

namespace QuietLog.Services;

public sealed class StoreLicenseService
{
    private static readonly string? StoreProAddonId = typeof(StoreLicenseService).Assembly
        .GetCustomAttributes<AssemblyMetadataAttribute>()
        .FirstOrDefault(attribute => attribute.Key == "QuietLogProStoreId")?.Value;
    private StoreContext? _storeContext;

    public bool IsConfigured => !string.IsNullOrWhiteSpace(StoreProAddonId);

    private StoreContext GetStoreContext(IntPtr windowHandle)
    {
        if (_storeContext != null) return _storeContext;
        var context = StoreContext.GetDefault();
        WinRT.Interop.InitializeWithWindow.Initialize(context, windowHandle);
        return _storeContext = context;
    }

    public async Task<bool> IsProUnlockedAsync(IntPtr windowHandle)
    {
        if (!IsConfigured) return false;
        try
        {
            var license = await GetStoreContext(windowHandle).GetAppLicenseAsync();
            foreach (var addOn in license.AddOnLicenses)
            {
                if (string.Equals(addOn.Value.SkuStoreId.Split('/')[0], StoreProAddonId, StringComparison.OrdinalIgnoreCase)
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
        if (!IsConfigured) return false;
        var result = await GetStoreContext(windowHandle).RequestPurchaseAsync(StoreProAddonId!);
        if (result.ExtendedError != null) throw result.ExtendedError;
        return result.Status is StorePurchaseStatus.Succeeded or StorePurchaseStatus.AlreadyPurchased;
    }
}
