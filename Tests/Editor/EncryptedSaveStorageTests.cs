using System;
using System.IO;
using System.Security.Cryptography;
using System.Threading.Tasks;
using Mwm.Persistence.Encryption;
using Mwm.Persistence.Files;
using Mwm.Persistence.Json;
using Mwm.Persistence.PlayerPrefs;
using NUnit.Framework;

namespace Mwm.Persistence.Tests
{
    public sealed class EncryptedSaveStorageTests
    {
        [Test]
        public async Task EncryptedDocumentsCanMoveFromFilesToChunkedPlayerPrefs()
        {
            var storage = new PlayerPrefsSaveDocumentStorage("mwm-encrypted-test-" + Guid.NewGuid().ToString("N"));
            var cipher = new AesCbcHmacSaveDocumentCipher(new byte[32]);
            var store = new JsonSaveStore(new EncryptedSaveDocumentStorage(storage, cipher));
            var address = new SaveAddress("profile", "notes");
            string value = new string('x', 5000);
            string path = Path.Combine(Path.GetTempPath(), "mwm-transfer-" + Guid.NewGuid().ToString("N"));
            try
            {
                var files = new FileSaveDocumentStorage(path);
                var fileStore = new JsonSaveStore(new EncryptedSaveDocumentStorage(files, cipher));
                await fileStore.SaveAsync(address, value);
                string document = await files.ReadAsync("profile", default);
                Assert.That(document.Contains(value), Is.False);
                await storage.WriteAsync("profile", document, default);
                Assert.That((await store.LoadAsync<string>(address)).Value, Is.EqualTo(value));
            }
            finally
            {
                await storage.DeleteAsync("profile", default);
                if (Directory.Exists(path))
                    Directory.Delete(path, recursive: true);
            }
        }

        [Test]
        public async Task SharedGameKeyCanOpenCopiedSaves()
        {
            string path = Path.Combine(Path.GetTempPath(), "mwm-crypto-" + Guid.NewGuid().ToString("N"));
            string destination = Path.Combine(path, "destination");
            Directory.CreateDirectory(destination);
            var address = new SaveAddress("profile", "progress");
            var key = new byte[32];
            RandomNumberGenerator.Fill(key);
            try
            {
                var first = CreateStore(path, key);
                await first.SaveAsync(address, "keep this private 🚀");
                string file = Path.Combine(path, "profile.save");
                Assert.That(File.ReadAllText(file).Contains("keep this private"), Is.False);
                File.Copy(file, Path.Combine(destination, "profile.save"));
                var second = CreateStore(destination, key);
                Assert.That((await second.LoadAsync<string>(address)).Value, Is.EqualTo("keep this private 🚀"));
                Assert.That(await second.DeleteAsync(address), Is.True);
            }
            finally
            {
                Directory.Delete(path, recursive: true);
            }
        }

        [Test]
        public async Task RejectsPlaintextWrongKeysTamperingAndCollectionSwaps()
        {
            var cipher = new AesCbcHmacSaveDocumentCipher(new byte[32]);
            string document = await cipher.EncryptAsync("profile", "秘密", default);
            Assert.That(await cipher.EncryptAsync("profile", "秘密", default) == document, Is.False);
            Assert.CatchAsync<CryptographicException>(() => cipher.DecryptAsync("profile", "{}", default));
            Assert.CatchAsync<CryptographicException>(() => cipher.DecryptAsync("other", document, default));

            byte[] different = new byte[32];
            different[0] = 1;
            var wrong = new AesCbcHmacSaveDocumentCipher(different);
            Assert.CatchAsync<CryptographicException>(() => wrong.DecryptAsync("profile", document, default));

            int payload = document.IndexOf(':') + 1;
            string tampered = document.Substring(0, payload) + (document[payload] == 'A' ? "B" : "A")
                + document.Substring(payload + 1);
            Assert.CatchAsync<CryptographicException>(() => cipher.DecryptAsync("profile", tampered, default));
        }

        private static ISaveStore CreateStore(string path, byte[] key) =>
            new JsonSaveStore(new EncryptedSaveDocumentStorage(new FileSaveDocumentStorage(path),
                new AesCbcHmacSaveDocumentCipher(key)));
    }
}
