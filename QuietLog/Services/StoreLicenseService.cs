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
        var license = await GetStoreContext(windowHandle).GetAppLicenseAsync();
        foreach (var addOn in license.AddOnLicenses.Values)
        {
            if (addOn.IsActive && string.Equals(addOn.SkuStoreId.Split('/')[0], StoreProAddonId, StringComparison.OrdinalIgnoreCase))
                return true;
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
