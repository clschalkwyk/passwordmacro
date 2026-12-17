using System.Windows;
using System.Windows.Interop;
using Windows.Security.Credentials.UI;

namespace PasswordMacro.Services;

internal static class WindowsHello
{
    private static bool _pending;

    public static async Task<bool> VerifyAsync(Window owner, string action)
    {
        if (_pending || !owner.IsActive)
            return false;

        _pending = true;
        var content = (UIElement)owner.Content;
        content.IsEnabled = false;
        try
        {
            var availability = await UserConsentVerifier.CheckAvailabilityAsync();
            if (availability != UserConsentVerifierAvailability.Available)
                throw new InvalidOperationException($"Windows Hello is unavailable ({availability}). Check Windows sign-in options and try again.");
            if (!owner.IsActive || !owner.IsVisible)
                return false;

            var handle = new WindowInteropHelper(owner).Handle;
            var result = await UserConsentVerifierInterop.RequestVerificationForWindowAsync(handle, action);
            if (result == UserConsentVerificationResult.Canceled || !owner.IsVisible)
                return false;
            if (result != UserConsentVerificationResult.Verified)
                throw new InvalidOperationException($"Windows Hello verification failed ({result}).");
            return true;
        }
        finally
        {
            content.IsEnabled = true;
            _pending = false;
        }
    }
}
