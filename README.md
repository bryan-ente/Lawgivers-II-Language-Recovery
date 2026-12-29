# Lawgivers II Language Recovery Mod

This mod aims to fix the language issues in Lawgivers II when using custom scenarios provided by the Steam Workshop.

**You can find the DLL in the Releases section**!

> [!NOTE]
> **Update for Build 8833**: Based on my testing, newly created savegames appear to retain their localization data correctly. Previously affected savegames may still require this patch to restore missing language data.

## How to install

1. Back up your current worlds folder under %USERPROFILE%\AppData\LocalLow\SomniumSoft\Lawgivers II
2. Switch to Steam, right-click Lawgivers II -> Manage -> Browse local files. Locate the folder containing `Lawgivers II.exe`.

==== If you already have BepInEx 6 installed for IL2CPP simply skip to step 4, otherwise continue ====

3. Download BepInEx 6 with Build 794 from here: https://builds.bepinex.dev/projects/bepinex_be and extract the loader next to the Lawgivers II.exe file. You should see new files like the winhttp.dll or the doorstop_config.ini. Please start the game once and then exit, this may take a little longer.

4. Copy the LanguageRecovery.dll into the BepInEx\plugins folder. Start the game and load an affected save. If your save game was affected you will see a small notification saying "Language data restored".

## Important Notes

- Build 8768 or later. Unknown builds also attempt to load. Future game changes may affect compatibility.
- Requires BepInEx 6 Unity IL2CPP (Windows x64).
- Keep the original scenario installed if possible. Since 0.2.0 a compatible newer copy can supply missing texts. When upgrading, replace the previous DLL while the game is closed.
- The plugin prefers the original version for each language. The fallback requires the same scenario name, author and file format, a data build no older than the save, and the same or a newer numeric scenario version. It checks saved IDs and XML coverage across core translation tables.
- A “Compatible scenario” notice means the fallback ran. Texts can reflect the newer release. An ID reused for different content cannot be detected reliably. This does not migrate gameplay or repair a save that cannot reach the localization loader.
- Version 0.3.0 restores partial XML tables for any matching scenario. A blank or missing entry is filled from English.xml in the same folder and at the same table index. If that entry is unavailable, the patch displays a neutral placeholder such as `Unknown Parameter #46`. It never uses an unrelated vanilla table.
- The notice counts repaired entries across restored languages. For example, one missing ID in eight languages counts as eight entries. Existing nonempty rows are preserved. Missing files, invalid XML, absent system texts and conflicting candidates may still prevent recovery. Deleted rows that shift subsequent IDs cannot be detected reliably.
- For support, share only the relevant Language Recovery lines from BepInEx/LogOutput.log, including the save version and any rejection reason.
- Language data is restored in memory. Your save files remain untouched.
- Keep the mod installed until the underlying issue is officially fixed.

This is an unofficial community patch.
