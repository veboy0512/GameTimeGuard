# Changelog

All notable changes to GameTimeGuard are documented here.

## [0.2.15] - 2026-12-05

### Added

- Chinese / English UI with manual selection and system-language default.
- Language selection under Settings → Appearance.
- Per-language date, weekday, time-unit, dialog, tray, and overlay text.

### Changed

- Improved English layout wrapping for long descriptions and checkbox labels.
- Added `timeFormat` language support for `min` / `hr` output.

## [0.2.14] - 2026-12-05

### Changed

- Parental control no longer requires a separate PIN.
- The settings password is reused for enabling, unlocking, disabling, and exiting parental control.
- Legacy numeric parental PINs are migrated once when encountered.

## [0.2.13] - 2026-12-05

### Fixed

- Password and PIN input height and clipping.
- Internal password-box scrollbars are hidden and text is vertically centered.

## [0.2.12] - 2026-12-05

### Fixed

- Closing the main window now hides it and removes the taskbar button; the tray icon remains.
- Restoring from the tray restores the taskbar button.
- The window uses the embedded `app.ico`, so taskbar and tray icons match.

## [0.2.11] - 2026-12-05

### Changed

- Redesigned control styles for dark mode: scrollbars, combo boxes, menu items, checkboxes, password boxes, and tooltips.
- Added an active indicator to sidebar navigation.

## [0.2.10] - 2026-12-05

### Changed

- Shortened password prompt descriptions to avoid clipped text.

## [0.2.9] - 2026-12-05

### Added

- Dark / light / system theme.
- In-game overlay snapping to screen edges, collapsing into a tab, and expanding on hover.

## [0.2.8] - 2026-12-05

### Changed

- Widened restricted-time inputs and narrowed the day-type selector.

## [0.2.7] - 2026-12-05

### Added

- Game library is fully enabled by default.
- Unchecking or removing a game requires the settings password.

## [0.2.6] - 2026-12-05

### Added

- Restricted game-time windows: every day / workday / rest day, overnight support.
- Online holiday/workday data with local fallback.
- Automatic admin elevation on manual launch.
- Built-in catalog of common game executable names.

## [0.2.5] - 2026-12-05

### Added

- All-users startup via HKLM Run entry.
- Always-running guard service watchdog.
- All fixed and removable drives scanned periodically.

## [0.2.4] - 2026-12-05

### Added

- Settings and exit password; default `1234`.
- Five-attempt / 60-second lockout.

## [0.2.3] - 2026-12-05

### Added

- In-game remaining-time overlay.
- Overlay preview, drag-to-position, and saved position.

## [0.2.2] - 2026-12-05

### Fixed

- Daily limit now saves immediately on Enter, focus loss, preset click, save, or window close.
- Added 10/30-minute presets.

## [0.2.1] - 2026-12-05

### Added

- Background discovery every 5 minutes.
- Steam / Epic / Battle.net / Xbox / Game Bar / registry / game-folder / removable-drive scans.
- Immediate scan when a drive is inserted.
- Extra scan roots.

## [0.2.0] - 2026-12-05

### Added

- Parental controls and Windows guard service.
- Program/Update detection exclusions.

## [0.1.3] - 2026-12-05

### Added

- Windows Game Bar records, installed-program registry scan, common game folders.
- Name derivation for untitled Game Bar records.

## [0.1.2] - 2026-12-05

### Fixed

- Game library rendering and duplicate error dialogs.

## [0.1.1] - 2026-12-05

### Fixed

- Read-only `%LocalAppData%` fallback to a writable data directory.

## [0.1.0] - 2026-12-05

### Added

- Initial release: foreground-only game timer, daily limit, warning, close, and relaunch blocking.
