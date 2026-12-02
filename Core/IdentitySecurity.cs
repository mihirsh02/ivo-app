using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.IO;

namespace Ivo;

public sealed record AccountIdentity(string AccountId, string Fingerprint, DateTimeOffset CreatedUtc);
public sealed record DeviceIdentity(string DeviceId, string AccountId, string Fingerprint, DateTimeOffset CreatedUtc, bool Revoked = false);
public sealed record RecoveryMetadata(string AccountId, DateTimeOffset CreatedUtc, int Version);
public sealed record SecurityAuditEvent(string Event, string Subject, DateTimeOffset AtUtc, bool Succeeded);

public sealed class IdentityDeviceRegistry
{
    readonly Dictionary<string, DeviceIdentity> devices = new(StringComparer.Ordinal);
    readonly List<SecurityAuditEvent> audit = [];
    public IReadOnlyCollection<DeviceIdentity> Devices => devices.Values.ToArray();
    public IReadOnlyList<SecurityAuditEvent> Audit => audit.ToArray();

    internal void Restore(DeviceIdentity device) => devices[device.DeviceId] = device;

    public bool Register(DeviceIdentity device, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(device.DeviceId) || string.IsNullOrWhiteSpace(device.Fingerprint) || devices.ContainsKey(device.DeviceId))
        { audit.Add(new("device.register", device.DeviceId, now, false)); return false; }
        devices.Add(device.DeviceId, device with { Revoked = false });
        audit.Add(new("device.register", device.DeviceId, now, true));
        Store.Audit($"Identity device registered: {device.DeviceId}");
        return true;
    }

    public bool Revoke(string deviceId, DateTimeOffset now)
    {
        if (!devices.TryGetValue(deviceId, out var device) || device.Revoked)
        { audit.Add(new("device.revoke", deviceId, now, false)); return false; }
        devices[deviceId] = device with { Revoked = true };
        audit.Add(new("device.revoke", deviceId, now, true));
        Store.Audit($"Identity device revoked: {deviceId}");
        return true;
    }

    public bool IsTrusted(string deviceId) => devices.TryGetValue(deviceId, out var device) && !device.Revoked;
}

public static class IdentityVault
{
    static string KeyPath => Path.Combine(Store.Dir, "identity-authority.enc");
    static string DevicesPath => Path.Combine(Store.Dir, "identity-devices.enc");

    public static PairingAuthority OpenOrCreateAuthority()
    {
        RequireUnlockedEncryption();
        Directory.CreateDirectory(Store.Dir);
        if (File.Exists(KeyPath))
        {
            var encoded = Crypto.OpenBytes(Store.DataKey!, File.ReadAllBytes(KeyPath));
            var key = ECDsa.Create();
            key.ImportPkcs8PrivateKey(encoded, out _);
            CryptographicOperations.ZeroMemory(encoded);
            return new PairingAuthority(key);
        }
        using var created = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        SaveKey(created.ExportPkcs8PrivateKey());
        var authority = ECDsa.Create(); authority.ImportPkcs8PrivateKey(created.ExportPkcs8PrivateKey(), out _);
        return new PairingAuthority(authority);
    }

    public static string RotateAuthorityKey()
    {
        RequireUnlockedEncryption();
        var previous = File.Exists(KeyPath) ? OpenOrCreateAuthority() : null;
        var oldFingerprint = previous?.Fingerprint ?? "";
        previous?.Dispose();
        using var replacement = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        SaveKey(replacement.ExportPkcs8PrivateKey());
        Store.Audit("Identity authority key rotated; previous fingerprint " + oldFingerprint);
        return oldFingerprint;
    }

    public static IdentityDeviceRegistry LoadDevices()
    {
        RequireUnlockedEncryption();
        var registry = new IdentityDeviceRegistry();
        if (!File.Exists(DevicesPath)) return registry;
        try
        {
            var json = Encoding.UTF8.GetString(Crypto.OpenBytes(Store.DataKey!, File.ReadAllBytes(DevicesPath)));
            foreach (var device in JsonSerializer.Deserialize<List<DeviceIdentity>>(json) ?? []) registry.Restore(device);
            return registry;
        }
        catch (Exception e) when (e is CryptographicException or JsonException or FormatException)
        { Store.Audit("Identity device registry could not be opened"); return registry; }
    }

    public static void SaveDevices(IdentityDeviceRegistry registry)
    {
        RequireUnlockedEncryption();
        var cipher = Crypto.SealBytes(Store.DataKey!, Encoding.UTF8.GetBytes(JsonSerializer.Serialize(registry.Devices)));
        WriteAtomic(DevicesPath, cipher);
    }

    static void SaveKey(byte[] privateKey)
    {
        try { WriteAtomic(KeyPath, Crypto.SealBytes(Store.DataKey!, privateKey)); }
        finally { CryptographicOperations.ZeroMemory(privateKey); }
    }

    static void WriteAtomic(string path, byte[] bytes)
    {
        Directory.CreateDirectory(Store.Dir);
        var temp = path + ".tmp";
        File.WriteAllBytes(temp, bytes);
        File.Move(temp, path, true);
    }

    static void RequireUnlockedEncryption()
    {
        if (!Store.EncryptOn || Store.DataKey is not { Length: 32 })
            throw new InvalidOperationException("Set up and unlock Ivo's app lock before using the identity vault.");
    }
}

public sealed class PairingAuthority : IDisposable
{
    readonly ECDsa signingKey;
    readonly HashSet<string> usedNonces = new(StringComparer.Ordinal);
    readonly object gate = new();

    public PairingAuthority(ECDsa? signingKey = null) => this.signingKey = signingKey ?? ECDsa.Create(ECCurve.NamedCurves.nistP256);
    public string Fingerprint => FingerprintOf(signingKey.ExportSubjectPublicKeyInfo());

