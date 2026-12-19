# How to contribute

## Translate

1. Copy `src/GalArc/I18n/GuiStrings.json` and `src/GalArc/I18n/MsgStrings.json` to `GuiStrings.<culture>.json` and `MsgStrings.<culture>.json` and translate the values (the build checks for missing/extra keys and format placeholder mismatches).

2. Go to `src/GalArc/Infrastructure/Cultures/CultureManager.cs` and add your culture there.

## Add new format support

1. Add new folder and files in `src/GalArc/Models/Formats`.

2. Make sure the namespace is GalArc.Models.Formats.(engine name) , and there's a public class named after the extension(upper). For example, for .xp3, the class name should be XP3.

3. Fill the required properties and methods in the class.

## Find and add custom scheme in database

Follow the tutorials [here](./database/).
