using System.Security.Cryptography;
using System.Text;

namespace SecureProxy.Api.Services;

// Decrypts AES-GCM payloads. Wrong tags never return plaintext.
public static class AesGcmDecryptor
{
    public const int NonceSize = 12;
    public const int TagSize = 16;

    public static string? Decrypt(byte[] key, string base64, out string error)
    {
        error = "Invalid encrypted payload.";
        byte[] blob;
        try
        {
            blob = Convert.FromBase64String(base64);
        }
        catch (FormatException)
        {
            return null;
        }

        if (blob.Length < NonceSize + TagSize + 1)
        {
            return null;
        }

        var nonce = blob[..NonceSize];
        var tag = blob[^TagSize..];
        var ciphertext = blob[NonceSize..^TagSize];
        var plaintext = new byte[ciphertext.Length];

        try
        {
            using var aes = new AesGcm(key, TagSize);
            aes.Decrypt(nonce, ciphertext, tag, plaintext);
        }
        catch (AuthenticationTagMismatchException)
        {
            return null;
        }
        catch (CryptographicException)
        {
            return null;
        }

        error = "";
        return Encoding.UTF8.GetString(plaintext);
    }
}
