# Polar's Mod Profiles: handoff

Repo: Po11arr/PolarsModProfiles. Client plugin (Pulsar). No server install needed.

## Goal
Save named sets of mods and stack them onto a world's mod list. Organise the mod screen into user folders. Add personal notes to mods. Flag missing dependencies and possible mod conflicts before a world loads. Export profiles as files or Steam Workshop collections.

Source: Viktor Ferenczi's orphaned request "Save mods into a profile and load them on demand" (Pulsar Discord, requests). Viktor scoped it and invited someone to build it. Not a feature of any Viktor plugin.

## Features
1. **Profiles**: named mod sets, e.g. QOL MODS, PVP MODS, BUILDING MODS.
   - Save the current mod selection as a new profile, or overwrite an existing one.
   - Apply one or more profiles. Every apply asks "Add to current mods" or "Replace current mods" (decided).
   - Add means union, deduplicated by mod ID + service.
   - Remove a profile's mods from the current selection.
   - Rename, delete, and edit a profile (add or remove single mods).
2. **Folders** in the vanilla Workshop mod screen (Available mods and Active mods lists).
   - Collapsible folders inside both lists (decided).
   - Any mod can go in any folder, and in more than one folder.
   - Folders are separate from profiles (decided). Folders organise the list; profiles are sets you apply.
   - Create, rename, delete folders. Add a mod to a folder from the right-click menu.
   - Mods in no folder show under "Unsorted".
   - Vanilla category buttons (the icon row above Available mods) become optional: a config setting hides or keeps them.
3. **Mod notes**: a free-text note for any mod, downloaded or not (decided), keyed by Workshop ID.
   - Hovering a mod shows the note in place of the vanilla tooltip. No note: the vanilla tooltip shows as normal.
   - Right-click a mod: View/edit note, Add to folder, Remove from folder, Open in Workshop.
