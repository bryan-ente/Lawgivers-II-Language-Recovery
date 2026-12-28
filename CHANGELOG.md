# Changelog

## 0.3.0 – Partial language recovery

- Restore incomplete language tables across matching scenarios and preserve existing row positions.
- Fill missing or blank entries from the same scenario's English XML. Use neutral ID labels when no English entry exists.
- Report English replacements and placeholders in the notice and log.
- Check tracked scenario IDs even for same-version candidates.

## 0.2.1 – Game updates

- Skip only detected game builds below 8768. Unknown builds log a warning and attempt to load.
- Keep scenario compatibility checks for save recovery.

## 0.2.0 – Compatible scenario recovery

* Prefer matching language files, then check newer scenario revisions for saved IDs and usable translations.
* Report fallback recovery in English and log compatibility decisions.
* Verified German and English recovery on Germany Enhanced 1.1 and 1.2 save copies using scenario 1.3 in an isolated game copy.

## Version 1 - 27th December 2026

* Initial Mod with fix
