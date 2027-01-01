## MCP automation server

Lets an agent drive the viewer over MCP: `Source2Viewer.exe --mcp[=port]`, debug builds only.

### Footprint

- Everything here is `#if DEBUG`. Only `Program` starts the server, and all other code asks `Automation`, whose `IsEnabled` is a constant `false` in Release.
- Do a job in the tool, from what the viewer already exposes, before you add a hook or state to viewer or renderer code. A hook needs a reason that only automation has, such as determinism or not blocking on a dialog. A bug fix that is not only for automation belongs in its own change.

### Protocol

- `McpServer` speaks only the MCP revision in `ProtocolVersion`, which is stateless. A request with a different version gets an error that names the supported one. A request without the version or the headers is taken to speak `ProtocolVersion`, so a plain HTTP script works, but a header that is sent must match the body.
- It listens only on loopback, and rejects non-loopback hosts and origins.
- `notifications/cancelled` cancels a running call through its token. Closing the app cancels all of them.
- A client that disconnects does not cancel its call. An `eval` that never ends blocks its view or the window until its `timeout`.

### Errors

- With `--mcp`, `ErrorReport` hands errors to `ReportedErrors` instead of showing the error dialog or the native box, and `get_status` has them. With `S2V_LIKE_USER` in the environment, the server runs and everything else behaves as for a user, with dialogs, boxes and saved settings.
- The error of a tab that fails to load or build is not among them. The tab shows it, `errors` of the tab has the first line, and `get_log` has all of it.
- With `S2V_SETTINGS_FOLDER` in the environment, copied text does not reach the clipboard of the system. The log and `skipped.log` in that folder say what was copied.

### Tools

- A tool is a `[Tool]` method of a class that `McpTools` adds, named in snake_case. Its parameters make the input schema: each needs a `[Description]`, `[Range]` sets bounds, and a default makes it optional and goes into the schema. An argument with a type such as `int?` is optional without one too, so `tab` can stand before required arguments. The server also accepts camelCase argument names.
- Threading: a method that returns `Task<object>`, or a `Concurrent` one, runs on the thread pool and reaches the state of the app only through `App.OnUi` and `ControlFinder`. All other methods run on the UI thread. Calls run one at a time, unless the tool is `Concurrent`.
- `TabFinder` finds, describes and waits for tabs. A tool for a tab takes `int? tab = null`, and calls `TabFinder.Find` once on the UI thread, so that another active tab doesn't change a running call. `TabFinder.WaitForLoad` then waits for the content, and fails when the tab closes.
- `ViewerFinder` finds the viewer of a tab and runs work on the viewer thread. A tool for a viewer calls `Find`, which waits for the load, and `Run`, whose work runs between two frames, also while the view is hidden. `Show` selects the tab and the inner tab first and returns the size of the view, for a tool that needs frames or changes what the view shows. End such a change with `Redraw`.
- Set `Viewer` of the `[Tool]` to the type that `Find` asks for. `get_info` lists the tools of a tab by it.
- `SceneObjects` has the ids and descriptions of entities and scene nodes. Take every entity or node in an argument from it, and add no id of another kind. Read the objects on the viewer thread, and match patterns afterwards on the thread pool, because a slow pattern would hold up drawing. Compile a pattern with `ToolPattern.Create`.
- `GLSceneViewer.Pick` draws a frame and finds what is at a pixel, in every 3D view. Select with `SceneSelection.Click`, or change `SelectedNodes` in a view without a `Selection`.
- Draw frames for a tool with `RunFrames` and `GLBaseControl.DrawFrames`. All frames of one `RunFrames` share one time limit, so ask for many in groups of `LargestFrameGroup`. With `isFast`, only the last frame waits for the UI. Wrap the frames that a tool captures into `LoadAllTextures`, and also into `KeepRunning` when it reads the window.
- The work in `RunFrames` continues on the viewer thread after each `await`, so don't use `ConfigureAwait(false)` there. Put back in a `finally` block what the tool has changed for its own frames, because that also runs after a cancel.
- Take from a viewer only plain data. What only the tools need from it is in `GLBaseControl.Automation.cs` and `GLSceneViewer.Automation.cs`.
- Run a method of the app that takes a `Job` with `App.RunJob`. The caller gets the errors, and a cancelled call cancels the job.
- `ControlFinder` finds, operates and waits for controls, for the tools and the tests. A new kind of control describes its value in `Control.Value` or `Control.NumberInRange`, and handles its actions in `Control.OnAction`.
- In a table for reading, `open` on a row follows its link, and `press` presses its button.
- `SidebarWindow` builds the sidebar and the buttons of a view again in a window that nobody sees, for `list_controls` and `set_controls`. So a control in `ViewerView` shows a value of the viewer or the view and keeps none in itself. A new kind of control needs a `Role` in `SidebarWindow.IsListed` and a case in `ControlChange.Apply`.
- `StartedWork` finds the jobs that an action starts. Wait until they end or ask the user before the reply.
- For failures that the caller can fix, throw `ToolException` or `ArgumentException`. Time limits and files that can't be read or written count as such too. The server logs all other exceptions as bugs.

### Time

- `Application.Clock` holds the time of all scenes for `pause`, and advances one of them for `step` and `record_video`. Each viewer passes the time of the clock to `OnPaint`. `OnUpdate` gets the real time, so the camera still moves.
- Two pictures of the same moment have to be equal to the pixel. So nothing that a tool can capture takes the time from another clock, or draws by chance while `Clock.IsHeld` is set. Only sprite sheets and the list of graph events keep the real time, so turn "Autoplay" of a sheet off before you compare pictures.
- Move the camera for a tool without a glide, with `SaveCameraForTransition(0)`, because a glide stands still while the time is held.

### Eval

- `eval` compiles the script with Roslyn against every loaded assembly, with accessibility checks off, into a collectible load context that is unloaded after the call. Roslyn is a Debug-only package reference.
- A script runs on the thread of the viewer in its tab, between two frames, or on the UI thread with `ui` or without a viewer. Use `ui` for everything that belongs to the UI thread, and for a tab that is still loading. The `Tab` and `App` objects belong to the UI thread in either case.
- `State` lasts until the app closes, so a tab, viewer or scene in it stays in memory after its tab has closed. So does one that a stored lambda uses. Store an id or a `WeakReference`.
- The script runs under `ControlledExecution`, and its result is serialized on the same thread. An abort cannot interrupt a loop inside a `catch` or `finally` block, so the call fails after a grace period and the process must be killed, because `quit` cannot close it.
- Only loaded assemblies are referenced. A script reaches a type of another assembly after an earlier call ran `Assembly.Load` on it.
- Work that the script posts to `App.UiQueue` runs after it. The reply does not contain an exception there, but `get_status` does, and the app goes on.
- A failed `Debug.Assert` in code a script calls ends the process.

### Keep it concise

An agent pays for every character of the tool list and of each reply.

- Descriptions: say what the tool does and what prevents a wrong call (units, ranges, what must be true first, pitfalls). Do not list reply keys that explain themselves, repeat a fact that another tool or the schema states, or explain how the viewer works.
- Replies: compact snake_case JSON with rounded floats. Nulls and empty collections drop out by themselves. Leave out defaults, but keep a false or a zero that is the answer.
- Do not echo arguments back. Keep objects flat, keys short, and data structured instead of joined into text.
- Bulk is opt-in: return ids or counts, and put the detail behind a parameter.
- Errors: one or two short sentences that end with the next step.

### Checking changes

Run the Debug build with `--mcp=<port>` on a free port and drive it with a small script. Call `quit` before you rebuild, because a running viewer locks the build output.
