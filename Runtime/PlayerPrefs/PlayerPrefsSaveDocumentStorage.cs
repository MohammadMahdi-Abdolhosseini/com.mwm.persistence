using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityPlayerPrefs = UnityEngine.PlayerPrefs;

namespace Mwm.Persistence.PlayerPrefs
{
    /// <summary>Stores chunked documents in a dedicated PlayerPrefs namespace. Use on Unity's main thread.</summary>
    public sealed class PlayerPrefsSaveDocumentStorage : ISaveDocumentStorage
    {
        // 1536 bytes encode to at most 2048 ASCII characters.
        private const int ChunkBytes = 1536;
        private const int MaxChunkCount = (int.MaxValue - 1) / ChunkBytes + 1;
        private const int NoActiveSlot = -1;
        private static readonly Encoding Utf8 = new UTF8Encoding(false, true);

        private readonly string keyPrefix;
        private readonly IPlayerPreferences preferences;

        public PlayerPrefsSaveDocumentStorage(string saveNamespace)
            : this(saveNamespace, new UnityPlayerPreferences())
        {
        }

        internal PlayerPrefsSaveDocumentStorage(string saveNamespace, IPlayerPreferences preferences)
        {
            if (string.IsNullOrWhiteSpace(saveNamespace))
                throw new ArgumentException("A save namespace is required.", nameof(saveNamespace));

            keyPrefix = "mwm.persistence.v1:" + EncodeKeyPart(saveNamespace) + ":";
            this.preferences = preferences ?? throw new ArgumentNullException(nameof(preferences));
        }

        public Task<string> ReadAsync(string collection, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            string prefix = GetCollectionPrefix(collection);
            int activeSlot = ReadActiveSlot(prefix + "active");
            if (activeSlot == NoActiveSlot)
                return Task.FromResult<string>(null);

            string slotPrefix = GetSlotPrefix(prefix, activeSlot);
            int chunkCount = ReadChunkCount(slotPrefix);
            if (chunkCount == 0)
                throw new InvalidDataException("The active PlayerPrefs document has no chunk count.");

            using var bytes = new MemoryStream();
            for (int index = 0; index < chunkCount; index++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                byte[] chunk = ReadChunk(slotPrefix, index);
                if (index < chunkCount - 1 && chunk.Length != ChunkBytes)
                    throw new InvalidDataException("A PlayerPrefs document chunk has an unexpected size.");

                bytes.Write(chunk, 0, chunk.Length);
            }

            return Task.FromResult(Utf8.GetString(bytes.GetBuffer(), 0, (int)bytes.Length));
        }

        public Task WriteAsync(string collection, string document, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            string prefix = GetCollectionPrefix(collection);
            if (string.IsNullOrEmpty(document))
                throw new ArgumentException("A serialized save document is required.", nameof(document));

            string activeKey = prefix + "active";
            int activeSlot = ReadActiveSlot(activeKey);
            int nextSlot = activeSlot == 0 ? 1 : 0;
            StageDocument(GetSlotPrefix(prefix, nextSlot), Utf8.GetBytes(document), cancellationToken);

            // Flush the staged slot before the pointer can expose it.
            preferences.Save();
            cancellationToken.ThrowIfCancellationRequested();
            PublishActiveSlot(activeKey, activeSlot, nextSlot);
            return Task.CompletedTask;
        }

        public Task DeleteAsync(string collection, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            string prefix = GetCollectionPrefix(collection);
            string activeKey = prefix + "active";
            int activeSlot = ReadActiveSlot(activeKey);
            string firstSlot = GetSlotPrefix(prefix, 0);
            string secondSlot = GetSlotPrefix(prefix, 1);
            int firstCount = ReadChunkCount(firstSlot);
            int secondCount = ReadChunkCount(secondSlot);

            // Commit the deletion before reclaiming the chunks needed for a failed retry.
            if (activeSlot != NoActiveSlot)
                PublishActiveSlot(activeKey, activeSlot, NoActiveSlot);

            ClearSlot(firstSlot, firstCount);
            ClearSlot(secondSlot, secondCount);
            if (firstCount != 0 || secondCount != 0)
                preferences.Save();

            return Task.CompletedTask;
        }

