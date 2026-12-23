using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CyberSnap.Models;

namespace CyberSnap.Services;

internal static class SensitiveSettingsProtection
{
    private const string ProtectedPrefix = "dpapi:v1:";
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("CyberSnap.Settings.Secrets.v1");

    public static AppSettings ProtectForStorage(AppSettings settings, JsonSerializerOptions options)
    {
        var copy = Clone(settings, options);
        Transform(copy, Protect);
        return copy;
    }

    public static AppSettings RedactForExport(AppSettings settings, JsonSerializerOptions options)
    {
        var copy = Clone(settings, options);
        Transform(copy, Redact);
        return copy;
    }

    public static void Unprotect(AppSettings settings)
        => Transform(settings, Unprotect);

    internal static void KeepCurrentSecrets(AppSettings target, AppSettings current)
    {
        target.GoogleTranslateApiKey = current.GoogleTranslateApiKey;
        target.UploadImgurClientId = current.UploadImgurClientId;
        target.UploadImgBBApiKey = current.UploadImgBBApiKey;
        target.UploadCyberGemsApiKey = current.UploadCyberGemsApiKey;
        target.UploadWebhookBearerToken = current.UploadWebhookBearerToken;
        target.UploadCustomPassword = current.UploadCustomPassword;
        target.UploadSftpPrivateKeyPassphrase = current.UploadSftpPrivateKeyPassphrase;
        target.UploadS3AccessKey = current.UploadS3AccessKey;
        target.UploadS3SecretKey = current.UploadS3SecretKey;
        target.UploadS3SessionToken = current.UploadS3SessionToken;
    }

    internal static string Redact(string value)
        => "";

    private static AppSettings Clone(AppSettings settings, JsonSerializerOptions options)
        => JsonSerializer.Deserialize<AppSettings>(
               JsonSerializer.Serialize(settings, options),
               options)
           ?? new AppSettings();

    private static void Transform(AppSettings settings, Func<string, string> transform)
    {
        settings.GoogleTranslateApiKey = TransformNullable(settings.GoogleTranslateApiKey, transform);
        settings.UploadImgurClientId = TransformNullable(settings.UploadImgurClientId, transform);
        settings.UploadImgBBApiKey = TransformNullable(settings.UploadImgBBApiKey, transform);
        settings.UploadCyberGemsApiKey = TransformNullable(settings.UploadCyberGemsApiKey, transform);
        settings.UploadWebhookBearerToken = TransformNullable(settings.UploadWebhookBearerToken, transform);
        settings.UploadCustomPassword = TransformNullable(settings.UploadCustomPassword, transform);
        settings.UploadSftpPrivateKeyPassphrase = TransformNullable(settings.UploadSftpPrivateKeyPassphrase, transform);
        settings.UploadS3AccessKey = TransformNullable(settings.UploadS3AccessKey, transform);
        settings.UploadS3SecretKey = TransformNullable(settings.UploadS3SecretKey, transform);
        settings.UploadS3SessionToken = TransformNullable(settings.UploadS3SessionToken, transform);
    }

    private static string? TransformNullable(string? value, Func<string, string> transform)
        => value is null ? null : transform(value);

    private static string Protect(string value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.StartsWith(ProtectedPrefix, StringComparison.Ordinal))
            return value;

        // Fail closed: a DPAPI failure must not leave the secret in plaintext
        // on disk. Throwing aborts the save, so the previous protected file
        // stays intact instead of being overwritten with a readable secret.
        var protectedBytes = ProtectedData.Protect(
            Encoding.UTF8.GetBytes(value),
            Entropy,
            DataProtectionScope.CurrentUser);
        return ProtectedPrefix + Convert.ToBase64String(protectedBytes);
    }

    private static string Unprotect(string value)
    {
        if (string.IsNullOrWhiteSpace(value) || !value.StartsWith(ProtectedPrefix, StringComparison.Ordinal))
            return value;

        try
        {
            var payload = Convert.FromBase64String(value[ProtectedPrefix.Length..]);
            var bytes = ProtectedData.Unprotect(payload, Entropy, DataProtectionScope.CurrentUser);
            return Encoding.UTF8.GetString(bytes);
        }
        catch
        {
            // A stored dpapi:v1: value is a ciphertext, never plaintext. If it
            // cannot be decrypted, drop it instead of returning the blob as if
            // it were the secret; the user re-enters the secret on next save.
            return "";
        }
    }
}
