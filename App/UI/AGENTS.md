## UI framework

Changes to the framework and the shared controls in this folder. `App/AGENTS.md` has the projects, threads and rules for `Build`, which count here too.

### Folders

- `Base/`: `ThreadQueue`, `Job`, `JobOwner`, `ReusedThreads`, `Log`, `SortedSpan`.
- `Core/`: `Ui`, `UiWindow`, `Control`, and the pages and items that identify a control.
    - `Input/`: events, keys, shortcuts and focus. `Layout/`: sizes and places, and the layout inspector. `Scrolling/`: scroll areas, and the scrollbars of controls that paint their own content.
    - `Layers/`: dialogs, popovers, menus and tooltips above the content. `Motion/`: transitions and blinking. `Automation/`: what a control tells tools and screen readers.
- `Text/`: `Fonts/`, and `Glyphs/` with their pictures. `Shaping/`: from a text to glyphs and lines. `Documents/`: long texts, what selects, searches and edits a text, and `DocumentRows`, which knows the rows that folding leaves.
- `Syntax/`: tokens of code. `Languages/`: `SyntaxLanguage` and a class derived from it for each language. `Folds/`: the blocks of a text that can fold.
- `Drawing/`: `Theme`, `Painter`, `DrawList`, `Image` for pictures that are no icons, and `Icons/`.
- `Controls/`: a folder for each kind of control.
    - `Parts/`: what several controls contain, such as an icon. `Containers/`: groups, panels and other controls around controls. `Window/`: title bar, bottom panel, list of tasks and the frames of dialogs and popovers. `Menus/`: also dropdowns.

### End of a frame

After the last build of a frame, `UiThread.RunFrame` sends title, taskbar badge, fullscreen, pointer shape, caret and copied text to the platform, and presents. Then it begins to close the files of closed tabs.

### Input

- `SdlInput` and `TitleBarMouse` turn events into an `InputEvent` on the main thread and queue it in the `PlatformWindow`. On the UI thread, `UiWindow.HandleInput` gives it to `InputRouter`, which calls `Control.OnInput`.
- The mouse goes to the control under the pointer in the last picture, or to the pressed one until the release. The wheel goes to the innermost control under the pointer with `TakesWheel`, such as a scroll area or a focused number field, and stays there until a new turn begins. The middle button never moves the focus. The buttons at the side press no control: their release is a shortcut with `Key.Back` or `Key.Forward` for the page under the pointer.
- A `ui.Viewport` passes its input to an `IViewportInput`, which gets the left and right button together, and the middle one when `TakesMiddleButton` is true. Movements arrive there only while a button is held. `OnPointerOver` gets the place of the pointer in each frame, or null once it has left. While `WantsPointer` is true, the window hides the pointer and sends every mouse input there. After a drag the pointer shows again where the press was, or with `KeepsPointerPlace` where it was last. F11 and Ctrl+C never get there, and Escape in fullscreen only while `TakesEscape` is true: `ui.Viewport` returns them as a `ViewportCommand`. Escape and Shift+Tab leave the viewport when nothing else uses them. The keys that a viewport uses hide the focus ring, as a mouse press does. Pass a `ViewportMenu` for a context menu over the picture, which its owner opens at any time and builds while it `IsOpen`. Pass `IViewportRows` to describe parts of the picture to automation, such as the nodes of a graph.
- A pressed key goes to the focused control and then outwards through the controls around it, until `OnInput` returns true. After that, `ui.Shortcut` gets it: in the closest page around the focus that asks for the key, then for a key with Ctrl in the first other page that does, and last in the page of the window. Tab, F10 and Alt with a letter come last.
- While a menu or the list of a dropdown is open, a key with Ctrl or Alt goes to the shortcuts first, and any other key to the menu or list. Of the keys that these don't use, only the function keys go on to the shortcuts.
- Key releases and typed text go only to the focused control. A control that takes text returns a `CaretPlace`, and leaves the character keys unused that only type. They go to no other control or shortcut, and the text follows. The text of a key that the control uses is dropped.

### Add a control

Start from `Controls/Buttons/ButtonControl.cs`: a static class with an extension method of `Ui`, and a private class with the state between builds.