        private void PublishActiveSlot(string key, int previousSlot, int nextSlot)
        {
            try
            {
                SetActiveSlot(key, nextSlot);
                preferences.Save();
            }
            catch
            {
                SetActiveSlot(key, previousSlot);
                throw;
            }
        }

        private void SetActiveSlot(string key, int slot)
        {
            if (slot == NoActiveSlot)
                preferences.DeleteKey(key);
            else
                preferences.SetInt(key, slot);
        }

        private void StageDocument(string slotPrefix, byte[] bytes, CancellationToken cancellationToken)
        {
            int previousCount = ReadChunkCount(slotPrefix);
            int count = (bytes.Length - 1) / ChunkBytes + 1;
            string countKey = slotPrefix + "count";

            // Record the possible extent so a retry can clean up after interrupted staging.
            preferences.SetInt(countKey, Math.Max(previousCount, count));
            for (int index = 0; index < count; index++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                int offset = index * ChunkBytes;
                int length = Math.Min(ChunkBytes, bytes.Length - offset);
                preferences.SetString(GetChunkKey(slotPrefix, index), Convert.ToBase64String(bytes, offset, length));
            }

            for (int index = count; index < previousCount; index++)
                preferences.DeleteKey(GetChunkKey(slotPrefix, index));

            preferences.SetInt(countKey, count);
        }

        private byte[] ReadChunk(string slotPrefix, int index)
        {
            string chunk = preferences.GetString(GetChunkKey(slotPrefix, index));
            if (string.IsNullOrEmpty(chunk) || chunk.Length > ChunkBytes / 3 * 4)
                throw new InvalidDataException("A PlayerPrefs document chunk is missing or has an invalid length.");

            try
            {
                return Convert.FromBase64String(chunk);
            }
            catch (FormatException error)
            {
                throw new InvalidDataException("A PlayerPrefs document chunk is not valid Base64.", error);
            }
        }

        private int ReadActiveSlot(string key)
        {
            if (!preferences.HasKey(key))
                return NoActiveSlot;

            int slot = preferences.GetInt(key, NoActiveSlot);
            if (slot != 0 && slot != 1)
                throw new InvalidDataException("The PlayerPrefs document has an invalid active slot.");

            return slot;
        }

        private int ReadChunkCount(string slotPrefix)
        {
            string key = slotPrefix + "count";
            if (!preferences.HasKey(key))
                return 0;

            int count = preferences.GetInt(key, 0);
            if (count < 1 || count > MaxChunkCount)
                throw new InvalidDataException("The PlayerPrefs document has an invalid chunk count.");

            return count;
        }

        private void ClearSlot(string slotPrefix, int count)
        {
            for (int index = 0; index < count; index++)
                preferences.DeleteKey(GetChunkKey(slotPrefix, index));

            preferences.DeleteKey(slotPrefix + "count");
        }

        private string GetCollectionPrefix(string collection)
        {
            if (string.IsNullOrWhiteSpace(collection))
                throw new ArgumentException("A save collection is required.", nameof(collection));

            return keyPrefix + EncodeKeyPart(collection) + ":";
        }

        private static string GetSlotPrefix(string prefix, int slot) =>
            prefix + (slot == 0 ? "slot0:" : "slot1:");

        private static string GetChunkKey(string slotPrefix, int index) =>
            slotPrefix + "chunk:" + index.ToString(System.Globalization.CultureInfo.InvariantCulture);

        private static string EncodeKeyPart(string value) => Convert.ToBase64String(Utf8.GetBytes(value));

        private sealed class UnityPlayerPreferences : IPlayerPreferences
        {
            public bool HasKey(string key) => UnityPlayerPrefs.HasKey(key);
            public string GetString(string key) => UnityPlayerPrefs.GetString(key, "");
            public int GetInt(string key, int fallback) => UnityPlayerPrefs.GetInt(key, fallback);
            public void SetString(string key, string value) => UnityPlayerPrefs.SetString(key, value);
            public void SetInt(string key, int value) => UnityPlayerPrefs.SetInt(key, value);
            public void DeleteKey(string key) => UnityPlayerPrefs.DeleteKey(key);
            public void Save() => UnityPlayerPrefs.Save();
        }
    }
}
