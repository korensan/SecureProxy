using System.Security.Cryptography;
using System.Text;
using SecureProxy.Api.Services;

namespace SecureProxy.Api.Tests;

public static class AesTestHelper
{
    public static readonly byte[] Key = Convert.FromBase64String(
        "AQIDBAUGBwgJCgsMDQ4PEBESExQVFhcYGRobHB0eHyA=");

    public static string Encrypt(string plaintext)
    {
        var nonce = new byte[AesGcmDecryptor.NonceSize];
        RandomNumberGenerator.Fill(nonce);

        var plaintextBytes = Encoding.UTF8.GetBytes(plaintext);
        var ciphertext = new byte[plaintextBytes.Length];
        var tag = new byte[AesGcmDecryptor.TagSize];

        using var aes = new AesGcm(Key, AesGcmDecryptor.TagSize);
        aes.Encrypt(nonce, plaintextBytes, ciphertext, tag);

        var blob = new byte[nonce.Length + ciphertext.Length + tag.Length];
        nonce.CopyTo(blob, 0);
        ciphertext.CopyTo(blob, nonce.Length);
        tag.CopyTo(blob, nonce.Length + ciphertext.Length);
        return Convert.ToBase64String(blob);
    }
}
