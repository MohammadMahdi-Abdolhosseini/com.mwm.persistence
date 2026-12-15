# MWM Persistence

An asynchronous save API with file and chunked PlayerPrefs storage. The package targets Unity 6.0. Install it from disk by selecting this directory's `package.json` in Package Manager, then import **Adapter Injection** from the package's Samples tab.

To install the public release, choose **Install package from git URL** in Unity Package Manager and enter:

```text
https://github.com/MohammadMahdi-Abdolhosseini/com.mwm.persistence.git#v0.1.3
```

This package is available under the [MIT License](LICENSE.md).

## Choose an adapter at bootstrap

```csharp
using System.IO;
using Mwm.Persistence;
using Mwm.Persistence.Files;
using Mwm.Persistence.Json;
using Mwm.Persistence.Samples;
using Mwm.Persistence.PlayerPrefs;
using UnityEngine;

// Select one storage implementation per game save namespace.
ISaveDocumentStorage storage = new PlayerPrefsSaveDocumentStorage("my-game-v1");
// ISaveDocumentStorage storage = new FileSaveDocumentStorage(
//     Path.Combine(Application.persistentDataPath, "my-game-v1"));

ISaveStore saves = new JsonSaveStore(storage);
var progress = new LevelProgressRepository(saves);
await progress.SaveAsync(6, new LevelProgress { Stars = 3, Completed = true });
LevelProgress loaded = await progress.LoadAsync(6);
```

The [sample bootstrap](Samples~/AdapterInjection/PersistenceBootstrap.cs) selects either adapter in the Inspector and injects the same [level progress consumer](Samples~/AdapterInjection/LevelProgressRepository.cs). The consumer depends on `ISaveStore`. A future cloud adapter can implement this interface using its own storage and serialization. It can also implement `ISaveDocumentStorage` to reuse the keyed JSON format.

Game systems with their own assembly definition reference `Mwm.Persistence`. The bootstrap also references `Mwm.Persistence.Json` and the assemblies for the adapters it constructs. Use one `JsonSaveStore` instance per directory or PlayerPrefs namespace and pass it to the systems that share that data. The instance serializes updates so writes to sibling entries cannot overwrite one another.

## Address and read a save

A `SaveAddress` combines a logical collection such as `profile` with an entry key such as `progress`. Use simple lowercase collection names such as `level_6` for portability. Entry keys are case-sensitive. `SaveAsync` adds or replaces one entry. `LoadAsync` returns a result with `Found` and `Value` so the game can distinguish a missing entry from a stored default or null. `DeleteAsync` removes one entry and returns whether it existed. Each operation accepts cancellation.

Malformed data, incompatible payloads, and storage failures surface as exceptions. A malformed document is kept for recovery. Save DTOs using JSON reflection may need preservation settings on IL2CPP targets.

## Switch backends or start fresh

Change the adapter at bootstrap. Files and PlayerPrefs have separate data. Choose an unused directory or namespace for an empty save space, including when returning to a previously used backend. The sample's `ResetAsync` deletes a specific level from the selected adapter. An existing file save can still be loaded directly when the game points the file adapter at its original directory and uses the file's base name as the collection.

## Storage behavior

- **Files** store one `<collection>.save` per collection under the supplied directory. The existing keyed JSON envelope is preserved. New writes stage a temporary file in the same directory before replacing the live file. The adapter uses file I/O and worker threads, so verify those capabilities on the target platform.
- **PlayerPrefs** stores compact JSON in UTF-8 chunks encoded as Base64 values of at most 2 KB. It flushes a staged set of chunks before publishing it, retains the previous set in a second slot, and trims excess chunks when reusing that slot. Use it from Unity's main thread. Unity documents a 1 MB total PlayerPrefs limit on Web. Chunking bounds individual values and adds keys, encoding, and flush work. Performance depends on the target and payload. [Unity PlayerPrefs platforms](https://docs.unity.com/en-us/engine/6000.0/script-reference/unityengine/playerprefs) · [Unity SetString guidance](https://docs.unity.com/en-us/engine/6000.0/script-reference/unityengine/playerprefs/setstring)

## Optional encryption

### Recoverable profile files

Use `RecoverableFileSaveDocumentStorage` for one complete profile collection. Call `Create` only during
explicit profile creation in a dedicated directory. Use `Open` for existing profiles. Keep its file
lease alive until the game stops using the profile.

```csharp
using var storage = RecoverableFileSaveDocumentStorage.Open(profileDirectory, "profile");
ISaveStore saves = new JsonSaveStore(storage);
```

Assign attempt and pending receipt to one key, progression to another, and the ledger to another
within this collection. Share one store and serialize game commands. Each write commits two copies
of the entire collection under one commit record. A damaged copy is retained, and the adapter can
read the other copy when it verifies against that record. If the record or both copies cannot be
verified, surface `SaveRecoveryRequiredException` and block profile mutations. After an ambiguous
publish, dispose the session, reopen the adapter and rebuild the game services from persisted state.
Validate the deserialized profile and reconcile pending receipts before opening gameplay. Keep
corrupt profile files and never recreate the profile as a recovery action.

The adapter verifies byte integrity. For encryption, wrap it in `EncryptedSaveDocumentStorage`
before constructing the JSON store. Run `dotnet run --project Tests~/Recovery.Tests.csproj` from
the package root. The harness uses the .NET SDK's Newtonsoft.Json assembly and verifies interruption
boundaries on the Windows filesystem. Mobile runtime and power-loss behavior are unverified.

### Encryption composition

Wrap either document adapter in `EncryptedSaveDocumentStorage` and pass it to `JsonSaveStore`. Use the raw file adapter for readable debug JSON. Give plaintext and encrypted builds separate directories or PlayerPrefs namespaces. Encrypted storage rejects plaintext, and changing modes starts with the selected storage location.

The game supplies one stable, random 32-byte key to `AesCbcHmacSaveDocumentCipher` for all its targets. Installations using the same key and collection name can read the same encrypted document across storage adapters. A key distributed with the game can be extracted from the build. Verify the cipher in each Unity player target before release.

The [injection examples](Samples~/AdapterInjection/README.md) show both modes with the same gameplay consumer. The shared-key cipher uses RFC 7518 A128CBC-HS256. Saves created by the earlier browser-key prototype require that prototype and its original key. [RFC 7518](https://www.rfc-editor.org/rfc/rfc7518.html#section-5.2.3)

## Verify

Run `Mwm.Persistence.Editor.Tests` in the Unity Test Runner's Edit Mode. For a disk or Git dependency, add `com.mwm.persistence` to the consuming project's `testables` array and enable Unity Test Framework. Verify storage and serialization on the actual build target. [Unity package tests](https://docs.unity.com/en-us/engine/6000.0/manual/packages-list/cus-pkg-development/cus-tests)

## Adoption guide

Distinguish a missing save with `Found` before applying defaults. Share one `JsonSaveStore` per storage namespace and verify existing saves before changing adapters or encryption settings.

See the [package skill](.agents/skills/mwm-persistence/SKILL.md) for implementation, migration, and verification guidance.
