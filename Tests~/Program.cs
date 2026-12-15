using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Mwm.Persistence;
using Mwm.Persistence.Files;

foreach (string checkpoint in new[] { "before-first-copy", "between-copies", "before-publication", "after-publication" })
{
    await WithProfile(async path =>
    {
        using (var storage = RecoverableFileSaveDocumentStorage.Create(path, "profile"))
        {
            await storage.WriteAsync("profile", "old", default);
            storage.CommitCheckpoint = name =>
            {
                if (name == checkpoint) throw new IOException("Injected interruption.");
            };
            await Throws<IOException>(() => storage.WriteAsync("profile", "new", default));
            if (checkpoint == "after-publication")
                await Throws<SaveRecoveryRequiredException>(() => storage.DeleteAsync("profile", default));
        }
        using var reopened = RecoverableFileSaveDocumentStorage.Open(path, "profile");
        Check(await reopened.ReadAsync("profile", default) == (checkpoint == "after-publication" ? "new" : "old"));
    });
}

await WithProfile(async path =>
{
    await Throws<SaveRecoveryRequiredException>(() => Task.FromResult(RecoverableFileSaveDocumentStorage.Open(path, "profile")));
    using (var storage = RecoverableFileSaveDocumentStorage.Create(path, "profile"))
    {
        await Throws<IOException>(() => Task.FromResult(RecoverableFileSaveDocumentStorage.Open(path, "profile")));
        await storage.WriteAsync("profile", "original", default);
        await storage.WriteAsync("profile", "committed", default);
        var replicas = Directory.GetFiles(path, "*.profile");
        Check(replicas.Length == 2);
        var firstCopy = replicas.Single(file => file.EndsWith(".0.profile", StringComparison.Ordinal));
        using (var inaccessible = new FileStream(firstCopy, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            Check(await storage.ReadAsync("profile", default) == "committed");
        File.WriteAllText(firstCopy, "damaged");
        Check(await storage.ReadAsync("profile", default) == "committed");
        using var cancel = new CancellationTokenSource();
        storage.CommitCheckpoint = name => { if (name == "before-publication") cancel.Cancel(); };
        await Throws<OperationCanceledException>(() => storage.WriteAsync("profile", "cancelled", cancel.Token));
    }
    using (var reopened = RecoverableFileSaveDocumentStorage.Open(path, "profile"))
    {
        Check(await reopened.ReadAsync("profile", default) == "committed");
        Check(Directory.GetFiles(path, "*.profile").Any(file => File.ReadAllText(file) == "damaged"));
        await reopened.DeleteAsync("profile", default);
    }
    using (var empty = RecoverableFileSaveDocumentStorage.Open(path, "profile"))
        Check(await empty.ReadAsync("profile", default) == null);
    File.WriteAllText(Path.Combine(path, "profile.commit"), "bad commit");
    await Throws<SaveRecoveryRequiredException>(() => Task.FromResult(RecoverableFileSaveDocumentStorage.Open(path, "profile")));
    await Throws<IOException>(() => Task.FromResult(RecoverableFileSaveDocumentStorage.Create(path, "profile")));
});

await WithProfile(async path =>
{
    using (var storage = RecoverableFileSaveDocumentStorage.Create(path, "profile"))
        await storage.WriteAsync("profile", "latest", default);
    string abandoned = Path.Combine(path, Guid.NewGuid().ToString("N"));
    File.WriteAllText(abandoned + ".intent", "");
    File.WriteAllText(abandoned + ".0.profile", "uncommitted");
    File.WriteAllText(abandoned + ".stage", "uncommitted commit record");
    using (var storage = RecoverableFileSaveDocumentStorage.Open(path, "profile"))
        Check(await storage.ReadAsync("profile", default) == "latest");
    Check(!File.Exists(abandoned + ".intent") && !File.Exists(abandoned + ".0.profile") && !File.Exists(abandoned + ".stage"));
    foreach (var file in Directory.GetFiles(path, "*.profile")) File.WriteAllText(file, "stale!");
    await Throws<SaveRecoveryRequiredException>(() => Task.FromResult(RecoverableFileSaveDocumentStorage.Open(path, "profile")));
});

await ProfileRecoveryScenario.RunAsync(WithProfile);
Console.WriteLine("Recovery and profile reconciliation checks passed.");

static void Check(bool success)
{
    if (!success) throw new Exception("Recovery assertion failed.");
}

static async Task Throws<T>(Func<Task> operation) where T : Exception
{
    try { await operation(); }
    catch (T) { return; }
    throw new Exception("Expected " + typeof(T).Name);
}

static async Task WithProfile(Func<string, Task> scenario)
{
    var parent = Directory.CreateTempSubdirectory("mwm-recovery-");
    try { await scenario(Path.Combine(parent.FullName, "profile")); }
    finally { parent.Delete(recursive: true); }
}
