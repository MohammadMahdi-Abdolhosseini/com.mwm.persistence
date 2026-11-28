using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Mwm.Persistence.Files;
using Mwm.Persistence.Json;
using Newtonsoft.Json;
using NUnit.Framework;

namespace Mwm.Persistence.Tests
{
    public sealed class JsonFileSaveStoreTests
    {
        private string root;
        private ISaveStore store;

        [SetUp]
        public void SetUp()
        {
            root = Path.Combine(Path.GetTempPath(), "mwm-persistence-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            store = new JsonSaveStore(new FileSaveDocumentStorage(root));
        }

        [TearDown]
        public void TearDown()
        {
            Directory.Delete(root, recursive: true);
        }

        [Test]
        public async Task ReadsDeckfleetLevelProgress()
        {
            File.WriteAllText(Path.Combine(root, "level_6.save"),
                "{\"level_6\":{\"stars\":3,\"completed\":true}}");

            var progress = await store.LoadAsync<LevelProgress>(new SaveAddress("level_6", "level_6"));
            Assert.That(progress.Found, Is.True);
            Assert.That(progress.Value.stars, Is.EqualTo(3));
            Assert.That(progress.Value.completed, Is.True);
        }

        [Test]
        public async Task ReadsAndUpdatesPorrangEconomyData()
        {
            const string file = "economy.save";
            File.WriteAllText(Path.Combine(root, file),
                "{\"economy\":{\"balances\":{\"ink\":45},\"fulfilledPurchases\":[\"order-1\"]}}");

            var address = new SaveAddress("economy", "economy");
            var result = await store.LoadAsync<EconomyState>(address);
            Assert.That(result.Found, Is.True);
            var state = result.Value;
            Assert.That(state.balances["ink"], Is.EqualTo(45));
            state.balances["ink"] += 5;
            await store.SaveAsync(address, state);

            var legacyReader = JsonConvert.DeserializeObject<Dictionary<string, EconomyState>>(
                File.ReadAllText(Path.Combine(root, file)));
            Assert.That(legacyReader["economy"].balances["ink"], Is.EqualTo(50));
            Assert.That(legacyReader["economy"].fulfilledPurchases, Is.EqualTo(new[] { "order-1" }));
        }

        [Test]
        public async Task DeletingOneEntryPreservesItsSiblings()
        {
            var drawing = new SaveAddress("profile", "drawing");
            var progress = new SaveAddress("profile", "progress");
            await store.SaveAsync(drawing, 10);
            await store.SaveAsync(progress, 20);

            Assert.That(await store.DeleteAsync(drawing), Is.True);
            Assert.That((await store.LoadAsync<int>(drawing)).Found, Is.False);
            var savedProgress = await store.LoadAsync<int>(progress);
            Assert.That(savedProgress.Found, Is.True);
            Assert.That(savedProgress.Value, Is.EqualTo(20));
        }

        [Test]
        public async Task DeletingTheLastEntryRemovesTheFile()
        {
            const string file = "profile.save";
            var address = new SaveAddress("profile", "drawing");
            await store.SaveAsync(address, 10);

            Assert.That(await store.DeleteAsync(address), Is.True);
            Assert.That(File.Exists(Path.Combine(root, file)), Is.False);
            Assert.That(await store.DeleteAsync(address), Is.False);
        }

        [Test]
        public async Task DistinguishesMissingEntriesFromExplicitNull()
        {
            var address = new SaveAddress("profile", "entry");
            Assert.That((await store.LoadAsync<string>(address)).Found, Is.False);
            await store.SaveAsync<string>(address, null);

            var result = await store.LoadAsync<string>(address);
            Assert.That(result.Found, Is.True);
            Assert.That(result.Value, Is.Null);
            Assert.That((await store.LoadAsync<string>(new SaveAddress("profile", "Entry"))).Found, Is.False);
        }

        [TestCase("{\"existing\":12")]
        [TestCase("{\"existing\":{")]
        [TestCase("{\"existing\":12} {}")]
        [TestCase("null")]
        public void LeavesMalformedDocumentsIntact(string content)
        {
            const string file = "profile.save";
            string path = Path.Combine(root, file);
            File.WriteAllText(path, content);

            Assert.CatchAsync<JsonException>(() => store.SaveAsync(new SaveAddress("profile", "new"), 25));
            Assert.That(File.ReadAllText(path), Is.EqualTo(content));
        }

        [Test]
        public async Task UpdatingAnotherEntryKeepsDateLikeStrings()
        {
            const string file = "profile.save";
            const string value = "2024-01-01T00:00:00.000Z";
            File.WriteAllText(Path.Combine(root, file), "{\"entry\":\"" + value + "\"}");

            await store.SaveAsync(new SaveAddress("profile", "another"), 10);

            var restored = await store.LoadAsync<string>(new SaveAddress("profile", "entry"));
            Assert.That(restored.Found, Is.True);
            Assert.That(restored.Value, Is.EqualTo(value));
        }

        [TestCase("../other.save")]
        [TestCase("sub\\other.save")]
        [TestCase("C:other.save")]
        [TestCase("profile.save.")]
        public void RejectsUnsafeCollections(string group)
        {
            Assert.ThrowsAsync<ArgumentException>(() => store.SaveAsync(new SaveAddress(group, "entry"), 10));
        }

        [Test]
        public async Task ConcurrentUpdatesThroughOneStoreKeepEachEntry()
        {
            await Task.WhenAll(Enumerable.Range(0, 16)
                .Select(index => store.SaveAsync(new SaveAddress("profile", "entry-" + index), index)));

            for (var index = 0; index < 16; index++)
            {
                var result = await store.LoadAsync<int>(new SaveAddress("profile", "entry-" + index));
                Assert.That(result.Found, Is.True);
                Assert.That(result.Value, Is.EqualTo(index));
            }

            Assert.That(Directory.GetFiles(root, "*.tmp"), Is.Empty);
        }

        [Test]
        public void CancellationBeforeSaveLeavesStorageUntouched()
        {
            Assert.CatchAsync<OperationCanceledException>(() =>
                store.SaveAsync(new SaveAddress("profile", "progress"), 25, new CancellationToken(true)));
            Assert.That(Directory.GetFiles(root), Is.Empty);
        }

        private sealed class LevelProgress
        {
            public int stars = 0;
            public bool completed = false;
        }

        private sealed class EconomyState
        {
            public Dictionary<string, int> balances = new Dictionary<string, int>();
            public List<string> fulfilledPurchases = new List<string>();
        }
    }
}