4. **Issue check**: issues grouped by kind and coloured by severity (changed 2026-11-30 at the user's request; first built with no severity levels). Conflicts are one line per set of mods sharing definitions or files, not one per definition.
   - Missing dependency (follows chains A needs B needs C).
   - Not downloaded.
   - Unavailable (removed from the Workshop or private).
   - Conflict: two or more mods define the same definition (TypeId + SubtypeId); shows which wins under the current order.
   - Conflict: two or more mods override the same vanilla definition.
   - Conflict: two or more mods replace the same model or texture path.
   - Runs when a profile is applied and on demand with a "Check mods" button.
   - The user can mark an issue "ignore".
5. **Export / import**
   - XML file (`<Mods>` format, can be pasted into Sandbox_config.sbc).
   - Plain-text list of Workshop links.
   - Clipboard copy and import from clipboard or file.
   - Steam Workshop collection.
   - Modpack: DROPPED 2026-11-30 at the user's request (not needed). Notes kept below for reference only.

## Hard rules
- Dependencies and missing mods are only ever flagged. Nothing is downloaded or added automatically.
- Downloads and "add dependency" happen only from an explicit button press.
- Issues are warnings. They never stop a world from loading.

## Folders: design problems to solve
- **Load order.** The Active mods list order is the load order (later mods override earlier ones). Grouping it into folders shows mods out of load order. Plan: Active mods has two views, "Folders" and "Load order", switched by a toggle. The up/down order buttons work only in Load order view.
- **Mods in several folders.** The mod shows in each folder it belongs to. Selecting or moving it acts on the mod once, not once per row.
- **Folder header rows.** Headers are rows in the vanilla table. The move buttons (>, >>, <, <<) and double-click must ignore header rows. ">>" on a folder header moves that folder's mods.
- **Search box.** Search shows matching mods with their folders expanded.

## Steam Workshop collection export
- Steamworks adds an item to an existing collection via ISteamUGC::AddDependency with the collection as parent (Steamworks docs).
- Creating a new collection through the API: not documented by Steam, but tested in game on 2026-11-30: `CreateItem(appId, k_EWorkshopFileTypeCollection)` creates an item Steam reports as type collection. Built in 0.6.0 as New Collection (title and visibility set with StartItemUpdate/SubmitItemUpdate; the item is deleted if that fails). Fill Collection still accepts a pasted link to an existing collection.
- Steamworks.NET gotcha (verified in the Bin64 DLL): never re-arm a CallResult with Set() from inside its own handler; CallbackDispatcher.RunFrame calls SetUnregistered() after the handler and the new request is lost. Use a new CallResult per request.
- Published under the user's Steam account. Always confirm and show what will be added.
- mod.io mods cannot go into a Steam collection. Flag and leave out.

## Modpack export (dropped, not to be built)
- Requested from the same Discord thread: one mod ID for a hosted server instead of 40.
- Never re-upload or combine other authors' mod files: that redistributes their work without permission and stops following their updates. Only Workshop dependencies.
- The modpack is a small mod item published under the user's Steam account; its Workshop dependencies (ISteamUGC::AddDependency) are the profile's mods.
- Verified (client, game 1.211.019): when a world loads on the server side, `MyWorkshop.DownloadWorldModsBlockingInternal` calls `AddModDependencies`, which adds and downloads the whole dependency chain (`GetModsDependencyHiearchy`) as `IsDependency` items.
- Not verified: the same path on the dedicated server build (check with se-dev-server-code before building).
- Caveat to show the user: dependency mods load in the order the dependency walk produces, not the profile's order, so conflict winners can differ from the profile. State this in the UI and README.
- mod.io mods cannot be Steam dependencies. Flag and leave out.
- Always confirm and show what will be published. Updating an existing modpack replaces its dependency list.

## Design decisions
- Profile format: standard `<Mods>` / `<ModItem>` XML, one file per profile. XML only (Viktor's instruction).
- Notes, folders and ignored issues: XML files keyed by PublishedFileId + PublishedServiceName, separate from profiles.
- Storage: the plugin's own folder under the game's user-data Storage. Never Toolbar Manager's folder.
- Profile dialog: originally adapted from Toolbar Manager's profile dialog (Viktor's suggestion). Changed 2026-11-30 at the user's request to match Pulsar's own Profiles screens (SpaceGT/Pulsar, MIT, credited) so the UI feels like one with Pulsar. Built on MyGuiScreenBase.
- Mod screen buttons: a Pulsar-style text button column to the right of Active mods (screen widened, vanilla controls shifted uniformly); falls back to a vanilla icon strip when the display is too narrow.
- Starting point: Viktor's client plugin template.
- Profile stacking order: applied order. Show the order before applying.
- Removing a profile: shared mods are still removed; the action warns which are shared.
- Conflict scan: off the main thread, cached per mod by last-updated time; never during gameplay.
- The conflict scan cannot detect script (C#) conflicts. The README states this; the issue window no longer does (user request 2026-11-30). Mods the scan cannot read are listed by name in a "Not scanned for conflicts" group.
- Folders (changed 2026-11-30 at the user's request): Available and Active mods have separate folder sets. The order buttons move folders and mods in folder view; >> or << with a folder header selected moves the whole folder to the other list. Import and Export live in the Profiles window, not on the mod screen. Export exports the selected profile, not the Active mods.
- Missing dependencies: Add Dependency and Add All Dependencies download any that are not downloaded, then add them; the issue window stays open and checks again.

## Scope flag
Five jobs now. Two natural halves:
- Mod screen organiser: folders, notes, right-click menu.
- Profiles: save/apply, issue check, export.
Build as separate modules in one plugin. If either grows, split into two plugins.

## Build order
1. Read the mod screen code: list controls, tooltip, right-click support, how the active list maps to load order.
2. Profile buttons on the mod screen (New Game, and Edit World from the Load menu).
3. Save, apply (Add / Replace prompt) and remove profiles.
4. File / clipboard export and import.
5. Notes: hover tooltip and right-click menu.
6. Folders: header rows, collapse/expand, Unsorted, right-click add/remove.
7. Active mods Folders / Load order toggle.
8. Vanilla category buttons optional.
9. Issue check: dependencies, not downloaded, unavailable.
10. Manual download and "add dependency" buttons.
11. Conflict scan in the issue list.
12. Steam collection export (done: create and fill; also import from a collection). Modpack export dropped.
13. Out of scope (decided 2026-11-30): Viktor's "Blueprint Mod List" request (blueprint mod lists, missing-mod prompts on paste/projector, Workshop dependencies on blueprint and world publish) is a separate future plugin, Polar's Blueprint Mod List. Not part of this plugin.

## Patch targets (verified against game 1.211.019 b1, full sweep 2026-11-30)
All on `Sandbox.Game.Screens.MyGuiScreenMods`; no PluginHub plugin patches this class (all PluginHub repos searched 2026-11-30).
- `RecreateControls(bool)` public override: Prefix + Postfix (ModScreenButtonsPatch), Postfix (CategoryButtonsPatch, ModScreenNotesRecreatePatch, ModScreenFoldersRecreatePatch).
- `RefreshModList()` private: Postfix (ModScreenNotesRefreshPatch, ModScreenFoldersRefreshPatch).
- `GetActiveMods(List<ModItem>)` private: Prefix, skips vanilla only while Active mods show folders.
- `OnTableItemConfirmedOrDoubleClick(MyGuiControlTable, MyGuiControlTable.EventArgs)` private: Prefix, header rows only.
- `MoveSelectedItem(MyGuiControlTable, MyGuiControlTable)` private: Prefix + Postfix.
- `OnMoveRightAllClick` / `OnMoveLeftAllClick(MyGuiControlButton)` private: Prefix.
- `OnMoveUpClick` / `OnMoveDownClick` / `OnMoveTopClick` / `OnMoveBottomClick(MyGuiControlButton)` private: Prefix, only on a list shown in folders.
- `Update(bool)` public override: Postfix, order button state on a list shown in folders.
- `OnGetModDependencyHiearchyCompleted(WorkData)` private: Postfix (notes).
- Fields read: m_modsTableEnabled, m_modsTableDisabled, m_selectedRow, m_selectedTable, m_filterButtons, m_moveUpButton, m_moveDownButton, m_moveTopButton, m_moveBottomButton, m_modListToEdit, m_keepActiveMods, m_tmpSearch. Method called: OnRefreshClick(MyGuiControlButton).
- Other plugins touching shared types: Fair Server List patches MyGuiControlTable.Add/Insert (acts on server rows only); SpaceEngineersVR changes table double-click tolerance. No effect on this plugin.

## Open questions
- None blocking. Revisit after step 1 if the table control can't do collapsible rows.

## Tests
- Save a profile from New Game, apply it to a different new world.
- Apply with mods already active: Add / Replace prompt appears; both choices work.
- Apply QOL + PVP + BUILDING with Add: deduplication and order.
- Remove PVP after stacking: shared-mod warning.
- Edit an existing world from the Load menu, apply a profile, load, confirm mods active.
- Folders: create, rename, delete; collapse/expand in both lists; state survives a restart.
- A mod in two folders: shows in both, moves once.
- ">" and "<" on a header row do nothing; ">>" on a folder header moves the folder's mods.
- Active mods Load order view: order buttons work and match the saved world's order.
- Search with folders collapsed: matches shown.
- Category buttons hidden and shown via config.
- Hover a mod with a note: note shown. Without a note: vanilla tooltip.
- Right-click menu on a downloaded mod and on a profile mod that isn't downloaded.
- Missing dependency: flagged, nothing added or downloaded until a button is pressed.
- Dependency chain: all flagged.
- Mod removed from the Workshop: flagged, no crash.
- Two mods with the same block SubtypeId: flagged, winner shown, changes when order is swapped.
- Every issue type uses the same icon and colour.
- Ignored issue stays ignored after restart.
- 100+ mods: folders, scan and search stay responsive.
- Export XML, paste into Sandbox_config.sbc, load: mods active.
- Export link list / clipboard and import back: identical profile.
- Collection export: confirmation shown, mod.io mods flagged and left out.
- Offline: checks and collection export fail with a message; profiles, folders and notes still work.
- Missing, empty or corrupt data files: no crash, logged message, defaults recreated.
- Toolbar Manager enabled: separate folders, no shared state.
- Dispose unpatches cleanly, restores the vanilla mod screen, stops scans and downloads.
