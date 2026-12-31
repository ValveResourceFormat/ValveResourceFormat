## App

Viewer app with an immediate-mode UI: the `Build(Ui ui)` method of a view describes its controls again for each input and each changed frame.

### Projects and folders

- `UI/UI.csproj` holds the UI framework and all shared controls. It must not know OpenGL, SDL, the renderer or resource formats. `Control`, `LayoutStyle` and `Painter` are internal, so views use only the methods of `Ui`. Read `App/UI/AGENTS.md` before changing `UI/`.
- `App.csproj` holds the rest, and `Program.cs` connects it. A start with files first tries `SecondStart`, which hands them to the running app. A folder uses only the ones before it in this order:
    - `Platform/`: all calls to SDL (`Sdl/`) and Windows (`Windows/`), behind `IPlatform`.
    - `Configuration/`: settings, name and version, and the `--mcp` switch.
    - `Files/`: `VrfGuiContext`, `vpk:` links, `TextDecoder` and icons.
    - `Drawing/`: OpenGL threads, and the renderer of the `DrawList`.
    - `Main/`: `Application`, `AppWindow` and `AppClosing`. `Tabs/`: tabs and panes. `Views/`: what a tab shows, with `View` and `IViewer`. `Errors/`: the report of an error, and where it shows. `Dialogs/`: messages, questions, files and colors. `Tasks/`: work that outlives a tab.
    - `Export/`: exports of files, and their menu items.
    - `Viewers/`: viewers that draw with the renderer, and their views.
    - `Sounds/`: decoder and player of sounds.
    - `PackageBrowser/`: view of a package.
    - `FileTypes/`: `ViewerFactory` and the viewers it creates.
    - `Welcome/`: `Explorer`, the bookmarks, recent files and installed games, and the welcome page of the first start.
    - `Shell/`: `UiThread`, `MainPage`, settings, About, and `Gallery/`.
    - `Mcp/`: automation server, and `Tools/` with the methods that it offers. Read `App/Mcp/AGENTS.md` before changing it.
- Subfolders are not part of the namespace: `Main/Tabs/Tab.cs` is in `ValveResourceFormat.App.Main`.
- Give a folder of about 20 files subfolders, each for at least three files about the same thing. One level is enough.

### Threads

- The main thread handles window messages. Any thread can call `IPlatform`, whose methods post to the main thread where needed.
- The UI thread (`UiThread`) owns `Application`, windows, tabs, views and controls, and draws the windows. Never block it with a wait for a task, another thread or a file.
- Each viewer has a thread with an OpenGL context (`GLThread`), which owns its renderer objects. Post work for them to `GLThread.Queue`.
- A viewer that the UI shows derives from `GLBaseControl`. Declare a property for each value of the UI, and create it in the constructor, as `ShowFog = Value(() => Settings.Fog, value => Settings.Fog = value);`. The callbacks run on the viewer thread, the first one after every frame, so it must be quick and allocate nothing. A list is published as a new one, and never changed afterwards.
- Other threads reach the UI thread with `Application.UiQueue`, a `ThreadQueue`: `Post`, or `Run` for a result. Code after an `await` on the UI thread returns there by itself.
- Start background work with a `JobOwner`: `Tab.Jobs`, `Dialog.Jobs`, or `Application.Jobs` for what belongs to no tab. `Tab.Jobs.Start("Title", RunAsync)` calls `RunAsync(Job job)` on the UI thread after the current build. `Restart` cancels the older job first.
- Await everything in a job through it: `job.Run` for the thread pool, `job.RunLong` for work of seconds, `job.Wait` for a dialog or another task, `job.Delay` for a time. They throw after a cancel, so no late result reaches the view. `BannedSymbols.txt` bans `Task.Run`, `Task.Delay`, `ContinueWith` and `new Thread`.
- Closing a tab cancels its jobs. An error that a job doesn't catch opens the error dialog. Write `when (!job.IsCancelled)` on a `catch` of all exceptions.
- Work that must not stop halfway, such as a save, belongs to `Application.SavingJobs`. Nothing cancels them, and the app closes only after their end.
- Work that outlives its tab, such as an export, is `Application.StartTask`, which lists it above the bottom panel. Report to `task.Progress` and `task.AddError` from any thread, and read files through `task.Context`, which keeps the package open. An error shows in the list and never in a dialog. The app asks before it closes while a task with a path runs.
- Write exported files with a `PackageExporter`. Inside of it, read and write files without `async`.
- Change a setting with `Settings.Change`. `Application.SaveSettings` runs the same function again on the file, which another app can have changed. A control gets a `Setting<T>`, such as `Settings.Volume`. The app saves by itself when it opens files, when the settings page no longer shows and when it closes.
- Create a `TaskCompletionSource` with `RunContinuationsAsynchronously`, and cancel with `CancelAsync`, or the waiting code runs in the middle of a build.