    public bool Approve(string request, DateTimeOffset now, out string approval)
    {
        approval = "";
        if (string.IsNullOrWhiteSpace(request) || request.Length > 64 * 1024) return false;
        try
        {
            var requestEnvelope = JsonSerializer.Deserialize<PairingRequest>(Encoding.UTF8.GetString(Convert.FromBase64String(request)));
            var payload = requestEnvelope is null ? null : JsonSerializer.Deserialize<PairingPayload>(requestEnvelope.Payload);
            if (requestEnvelope is null || payload is null || payload.ExpiresUtc <= now || string.IsNullOrWhiteSpace(payload.Nonce) ||
                payload.ExpiresUtc - now > TimeSpan.FromMinutes(15)) return false;
            using var deviceKey = ECDsa.Create();
            deviceKey.ImportSubjectPublicKeyInfo(Convert.FromBase64String(payload.DevicePublicKey), out _);
            if (!deviceKey.VerifyData(Encoding.UTF8.GetBytes(requestEnvelope.Payload), Convert.FromBase64String(requestEnvelope.Signature), HashAlgorithmName.SHA256)) return false;
            lock (gate) if (!usedNonces.Add(payload.Nonce)) return false;
            var signed = new SignedPairing(request, Convert.ToBase64String(signingKey.SignData(Encoding.UTF8.GetBytes(request), HashAlgorithmName.SHA256)), Convert.ToBase64String(signingKey.ExportSubjectPublicKeyInfo()));
            approval = Convert.ToBase64String(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(signed)));
            return true;
        }
        catch (FormatException) { return false; }
        catch (JsonException) { return false; }
        catch (CryptographicException) { return false; }
    }

    static string FingerprintOf(byte[] key) => Convert.ToHexString(SHA256.HashData(key)).ToLowerInvariant();
    public void Dispose() => signingKey.Dispose();
    sealed record PairingPayload(string DeviceId, string Nonce, DateTimeOffset ExpiresUtc, string DevicePublicKey);
    sealed record PairingRequest(string Payload, string Signature);
    sealed record SignedPairing(string Request, string Signature, string AuthorityPublicKey);
}

public sealed class PairingClient : IDisposable
{
    readonly ECDsa deviceKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    public string Fingerprint => Convert.ToHexString(SHA256.HashData(deviceKey.ExportSubjectPublicKeyInfo())).ToLowerInvariant();

    public string CreateRequest(string deviceId, TimeSpan lifetime, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(deviceId) || lifetime <= TimeSpan.Zero || lifetime > TimeSpan.FromMinutes(15))
            throw new ArgumentOutOfRangeException(nameof(lifetime));
        var data = new PairingPayload(deviceId, Convert.ToHexString(RandomNumberGenerator.GetBytes(16)), now.Add(lifetime),
            Convert.ToBase64String(deviceKey.ExportSubjectPublicKeyInfo()));
        var json = JsonSerializer.Serialize(data);
        var signed = new PairingRequest(json, Convert.ToBase64String(deviceKey.SignData(Encoding.UTF8.GetBytes(json), HashAlgorithmName.SHA256)));
        return Convert.ToBase64String(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(signed)));
    }

    public bool VerifyApproval(string approval, string trustedAuthorityFingerprint, DateTimeOffset now, out DeviceIdentity? device)
    {
        device = null;
        if (string.IsNullOrWhiteSpace(approval) || approval.Length > 128 * 1024 || string.IsNullOrWhiteSpace(trustedAuthorityFingerprint)) return false;
        try
        {
            var signed = JsonSerializer.Deserialize<SignedPairing>(Encoding.UTF8.GetString(Convert.FromBase64String(approval)));
            var payload = signed is null ? null : JsonSerializer.Deserialize<PairingRequest>(Encoding.UTF8.GetString(Convert.FromBase64String(signed.Request)));
            var details = payload is null ? null : JsonSerializer.Deserialize<PairingPayload>(payload.Payload);
            if (signed is null || payload is null || details is null || details.ExpiresUtc <= now) return false;
            var authorityPublicKey = Convert.FromBase64String(signed.AuthorityPublicKey);
            if (!FingerprintFor(authorityPublicKey).Equals(trustedAuthorityFingerprint, StringComparison.OrdinalIgnoreCase) ||
                !FingerprintFor(deviceKey.ExportSubjectPublicKeyInfo()).Equals(FingerprintFor(Convert.FromBase64String(details.DevicePublicKey)), StringComparison.OrdinalIgnoreCase)) return false;
            using var key = ECDsa.Create();
            key.ImportSubjectPublicKeyInfo(authorityPublicKey, out _);
            if (!key.VerifyData(Encoding.UTF8.GetBytes(signed.Request), Convert.FromBase64String(signed.Signature), HashAlgorithmName.SHA256) ||
                !deviceKey.VerifyData(Encoding.UTF8.GetBytes(payload.Payload), Convert.FromBase64String(payload.Signature), HashAlgorithmName.SHA256)) return false;
            device = new(details.DeviceId, "pending-account", FingerprintFor(deviceKey.ExportSubjectPublicKeyInfo()), now);
            return true;
        }
        catch (Exception e) when (e is FormatException or JsonException or CryptographicException) { return false; }
    }

    static string FingerprintFor(byte[] key) => Convert.ToHexString(SHA256.HashData(key)).ToLowerInvariant();
    public void Dispose() => deviceKey.Dispose();
    sealed record PairingPayload(string DeviceId, string Nonce, DateTimeOffset ExpiresUtc, string DevicePublicKey);
    sealed record PairingRequest(string Payload, string Signature);
    sealed record SignedPairing(string Request, string Signature, string AuthorityPublicKey);
}
