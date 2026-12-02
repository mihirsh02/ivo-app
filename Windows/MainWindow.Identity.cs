using System.Windows;
using System.Windows.Controls;

namespace Ivo;

public partial class MainWindow
{
    void DrawIdentity()
    {
        var ready = Store.EncryptOn && Store.DataKey is { Length: 32 };
        IdentityCreateButton.IsEnabled = ready && S.IdentityAccount is null;
        IdentityRotateButton.IsEnabled = ready && S.IdentityAccount is not null;
        IdentityStatus.Text = !ready
            ? "Set up and unlock the app lock before creating an identity. This ensures the private signing key is encrypted at rest."
            : S.IdentityAccount is null
                ? "No identity exists on this device yet. Creating one stores a random account id and signing-key fingerprint."
                : $"Account created {S.IdentityAccount.CreatedUtc.ToLocalTime():g}. Private key is encrypted at rest.";
        IdentityFingerprint.Text = S.IdentityAccount?.Fingerprint ?? "";
        IdentityDeviceList.Children.Clear();
        if (S.IdentityDevices.Count == 0)
        {
            var empty = new TextBlock { Text = "No paired devices.", FontSize = 12 };
            empty.SetResourceReference(TextBlock.ForegroundProperty, "Dim"); IdentityDeviceList.Children.Add(empty); return;
        }
        foreach (var device in S.IdentityDevices.OrderBy(d => d.DeviceId, StringComparer.OrdinalIgnoreCase))
        {
            var label = new TextBlock { Text = $"{device.DeviceId} · {device.Fingerprint[..Math.Min(16, device.Fingerprint.Length)]}… · {(device.Revoked ? "Revoked" : "Trusted")}",
                VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
            var row = new DockPanel { Margin = new Thickness(0, 4, 0, 4) };
            if (!device.Revoked)
            {
                var revoke = new Button { Content = "Revoke", Padding = new Thickness(8, 3, 8, 3), Margin = new Thickness(10, 0, 0, 0) };
                revoke.Click += (_, _) =>
                {
                    var registry = new IdentityDeviceRegistry();
                    foreach (var item in S.IdentityDevices) registry.Restore(item);
                    if (registry.Revoke(device.DeviceId, DateTimeOffset.UtcNow))
                    { S.IdentityDevices = registry.Devices.ToList(); SaveSettings(); DrawIdentity(); }
                };
                DockPanel.SetDock(revoke, Dock.Right); row.Children.Add(revoke);
            }
            label.SetResourceReference(TextBlock.ForegroundProperty, "Fg"); row.Children.Add(label); IdentityDeviceList.Children.Add(row);
        }
    }

    void IdentityCreate_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            using var authority = IdentityVault.OpenOrCreateAuthority();
            S.IdentityAccount = new(Guid.NewGuid().ToString("N"), authority.Fingerprint, DateTimeOffset.UtcNow);
            SaveSettings(); Store.Audit("Identity account created"); DrawIdentity();
        }
        catch (Exception ex) { _ = Notice("Identity not created", ex.Message); }
    }

    void IdentityRotate_Click(object sender, RoutedEventArgs e)
    {
        if (MessageBox.Show("Rotating the identity key changes its fingerprint. Previously paired devices will need to verify the new fingerprint and pair again. Continue?",
            "Rotate identity key", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        try
        {
            IdentityVault.RotateAuthorityKey();
            using var authority = IdentityVault.OpenOrCreateAuthority();
            S.IdentityAccount = S.IdentityAccount! with { Fingerprint = authority.Fingerprint };
            S.IdentityDevices = S.IdentityDevices.Select(d => d with { Revoked = true }).ToList();
            SaveSettings(); DrawIdentity();
        }
        catch (Exception ex) { _ = Notice("Identity key not rotated", ex.Message); }
    }
}
