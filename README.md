# Lawgivers II Language Recovery Mod

This mod aims to fix the language issues in Lawgivers II when using custom scenarios provided by the Steam Workshop.

**You can find the DLL in the Releases section**!

## How to install

1. Back up your current worlds folder under %USERPROFILE%\AppData\LocalLow\SomniumSoft\Lawgivers II
2. Switch to Steam, right-click Lawgivers II -> Manage -> Browse local files. Look for the Lawgivers II.exe and Build 8768.json files.

==== If you already have BepInEx 6 installed for IL2CPP simply skip to step 4, otherwise continue ====

3. Download BepInEx 6 with Build 794 from here: https://builds.bepinex.dev/projects/bepinex_be and extract the loader next to the Lawgivers II.exe file. You should see new files like the winhttp.dll or the doorstop_config.ini. Please start the game once and then exit, this may take a little longer.

4. Copy the LanguageRecovery.dll into the BepInEx\plugins folder. Start the game and load an affected save. If your save game was affected you will see a small notification saying "Language data restored".

## Important Notes

- Currently compatible with Lawgivers II v0.17.12 (Build 8768).
- Requires BepInEx 6 Unity IL2CPP (Windows x64).
- The original scenario and its language files must still be installed.
- Language data is restored in memory. Your save files remain untouched.
- Keep the mod installed until the underlying issue is officially fixed.

This is an unofficial community patch.