### A frame

The UI thread sleeps until an input arrives, work is posted, a viewer has a new picture, or the time of `ui.WakeAt` has come. Then `UiThread.RunFrame` does this:

1. Run the posted work.
2. For each input: build first if anything has changed, then pass the input to a control. If a control or shortcut uses it, build once with the result, such as `true` from `ui.Button`. Jobs that this build starts begin before the next input.
3. Build without a result if anything has changed, lay out, and paint into the `DrawList`. Only this build shows.

So a page is built several times in a frame. One that has just gone can be built once more, out of sight, to take the last change of its focused or dragged control.

### Rules for `Build`

- Change state only for a result: `if (ui.Button("Reload")) { ... }`. The rest of the method can run any number of times.
- Read the state of the app in each build instead of copying it into the view. Code on the UI thread only changes the state, and the next frame shows it.
- Start a job for anything slow, and show its result from a field of the view.
- Don't allocate in a build without a result: no lambda that captures a variable, no LINQ, no formatted strings, except in `ui.Label($"...")`. Filter and format in the build with the result or in a job, and keep the outcome in a field.
- Ask for a shortcut beside its control, in every build, because the last build decides who gets a key: `if (ui.Shortcut(new(Key.B, Ctrl: true))) { IsBold = !IsBold; }`.
- A control that is disabled, hidden or behind a dialog gets no input.
- Write scopes with braces, as `using (ui.Row()) { ... }`. One that stays open throws.
- A control keeps its state between builds. It is identified by its type, the file and line of the call, and the control, item or page around it. Rows and columns don't count.
- The same line twice under one parent throws, in a loop or in a helper method that is called twice. Put each into `using (ui.Item(entry))`, with an object that stays the same between builds, or a unique string.

### Add a view

