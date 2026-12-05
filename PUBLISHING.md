# Publishing to GitHub

Published repository: https://github.com/veboy0512/GameTimeGuard

The public repository and `v0.2.15` Release are already live. The steps below
are retained for future releases and for reproducing the setup.

This repository is prepared for a clean public release. No `.git` directory is
included, so choose Git CLI or GitHub Desktop.

## 1. Create the repository

- Repository name: `GameTimeGuard`
- Description: `Windows 游戏时间管家：只统计游戏前台时间，自动排除启动器与更新。`
- Visibility: Public
- Do **not** initialize with a README, `.gitignore`, or license; this folder
  already contains them.

## 2. Commit with Git CLI

```powershell
git init -b main
git add .
git commit -m "Initial public release v0.2.15"
git remote add origin https://github.com/<your-account>/GameTimeGuard.git
git push -u origin main
```

If `git` is not installed, install Git for Windows or use GitHub Desktop:
**Add local repository → select this folder → Publish repository**.

## 3. Upload the release asset

The repository intentionally ignores the portable ZIP. Upload it separately:

1. Create tag `v0.2.15`.
2. Create a GitHub Release for `v0.2.15`.
3. Upload:
   - `release/GameTimeGuard-portable-v0.2.15.zip`
   - `release/SHA256SUMS.txt`
4. Paste the relevant section of `CHANGELOG.md` into the release notes.

## 4. Before pushing

- Confirm `release/` is not staged (the ZIP and `userdata-backup*` are ignored).
- Confirm no `GameTimeGuardData/`, logs, `bin/`, `obj/`, or `dist/` are staged.
- Confirm `docs/screenshot-zh.png` and `docs/screenshot-en.png` contain no personal paths.
- Replace the placeholder in `.gitignore` only if your local asset layout differs.
