# Changelog

## [0.1.4] - 2026-12-15

- Add an opt-in file adapter with replicated profile commits, verification, and explicit recovery failure.

## [0.1.3] - 2026-12-05

- Update the README and package adoption skill.

## [0.1.2] - 2026-11-29

- Add the package adoption skill and update the integration guidance.

## [0.1.1]

- Named the sample save values and storage suffixes while preserving existing document names, keys, and storage paths.
- Declared the Editor test assembly's Newtonsoft.Json reference explicitly.

## [0.1.0] - 2026-11-28

- Added a typed persistence contract and JSON filesystem adapter.
- Kept the keyed JSON format and adopted temporary-file replacement for writes.
- Fixed per-key deletion to preserve other entries in the same file.
- Introduced the asynchronous `ISaveStore` contract and storage-neutral save addresses.
- Added chunked PlayerPrefs storage and an importable sample for selecting either backend at the game's bootstrap.
- Added optional authenticated save encryption with a game-supplied shared key across targets.