- Derive from `View`, and keep the state in its fields. `ConfirmCloseAsync` can ask before the tab closes. `DisposeAsync` frees what the view owns, after the last build and all jobs of the tab.
- Open it as `GalleryView.Open` does: the last argument of `new Tab` loads through the job and returns the view. For a page that opens only once, pass the tab to `Application.OpenPage`, as `MainPage.OpenAbout` does.
- Open paths and `vpk:` links from outside of the app with `Application.OpenFiles`, which opens each in a tab at once and shows the error there. `LinkedFile.Parse` keeps links from reaching the network.
- For a new kind of file, write an `IViewer` with a static `IsAccepted` and a static `Load(VrfGuiContext, CancellationToken)`, and call both in `ViewerFactory.CreateAndLoadAsync`. `Load` runs in the background, opens the file with `VrfGuiContext.OpenFile`, and returns the loaded viewer. When the viewer looks for other files, call `MountGameAndSearchPaths` first, as `PackageViewer` does. On the UI thread, `CreateView` creates the view. Implement `DisposeAsync` only when the viewer keeps the file open, as `Resource` does.
- For another kind of content in an inner tab, add a record to `ViewerContent` whose `CreateView` creates the view.
- For tabs inside of a file, return an `InnerTabsView` from `CreateView`, as `Resource` does. `AddContent` prepares a text or other content in the background, `AddViewer` adds the view of a viewer, and `Add` any other view. The selected tab loads with the file, and the others when they first show. An error shows only in its tab. `Select` jumps to a tab. Pass `movesFocus: false` while the file loads.
- The controls are the methods of `Ui` in `UI/Controls/`, and the gallery shows them. `ui.Button` returns true after a click, `ui.TextField(name, ref text)` and `ui.Checkbox(text, ref value)` after a change. `ui.Tree` returns a `RowResult<T>` with the `RowAction`, the item and the mouse button. The item is set in each build, so check the `RowAction` first. The tree takes its rows from a class of yours that derives from `TreeRows<T>`.
- For rows with columns, keep a `TableRows<T>` in a field and pass it to `ui.Table`, which also returns a `RowResult<T>`. Declare each `TableColumn<T>` once in a static array. `HideOrder` hides a column in a narrow table. `Set` changes the rows and keeps the selected ones, and `Show` starts over with other content. Both sort in a job: await it in `LoadAsync` with `job.Wait(rows.Sorted)`. The user can select several rows: `GetSelectedItems` returns them for a command, and `SelectedItem` the only one. The item of the result is the focused one. Derive from `TableRows<T>` for icons, as `PackageFiles` does.
- Call `ui.NextIsMain()` before the control that gets the focus when the tab opens, or before the page inside with that control. The focus also goes there when a page inside goes away with it.
- Arrange with `ui.Row`, `ui.Column`, `ui.Form`, `ui.Area`, `ui.Scroll` and `ui.Space`. Pass `hasSpacing: true` for the usual gaps, and limit a width with `ui.NextMaxWidth`. A toolbar is `ui.Row(wraps: true, hasSpacing: true)`: fields shrink first, then the row wraps.
- Put the rows of controls above a list into `ui.Bar("Name")`, and rows that are not always needed behind a `ui.FoldButton`. Give rows with an Enter and Escape of their own a `ui.Page`: both then count only inside, and `Page.ReturnFocus` goes back to where the focus was.
- Put controls that belong together into `ui.Group("Title")`, inside of a column with spacing. The user folds it, and `Build` describes the content either way. A group without controls doesn't show.
- Disable controls inside of `using (ui.Disable(condition, "Reason"))`, which shows the reason as the tooltip.
- A button that copies is a `CopyButton`. Elsewhere, copy with `ui.Copy`, or in a job with `Tab.App.Platform.SetClipboardText` through `job.Wait`. A list copies its selected rows by itself.
- `AppIcons.Icons["Name"]` is `Icons/Name.svg`, or `Name_light.svg` in the light theme if there is one. `AppIcons.ForExtension` has the icons of file types.
- For keys of its own in the bottom panel, override `KeyHints` with a static list. The pictures are Kenney's "Input Prompts" in `Icons/Keys/`, in `ContrastSoft` of each theme.
- Play a sound with an `AudioPlayer` that the view disposes, and show it with `ui.AudioPlayer(player)`. Sound that is mixed while it plays goes to `IPlatform.OpenAudio`.
- For a question, derive from `Dialog<T>` and await `Ask` in a job. The answer is null after a cancel. `MessageDialog` only shows a text with an icon, `ConfirmDialog` asks with a button named after the action and "Cancel", and `MessageDialog<T>` lets you add other buttons.
- Ask where to save a file with `AppFileDialogs.SaveFile`, which completes the extension and asks before it replaces a file.
- For the context menu of a row, override `HasMenu` in the `TreeRows<T>` or `TableRows<T>`, and build `ui.ContextMenu()` while `ui.Tree` or `ui.Table` returns a `Menu`.
- Derive the view of a viewer from `ViewerView<TViewer>`, which starts the viewer, shows the status and errors of the load, and closes it. In `BuildSidebar`, pass a value of the `Viewer` to a control, as `ui.Checkbox("Show Fog", Viewer.ShowFog);`, or read its `Value`. A choice of the user shows at once, also while the viewer is slow. Put a dropdown into `using (ui.Column("Name:"))`, which shows the name above.
- Buttons over the picture belong into `BuildLeftButtons`, `BuildMiddleButtons` and `BuildRightButtons` of the `ViewerView`: `ui.IconButton`, `ui.ToggleButton` for what stays on, and `ui.Dropdown`. A click there leaves the focus where it is. Pass `focusesMain: true` only for a button that hands the keys to the picture, such as "Walk".
- An error in `Build` or in the load replaces the content of the tab.

### Look at a change

- Run `dotnet build App/App.csproj`, then `App/bin/Debug/win-x64/Source2Viewer.exe --gallery`, which opens a tab with all shared controls. "Open viewer" there opens a sidebar beside a test viewer. Set `S2V_SETTINGS_FOLDER` to a folder for tests, or it saves into your own settings. With that folder, copied text goes to `skipped.log` there and not to the clipboard, sound plays in silence, and a start with files only finds an app with the same folder.
- F12 outlines the box under the pointer and shows its sizes, and Ctrl+C then copies the line of code that builds it. Debug builds only.
- With `--mcp=<port>`, `open_file` opens a file and waits for the load, and replies with the error of a failed one. `use_control` operates a control and `screenshot_window` shows the window. `camera` moves the camera of a 3D view, and `screenshot` shows only the view. `inspect_layout` describes a box, and `check_layout` lists missing names, cut texts and content that doesn't fit. Check a narrow window too.
- Release builds are published trimmed. A trim warning of a package goes into `TrimmerSuppressions.xml` only after you have tried its code in the published app.
- Tests are in `Tests/Viewer/`, with the folders of `App/` and `App/UI/`, and `Support/` for what several tests use. `UiWindow` is enough for a control, and `TestApp` runs frames with tabs and input. Neither needs a real window.
