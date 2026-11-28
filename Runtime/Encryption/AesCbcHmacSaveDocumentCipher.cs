using System;
using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Mwm.Persistence.Encryption
{
    /// <summary>Uses RFC 7518 A128CBC-HS256 with a game-supplied 32-byte random key.</summary>
    public sealed class AesCbcHmacSaveDocumentCipher : ISaveDocumentCipher
    {
        private const string Prefix = "mwm.enc.cbc-hmac.v1:";
        private const int BlockSize = 16;
        private const int TagSize = 16;
        private static readonly Encoding Utf8 = new UTF8Encoding(false, true);
        private readonly byte[] macKey;
        private readonly byte[] encryptionKey;

        public AesCbcHmacSaveDocumentCipher(byte[] key)
        {
            if (key == null || key.Length != 32)
                throw new ArgumentException("A 32-byte random key is required.", nameof(key));

            macKey = key.AsSpan(0, 16).ToArray();
            encryptionKey = key.AsSpan(16, 16).ToArray();
        }

        public Task<string> EncryptAsync(string collection, string document, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            byte[] associatedData = GetAssociatedData(collection);
            using var aes = CreateAes();
            aes.GenerateIV();
            byte[] iv = aes.IV;
            byte[] plaintext = Utf8.GetBytes(document);
            try
            {
                using var encryptor = aes.CreateEncryptor();
                byte[] ciphertext = encryptor.TransformFinalBlock(plaintext, 0, plaintext.Length);
                var envelope = new byte[BlockSize + ciphertext.Length + TagSize];
                iv.CopyTo(envelope, 0);
                ciphertext.CopyTo(envelope, BlockSize);
                ComputeTag(associatedData, envelope.AsSpan(0, envelope.Length - TagSize))
                    .AsSpan(0, TagSize).CopyTo(envelope.AsSpan(envelope.Length - TagSize));
                return Task.FromResult(Prefix + Convert.ToBase64String(envelope));
            }
            finally
            {
                CryptographicOperations.ZeroMemory(plaintext);
            }
        }

        public Task<string> DecryptAsync(string collection, string document, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            byte[] associatedData = GetAssociatedData(collection);
            if (document == null || !document.StartsWith(Prefix, StringComparison.Ordinal))
                throw new CryptographicException("Expected an encrypted save document.");

            byte[] envelope;
            try
            {
                envelope = Convert.FromBase64String(document.Substring(Prefix.Length));
            }
            catch (FormatException error)
            {
                throw new CryptographicException("Invalid encrypted save document.", error);
            }

            int authenticatedLength = envelope.Length - TagSize;
            int ciphertextLength = authenticatedLength - BlockSize;
            if (ciphertextLength <= 0 || ciphertextLength % BlockSize != 0)
                throw new CryptographicException("Invalid encrypted save document.");

            byte[] expectedTag = ComputeTag(associatedData, envelope.AsSpan(0, authenticatedLength));
            if (!CryptographicOperations.FixedTimeEquals(expectedTag.AsSpan(0, TagSize),
                    envelope.AsSpan(authenticatedLength, TagSize)))
                throw new CryptographicException("Save authentication failed.");

            using var aes = CreateAes();
            aes.IV = envelope.AsSpan(0, BlockSize).ToArray();
            using var decryptor = aes.CreateDecryptor();
            byte[] plaintext = decryptor.TransformFinalBlock(envelope, BlockSize, ciphertextLength);
            try
            {
                return Task.FromResult(Utf8.GetString(plaintext));
            }
            finally
            {
                CryptographicOperations.ZeroMemory(plaintext);
            }
        }

        private byte[] ComputeTag(byte[] associatedData, ReadOnlySpan<byte> ivAndCiphertext)
        {
            var macData = new byte[associatedData.Length + ivAndCiphertext.Length + sizeof(ulong)];
            associatedData.CopyTo(macData, 0);
            ivAndCiphertext.CopyTo(macData.AsSpan(associatedData.Length));
            BinaryPrimitives.WriteUInt64BigEndian(macData.AsSpan(macData.Length - sizeof(ulong)),
                (ulong)associatedData.Length * 8);
            using var hmac = new HMACSHA256(macKey);
            return hmac.ComputeHash(macData);
        }

        private Aes CreateAes()
        {
            var aes = Aes.Create();
            aes.Key = encryptionKey;
            aes.Mode = CipherMode.CBC;
            aes.Padding = PaddingMode.PKCS7;
            return aes;
        }

        private static byte[] GetAssociatedData(string collection) =>
            Utf8.GetBytes(Prefix + (collection ?? throw new ArgumentNullException(nameof(collection))));
    }
}
