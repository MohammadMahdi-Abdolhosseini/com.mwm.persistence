# Adapter Injection

Add `PersistenceBootstrap` to an active GameObject. Choose **Player Prefs** or **Files** in the Inspector before entering Play Mode. From a game component's `Start` or a later entry point, get `bootstrap.Progress` and use the same calls for either backend.

```csharp
LevelProgressRepository progress = bootstrap.Progress;
await progress.SaveAsync(6, new LevelProgress { Stars = 3, Completed = true });
LevelProgress saved = await progress.LoadAsync(6);
await progress.ResetAsync(6);
```

`PersistenceBootstrap` creates the chosen document adapter and passes a shared `ISaveStore` into the same plain C# consumer. Each backend stores its own progress. Choose an unused `SaveNamespace` in the sample for an empty save space, including when switching back to a previously used backend. `ResetAsync` deletes one level from the selected store.

## Inject save encryption

Use these alternatives in your game's bootstrap. Supply the same random 32-byte `gameKey` across installations that should be able to exchange saves.

```csharp
// Plaintext debug files
var debug = new LevelProgressRepository(SaveStoreConfiguration.Files(saveDirectory));

// The same cipher and key work with either storage adapter.
var cipher = new AesCbcHmacSaveDocumentCipher(gameKey);
var encryptedFiles = new LevelProgressRepository(SaveStoreConfiguration.Files(saveDirectory, cipher));
var encryptedPrefs = new LevelProgressRepository(SaveStoreConfiguration.PlayerPrefs("my-game", cipher));
```

Import `Mwm.Persistence.Encryption` for the cipher classes. Each factory selects a separate directory or preference namespace for plaintext and encrypted saves.
