# Changelog

## [0.1.1]

- Named the sample save values and storage suffixes while preserving existing document names, keys, and storage paths.
- Declared the Editor test assembly's Newtonsoft.Json reference explicitly.

## [0.1.0] - 2026-11-28

- Extracted a typed persistence contract and JSON filesystem adapter from Deckfleet and Porrang.
- Kept the keyed JSON format and adopted temporary-file replacement for writes.
- Fixed per-key deletion to preserve other entries in the same file.
- Introduced the asynchronous `ISaveStore` contract and storage-neutral save addresses.
- Added chunked PlayerPrefs storage and an importable sample for selecting either backend at the game's bootstrap.
- Added optional authenticated save encryption with a game-supplied shared key across targets.