- Derive the state from `PressableControl` for anything that is clicked, else from `Control`. The value belongs to the view, which passes it by `ref` if the control changes it: `if (state.IsClicked) { value = !value; }`. `IValue<T>` is for a value that somebody else owns, such as a setting.
- Get the state with `ui.Add<State>(role, name, file, line, style)`. The method takes `file` and `line` as `[CallerFilePath]` and `[CallerLineNumber]`, or two controls of a view count as the same one. Override `IsInteractive` in a `Control` that takes the pointer and the focus, as `PressableControl` does.
- For a list, derive the state from `ListControl` and the data from `ListRows`. Rows are read by index and are no controls, so a million of them is fine. `Focused` is the row where keys start, and `Selected` the only selected one. Several can be selected where `SelectsSeveral` returns true, as in a table: ask `IsSelected` and `SelectedCount` there. Where `SelectsNone` returns true, as in a tree with check boxes, rows only get the focus. While rows of a tree open or close, `ListPlace.ShownRows` has the places in the picture, and `GetRowPlace` the final one. For rows beside each other, override `HasRowsBeside`, `GetRowsPerLine` and `GetPlaceInLine`, as `GridControl` does.
- Override `Measure` and `Draw` for content that the control paints, `OnInput` for keys and drags, and `ClearResult` for the results that `OnInput` sets. `OnInput` returns whether a key, text, press or release is used, but for a move or the wheel whether the view gets a result. A control that reports a change late returns it for `FocusLost` and `ChangeRequested`. For a control made of an icon and a text, add `ItemIcon` and `ItemText` inside of `ui.Enter(state, file, line)` instead.
- Let the size come from content, padding and gaps in the `LayoutStyle`. `Theme` has the shared sizes and all colors. Sizes are at 100% scale, but `Measure`, `Draw` and `Place` use pixels: convert with `Scale.ToPixels`.
- Change the state at once, and let only the picture follow: `Fade` has the value for each frame, `PicturePlace` another place, and `PictureHeightPart` a part of the height, which moves everything below. Input and automation go by the final places.
- Set what input needs in the build, or in `Animate` when it depends on the place, as `TextField` shapes its text. Never set it in `Draw`, which leaves out a control that the picture doesn't show yet. `Draw` has to work without `Animate`, because the picture of a closing group shows controls that `Animate` leaves out.
- When a drag holds an item of the view, look for it in each build, and end the drag when it is gone, as `TabStrip.UpdateDrag` does. The mouse lets go of a removed control only after the build.
- When `UiWindow`, `Ui`, `Layout` or `Painter` calls a new method of `Control`, use `Control.Call`. An error then replaces the page of the control, and any other one ends the app.
- Return the line of the caret or the selected row from `PlaceToShow`. After a used key, the areas around scroll there.
- Paint hover, press, focus and disabled from `Look`, as `Painter.ButtonFrame` does. `Painter.FocusFrame` marks the focus of a control with another shape. A mark for the focus is never white or black, and a control whose fill or caret shows the focus already needs none.
- Describe it for automation with `Name`, `Value` or `NumberInRange`, `IsSelected`, `IsExpanded` and `ShortcutText`. `Press` handles the action `press`, and `OnAction` actions such as `set` and `select`. `SetRow` handles `set` on a row. A control that shows only an icon returns `Name` from `HiddenText`, for the tooltip.
- Show all its states in the gallery: add a `ui.Group` to one page in `App/Shell/Gallery/Pages/`, with a loop over `GalleryState.All`. Add a new page to `GalleryPages`. `GalleryTest` fails if a page allocates, or if something reaches out of it or can't be read.
- Leave the shortcut to the view, which asks for it beside the control. Only `ui.MenuItem` takes one as a parameter. The `accessKey` of `ui.Button` is no shortcut: Alt with the letter presses the button while it shows and no menu is open.

### Don't keep closed tabs in memory

A control stays as long as the page or item around it, also when `Build` leaves it out. A field that refers to a tab, view or viewer keeps that in memory too.

- Build what belongs to an object inside of `ui.Item`. Its controls go when a shown build leaves out the item, or the control around it. A control inside of an item reads its object from the item, as `TabButton` does, because a page can still hold the control as the last focused one.
- In a control that stays, clear objects of the view in `BeforeBuild`, as `ViewportControl` and `ListControl` do. What a control needs between builds, such as the rows of `DropdownBox`, goes in `OnLeftOut`.
- Check fields of `Application`, `Focus` and `Layers` too. `ClosedTabIsNotKeptInMemory` in `Tests/Viewer/Main/TabTest.cs` shows how to test it.
