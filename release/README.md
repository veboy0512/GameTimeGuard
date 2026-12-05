# Release assets

This directory is for local release preparation. The ZIP is intentionally ignored by Git.

## Upload to GitHub Releases

1. Create a tag, for example `v0.2.15`.
2. Create a GitHub Release for that tag.
3. Upload:
   - `GameTimeGuard-portable-v0.2.15.zip`
   - `SHA256SUMS.txt`
4. Use the contents of `CHANGELOG.md` for the release notes.
5. Confirm the ZIP does **not** contain `GameTimeGuardData/`, logs, or personal paths.

## SHA-256

```text
A6A8DF5D1A0242EB454199ECEA78D219E4BCAD0262782CB729DD672166B53BD2  GameTimeGuard-portable-v0.2.15.zip
```

## Local user-data backup

`userdata-backup-v0.2.15/` is a local backup of the existing installation's
`GameTimeGuardData`. It is ignored by Git and must never be uploaded.
