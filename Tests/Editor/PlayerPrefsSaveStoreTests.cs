using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Mwm.Persistence.Json;
using Mwm.Persistence.PlayerPrefs;
using NUnit.Framework;

namespace Mwm.Persistence.Tests
{
    public sealed class PlayerPrefsSaveStoreTests
    {
        private static readonly SaveAddress Progress = new SaveAddress("profile", "progress");

        [Test]
        public async Task PublicAdapterRoundTripsThroughUnityPlayerPrefs()
        {
            string saveNamespace = "mwm-test-" + Guid.NewGuid().ToString("N");
            var writer = new JsonSaveStore(new PlayerPrefsSaveDocumentStorage(saveNamespace));
            var reader = new JsonSaveStore(new PlayerPrefsSaveDocumentStorage(saveNamespace));
            try
            {
                await writer.SaveAsync(Progress, "live");
                var result = await reader.LoadAsync<string>(Progress);
                Assert.That(result.Found, Is.True);
                Assert.That(result.Value, Is.EqualTo("live"));
            }
            finally
            {
                await writer.DeleteAsync(Progress);
            }
        }

        [Test]
        public async Task RoundTripsMultichunkUnicodeAndPrunesOldSlotTails()
        {
            var preferences = new MemoryPreferences();
            var store = CreateStore(preferences);
            var longValue = string.Concat(Enumerable.Repeat("حفظ🚀", 1200));

            await store.SaveAsync(Progress, longValue);
            Assert.That((await CreateStore(preferences).LoadAsync<string>(Progress)).Value, Is.EqualTo(longValue));
            Assert.That(preferences.Values.Count, Is.GreaterThan(4));
            await store.SaveAsync(Progress, "short");
            await store.SaveAsync(Progress, "shorter");

            Assert.That((await store.LoadAsync<string>(Progress)).Value, Is.EqualTo("shorter"));
            Assert.That(preferences.Values.Count, Is.EqualTo(5));
        }

        [Test]
        public async Task FailedStagingKeepsThePreviousSaveAndCanBeRetried()
        {
            var preferences = new MemoryPreferences();
            var store = CreateStore(preferences);
            await store.SaveAsync(Progress, "previous");
            preferences.StringWritesBeforeFailure = 1;

            Assert.ThrowsAsync<IOException>(() => store.SaveAsync(Progress, new string('a', 9000)));
            Assert.That((await CreateStore(preferences).LoadAsync<string>(Progress)).Value, Is.EqualTo("previous"));
            preferences.StringWritesBeforeFailure = int.MaxValue;
            await store.SaveAsync(Progress, "retry");

            Assert.That((await store.LoadAsync<string>(Progress)).Value, Is.EqualTo("retry"));
            Assert.That(preferences.Values.Count, Is.EqualTo(5));
        }

        [Test]
        public async Task FailedPublicationRestoresThePreviousActiveSlot()
        {
            var preferences = new MemoryPreferences();
            var store = CreateStore(preferences);
            await store.SaveAsync(Progress, "previous");
            preferences.SavesBeforeFailure = 1;

            Assert.ThrowsAsync<IOException>(() => store.SaveAsync(Progress, "unpublished"));
            Assert.That((await store.LoadAsync<string>(Progress)).Value, Is.EqualTo("previous"));
        }

        [Test]
        public async Task MissingChunkSurfacesAnError()
        {
            var preferences = new MemoryPreferences();
            var store = CreateStore(preferences);
            await store.SaveAsync(Progress, new string('a', 9000));
            var chunk = preferences.Values.Keys.Single(key => key.EndsWith(":chunk:1", StringComparison.Ordinal));
            preferences.DeleteKey(chunk);

            Assert.ThrowsAsync<InvalidDataException>(() => store.LoadAsync<string>(Progress));
            Assert.ThrowsAsync<InvalidDataException>(() => store.SaveAsync(Progress, "replacement"));
        }

        [Test]
        public async Task FailedDeletionPublicationLeavesTheSaveAvailableForRetry()
        {
            var preferences = new MemoryPreferences();
            var store = CreateStore(preferences);
            await store.SaveAsync(Progress, "previous");
            preferences.SavesBeforeFailure = 0;

            Assert.ThrowsAsync<IOException>(() => store.DeleteAsync(Progress));
            Assert.That((await store.LoadAsync<string>(Progress)).Value, Is.EqualTo("previous"));

            preferences.SavesBeforeFailure = int.MaxValue;
            Assert.That(await store.DeleteAsync(Progress), Is.True);
            Assert.That(preferences.Values, Is.Empty);
        }

        [Test]
        public async Task DeletionPreservesSiblingEntriesAndOtherNamespaces()
        {
            var preferences = new MemoryPreferences();
            var store = CreateStore(preferences);
            var other = CreateStore(preferences, "other");
            var settings = new SaveAddress("profile", "settings");
            preferences.SetString("unrelated-setting", "keep");
            await store.SaveAsync(Progress, 3);
            await store.SaveAsync<string>(settings, null);
            Assert.That((await other.LoadAsync<int>(Progress)).Found, Is.False);
            await other.SaveAsync(Progress, 5);

            Assert.That(await store.DeleteAsync(Progress), Is.True);
            var remaining = await store.LoadAsync<string>(settings);
            Assert.That(remaining.Found, Is.True);
            Assert.That(remaining.Value, Is.Null);

            Assert.That(await store.DeleteAsync(settings), Is.True);
            Assert.That(await store.DeleteAsync(settings), Is.False);
            Assert.That((await other.LoadAsync<int>(Progress)).Value, Is.EqualTo(5));
            Assert.That(preferences.GetString("unrelated-setting"), Is.EqualTo("keep"));
            Assert.That(preferences.Values.Count, Is.EqualTo(4));
        }

        private static ISaveStore CreateStore(MemoryPreferences preferences, string saveNamespace = "test") =>
            new JsonSaveStore(new PlayerPrefsSaveDocumentStorage(saveNamespace, preferences));

        private sealed class MemoryPreferences : IPlayerPreferences
        {
            public Dictionary<string, object> Values { get; } = new Dictionary<string, object>();
            public int StringWritesBeforeFailure { get; set; } = int.MaxValue;
            public int SavesBeforeFailure { get; set; } = int.MaxValue;

            public bool HasKey(string key) => Values.ContainsKey(key);
            public string GetString(string key) => Values.TryGetValue(key, out var value) ? value as string : null;
            public int GetInt(string key, int fallback) =>
                Values.TryGetValue(key, out var value) && value is int number ? number : fallback;

            public void SetString(string key, string value)
            {
                if (StringWritesBeforeFailure-- == 0)
                    throw new IOException("Simulated failure while staging a chunk.");

                Assert.That(value.Length > 2048, Is.False);
                Values[key] = value;
            }

            public void SetInt(string key, int value) => Values[key] = value;
            public void DeleteKey(string key) => Values.Remove(key);

            public void Save()
            {
                if (SavesBeforeFailure-- == 0)
                    throw new IOException("Simulated failure while flushing PlayerPrefs.");
            }
        }
    }
}
