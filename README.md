# Polar's Mod Profiles

Mod profiles, folders, notes and a mod issue check for the Space Engineers Workshop mod screen. Client plugin for [Pulsar](https://github.com/SpaceGT/Pulsar).

**Multiplayer:** no server install. It only changes the mod list of the world you are setting up, on your own PC.

![The mod screen with the plugin's buttons, the Mod Issues window, Profiles and Export Profile](docs/images/00-overview.jpg)

Top row: the Workshop mod screen with the plugin's buttons, and Check Mods. Bottom row: Profiles, and exporting a profile.

![Profiles: save the Active mods as a profile, then add, replace, edit, import or export it](docs/images/feature-profiles.png)

![Check Mods: missing dependencies, unavailable mods and conflicts, grouped by severity](docs/images/feature-check-mods.png)

![Folders and notes: separate folders for Available and Active mods, and a note on any mod](docs/images/feature-folders.png)

## What it does (0.16.0)

- **Profiles**, **Check Mods**, **New Folder** and **Folder View** buttons on the Workshop mod screen, in a column to the right of Active mods, styled like Pulsar's own screen.
  - Available from New Game, Edit World (Load menu) and the scenario customise screen, which all open the same mod screen.
  - On displays too narrow for the extra column, the buttons are small icons beside Active mods instead.
- The **Profiles** dialog matches Pulsar's Profiles screen:
  - **New / Update**: save the current Active mods as a named profile. With a profile selected, the button becomes Update and overwrites it.
  - **Load** (or double-click a profile): shows all the profile's mods in load order.
  - **Rename**, **Delete**.
  - **Import** and **Export** (below).
- The profile's mod list has **Add**, **Replace**, **Remove** and **Cancel**. Add, Replace and Remove each ask for confirmation.
  - Add: the profile's mods are appended after the current Active mods (so they load later and override), skipping mods already active.
  - Replace: the Active mods become exactly the profile.
  - Remove: takes the profile's mods out of the Active mods. Warns which of them are also in other profiles; they are still removed.
  - **Move Up** / **Move Down** / **Remove Mod** / **Add Mods...**: edit the profile itself. Reorder its load order, remove the selected mod, or add mods from the current Active mods. The profile is saved at once; the Active mods are not changed.
- **Export** (Profiles window; select a profile first): exports that profile's mods, in its load order.
  - **Copy XML** / **Save XML**: the `<Mods>` list, same format as a world's `Sandbox_config.sbc`. Keeps every mod and the load order.
  - **Copy Links** / **Save Links**: one Steam Workshop link per line. Local and mod.io mods have no Steam link and are written as comment lines.
  - Files are saved to `Storage\PolarsModProfiles\Exports`, named after the profile by default.
  - **Steam Collection**: adds the Steam Workshop mods to a Steam collection on your account. Local and mod.io mods are left out. Every action is confirmed first.
    - **New Collection**: creates a collection with a title (the profile name by default) and visibility (Public, Unlisted, Friends only or Private), then adds the mods. Creating collections this way is not documented by Steam; it was tested and works.
    - **Fill Collection**: adds the mods to an existing collection of yours. It asks for the collection link or ID.
    - Mods are added one by one with Steam's `AddDependency`; failures are listed, and the collection can be opened in Steam at the end. New collections may be hidden for a while by Steam's automatic content check.
- **Import** (Profiles window): from the clipboard, a file in the Exports folder (double-click a file, or Load File), a Steam collection (Collection: any collection you can see, read only; non-mod items are left out) or one of your saved worlds (World; dependency mods the game adds itself are skipped).
  - Accepts a `<Mods>` list, loose `<ModItem>` entries, a whole `Sandbox_config.sbc`, Steam Workshop links, or bare mod IDs one per line.
  - The imported list opens in the same mod list window with **Add**, **Replace**, **Save** (as a new profile) and **Cancel**.
- **Mod notes**: right-click any mod on the mod screen for **Add note** / **Edit note**, **Delete note** and **Open in Workshop**. Hovering a mod with a note shows the note instead of the normal tooltip. Notes are kept per mod (by Workshop ID, or folder name for local mods) in `Storage\PolarsModProfiles\Notes.xml`.
- **Folders**: Available mods and Active mods each have their own folders (the same name may be used in both).
  - **New Folder** button: makes a folder in the list that has the selection, or asks which list if nothing is selected. Mods in no folder show under **Unsorted**.
  - Right-click a mod in Available mods: **Add to <folder>**, **Remove from <folder>** (a mod can be in several folders and shows under each), **New folder...**.
  - Right-click a mod in Active mods: **Move to <folder>**, **Remove from folder** (a mod is in one folder), **New folder...**.
  - **Loading a profile** (Add or Replace) puts its mods in an Active mods folder with the profile's name. A mod in two loaded profiles shows under the folder highest in the load order.
  - Active mods: folders are ordered by load order. The order buttons in the middle move the selected mod within its folder, or the selected folder (all its mods together) past the next folder in the load order.
  - Available mods: the order buttons move the selected folder in the folder order. Mods are listed alphabetically.
  - Select a folder header and press **>>** (or **<<** in Active mods) to move the whole folder: its mods move, and the folder moves to the other list (into a folder with the same name there, if there is one).
  - A folder remembers its mods while they are in the other list, and is hidden while none of its mods are in its list. An empty new folder always shows, ready to fill.
  - Double-click a folder header to collapse or expand it.
  - Right-click a folder header: **Rename folder**, **Save as profile** (a profile with the folder's name; for an Active mods folder, its mods in the current load order), **Delete folder** (its mods are not removed).
  - **Folder View / Load Order** button switches Active mods between folders and the plain load order. OK always saves the real load order, whatever is collapsed.
  - While searching, folders are expanded and folders without matches are hidden. With folders shown, clicking a list header does not re-sort.
  - Until the first folder is made in a list, that list looks exactly like vanilla. Folders are kept in `Storage\PolarsModProfiles\Folders.xml`. Folders from 0.13.0 and earlier (one shared set) are read into Available mods, and the ones holding mods into Active mods too.
- **Check Mods**: checks the Active mods. It also runs after a profile is loaded, and opens only if something is found.
  - Issues are grouped by kind, most severe first, each with its own colour. Double-click a group header to collapse or expand it; Conflicts start collapsed.
    - **Unavailable** (red): mods removed, private or hidden on the Workshop, and local mod folders that are missing. These cannot load.
    - **Missing dependencies** (orange): following the whole chain (A needs B needs C). Shows whether each one is downloaded.
    - **Not downloaded** (orange): Active mods that are not downloaded yet.
    - **Conflicts** (yellow): one line per set of mods that share definitions (TypeId and SubtypeId) or replace the same vanilla model or texture files, with a count, and which mod wins (the one that loads last). Hover it to see what is shared.
    - **Not scanned for conflicts** (grey): mods whose files could not be read (packed in the old single-file Workshop format, or no folder found), listed by name so you can see which ones the Conflicts list leaves out. Only these do not open the window after a profile is loaded.
  - Script (C#) conflicts cannot be detected.
  - **Add Dependency** adds the selected missing dependency at the start of the load order; **Add All Dependencies** adds every one, with a dependency's own dependencies loading before it. Any not downloaded are downloaded first with the game's own downloader.
  - **Download** downloads the selected Active mod. **Ignore** hides an issue from now on; **Unignore All** shows them again.
  - The window stays open after adding or downloading and checks again.
  - Nothing is downloaded or added unless you press a button, and the check never stops a world from loading. The conflict scan runs in the background and is cached per mod for the game session.
- **Settings** (Pulsar's config button for this plugin): **Hide category buttons** hides the row of category icons above Available mods.
- Changes are made to the mod screen only. Press OK on the mod screen to keep them, or close it to discard them, as in vanilla.

### Load order

Mods load in list order and later mods override earlier ones. The Active mods list shows this bottom-up: the bottom mod loads first, the top mod loads last.

## Storage

Profiles live in the game's user data folder: `Storage\PolarsModProfiles\Profiles`, one XML file per profile, in the same `<Mods><ModItem>` format as a world's `Sandbox_config.sbc`.

## Credits

- The Profiles dialog, the name prompt and the screen layout helpers are ported from [Pulsar](https://github.com/SpaceGT/Pulsar) by SpaceGT (MIT), so the plugin looks like Pulsar's own screens.
- The idea and guidance come from Viktor Ferenczi's "Save mods into a profile" plugin request.

## Licence

MIT
