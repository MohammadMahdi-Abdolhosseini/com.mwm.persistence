using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Mwm.Economy;
using Mwm.LevelProgression;
using Mwm.Persistence;
using Mwm.Persistence.Files;
using Mwm.Persistence.Json;

internal static class ProfileRecoveryScenario
{
    private static readonly SaveAddress AttemptAddress = new SaveAddress("profile", "attempt");
    private static readonly SaveAddress ProgressAddress = new SaveAddress("profile", "progress");
    private static readonly SaveAddress LedgerAddress = new SaveAddress("profile", "ledger");

    internal static async Task RunAsync(Func<Func<string, Task>, Task> withProfile)
    {
        foreach (bool afterCommit in new[] { false, true })
        for (int boundary = 1; boundary <= 4; boundary++)
        {
            int interruption = boundary;
            await withProfile(async path =>
            {
                using (var storage = RecoverableFileSaveDocumentStorage.Create(path, "profile"))
                {
                    var store = new JsonSaveStore(storage);
                    var progress = await OpenProgress(store, "42", "7");
                    var ledger = await CurrencyLedger.OpenAsync(store, LedgerAddress);
                    int writes = 0;
                    storage.CommitCheckpoint = step =>
                    {
                        if (step == (afterCommit ? "after-publication" : "before-publication") &&
                            ++writes == interruption) throw new IOException("Interrupted profile command.");
                    };
                    try
                    {
                        await store.SaveAsync(AttemptAddress, new Attempt
                        {
                            Pending = true, LevelId = "42", CatalogVersion = "42,7", ContentRevision = "revision-1",
                            UnlockIds = new[] { "7" }, GrantId = "result-42", CurrencyId = "coin", Amount = 5
                        });
                        await Reconcile(store, progress, ledger);
                        throw new InvalidOperationException("The selected interruption did not run.");
                    }
                    catch (IOException) { }
                }

                bool committedAttempt = interruption != 1 || afterCommit;
                using (var storage = RecoverableFileSaveDocumentStorage.Open(path, "profile"))
                {
                    var store = new JsonSaveStore(storage);
                    var progress = await OpenProgress(store, "7");
                    var ledger = await CurrencyLedger.OpenAsync(store, LedgerAddress);
                    await Reconcile(store, progress, ledger);
                    await Reconcile(store, progress, ledger);
                    Check(progress.GetProgress("42").Completed == committedAttempt);
                    Check(!progress.GetProgress("7").Completed);
                    Check(ledger.GetBalance("coin") == (committedAttempt ? 5 : 0));
                    if (committedAttempt) Check(await ledger.TrySpendAsync("coin", 2));
                }
                using (var storage = RecoverableFileSaveDocumentStorage.Open(path, "profile"))
                {
                    var ledger = await CurrencyLedger.OpenAsync(new JsonSaveStore(storage), LedgerAddress);
                    Check(ledger.GetBalance("coin") == (committedAttempt ? 3 : 0));
                }
            });
        }

        await withProfile(async path =>
        {
            byte[] stale;
            using (var storage = RecoverableFileSaveDocumentStorage.Create(path, "profile"))
            {
                var store = new JsonSaveStore(storage);
                var progress = await OpenProgress(store, "42", "7");
                var ledger = await CurrencyLedger.OpenAsync(store, LedgerAddress);
                var receipt = new Attempt
                {
                    Pending = true, LevelId = "42", CatalogVersion = "42,7", ContentRevision = "missing",
                    UnlockIds = new[] { "7" }, GrantId = "result-42", CurrencyId = "coin", Amount = 5
                };
                await store.SaveAsync(AttemptAddress, receipt);
                try
                {
                    await Reconcile(store, progress, ledger);
                    throw new Exception("Unavailable pinned content must block reconciliation.");
                }
                catch (InvalidDataException) { }
                Check(!progress.GetProgress("42").Completed && ledger.GetBalance("coin") == 0);
                Check((await store.LoadAsync<Attempt>(AttemptAddress)).Value.Pending);
                receipt.ContentRevision = "revision-1";
                await store.SaveAsync(AttemptAddress, receipt);
                stale = File.ReadAllBytes(Directory.GetFiles(path, "*.profile").First());
                await Reconcile(store, progress, ledger);
            }
            var replicas = Directory.GetFiles(path, "*.profile").OrderBy(file => file, StringComparer.Ordinal).ToArray();
            File.WriteAllBytes(replicas[0], stale);
            using (var storage = RecoverableFileSaveDocumentStorage.Open(path, "profile"))
            {
                var store = new JsonSaveStore(storage);
                Check(!(await store.LoadAsync<Attempt>(AttemptAddress)).Value.Pending);
                var ledger = await CurrencyLedger.OpenAsync(store, LedgerAddress);
                Check(ledger.GetBalance("coin") == 5);
            }
            File.WriteAllBytes(replicas[1], stale);
            try
            {
                using var storage = RecoverableFileSaveDocumentStorage.Open(path, "profile");
                throw new Exception("Stale profile replicas must not replace the acknowledged commit.");
            }
            catch (SaveRecoveryRequiredException) { }
        });
    }

    private static async Task<KeyedLevelProgressionService> OpenProgress(ISaveStore store, params string[] ids)
    {
        var catalog = new KeyedLevelCatalog(string.Join(",", ids), ids, (_, _) => Array.Empty<string>());
        var progress = new KeyedLevelProgressionService(store, ProgressAddress, catalog);
        await progress.LoadAsync();
        return progress;
    }

    private static async Task Reconcile(ISaveStore store, KeyedLevelProgressionService progress, CurrencyLedger ledger)
    {
        var read = await store.LoadAsync<Attempt>(AttemptAddress);
        if (!read.Found || !read.Value.Pending) return;
        var receipt = read.Value;
        if (receipt.ContentRevision != "revision-1" || receipt.CatalogVersion != "42,7")
            throw new InvalidDataException("Pinned campaign content is unavailable.");
        await progress.ApplyCommittedCompletionAsync(receipt.LevelId, -1, receipt.UnlockIds);
        await ledger.GrantOnceAsync(receipt.GrantId, (receipt.CurrencyId, receipt.Amount));
        receipt.Pending = false;
        await store.SaveAsync(AttemptAddress, receipt);
    }

    private static void Check(bool success)
    {
        if (!success) throw new Exception("Profile reconciliation assertion failed.");
    }

    private sealed class Attempt
    {
        public Attempt() { }
        public bool Pending { get; set; }
        public string LevelId { get; set; }
        public string CatalogVersion { get; set; }
        public string ContentRevision { get; set; }
        public string[] UnlockIds { get; set; }
        public string GrantId { get; set; }
        public string CurrencyId { get; set; }
        public int Amount { get; set; }
    }
}
