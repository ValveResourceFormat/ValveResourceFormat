using System.Diagnostics;
using System.Drawing;
using System.Runtime.CompilerServices;
using ValveResourceFormat.App.Drawing;
using ValveResourceFormat.Renderer;
using ValveResourceFormat.Renderer.Editor.Picking;
using ValveResourceFormat.Renderer.Editor.Selection;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.Viewers;

/// <summary>
/// Objects of a 3D view that the user selects, hides and opens.
/// A click finds the object while the next frame is drawn. All public methods are for the viewer thread.
/// </summary>
internal sealed class SceneSelection
{
    private readonly ViewerValues Values;
    private readonly ViewerInput Input;
    private readonly ThreadQueue UiQueue;
    private readonly Renderer.Renderer Renderer;
    private readonly bool SelectsSeveral;

    /// <summary>Finds what is drawn at a pixel, or null while loading.</summary>
    private ScenePicker? Picker;

    /// <summary>
    /// <see cref="ViewerInput.PressCount"/> of each request that waits for the next frame, oldest first.
    /// Viewer thread only.
    /// </summary>
    private readonly Queue<int> Presses = [];

    /// <summary>Nodes that the user has hidden. Weak, because playing a map removes nodes.</summary>
    private readonly ConditionalWeakTable<SceneNode, object?> HiddenNodes = [];

    /// <summary>Whether <see cref="Selected"/> has nodes, which Escape clears.</summary>
    private readonly ViewerValue<bool> HasSelected;

    public SelectionSet Selected { get; } = new();

    /// <summary>Finds the file of what was hit, or null for none.</summary>
    public Func<PickResult, FileToOpen?> FindFile { get; }

    /// <summary>
    /// Raised on the UI thread when the user opens an object. Not raised after a newer press in the view.
    /// </summary>
    public event Action<FileToOpen>? FileOpened;

    /// <summary>Describes a node for <see cref="ObjectClicked"/>, or null for a view without details. Runs on the viewer thread.</summary>
    public Func<SceneNode, ObjectDescription>? DescribeNode { get; init; }

    /// <summary>
    /// Raised on the UI thread by <see cref="Report"/> and for each click on an object, also one with Ctrl that deselects.
    /// Passes whether a double click wants to open the details. Not raised for a click after a newer press in the view.
    /// </summary>
    public event Action<ObjectDescription, bool>? ObjectClicked;

    /// <param name="values">Values of the viewer.</param>
    /// <param name="input">Input of the view with the clicks and keys.</param>
    /// <param name="uiQueue">Queue of the UI thread.</param>
    /// <param name="renderer">Renderer with the scenes.</param>
    /// <param name="findFile">Callback for the file of what was hit, or null for none. Runs on the viewer thread.</param>
    /// <param name="selectsSeveral">Whether a click with Ctrl adds and removes objects. Otherwise Ctrl changes nothing.</param>
    public SceneSelection(ViewerValues values, ViewerInput input, ThreadQueue uiQueue, Renderer.Renderer renderer, Func<PickResult, FileToOpen?> findFile, bool selectsSeveral)
    {
        Values = values;
        Input = input;
        UiQueue = uiQueue;
        Renderer = renderer;
        FindFile = findFile;
        SelectsSeveral = selectsSeveral;
        HasSelected = values.Add(() => !Selected.IsEmpty);

        input.Clicked += OnClick;
        input.PressSelectionKey = PressKey;
        input.WalkingStarts += Clear;
    }

    /// <summary>Loads the shader that finds the objects.</summary>
    public void Load() => Picker = new ScenePicker(Renderer.RendererContext, OnPicked);

    /// <summary>Resizes the texture for the ids. The next frame sets the size again.</summary>
    public void Resize(int width, int height) => Picker!.Resize(width, height);

    /// <summary>Finds the objects of all clicks since the last frame, and selects or opens them. Call after the update of the scenes.</summary>
    public void Pick(Scene.RenderContext renderContext)
    {
        Debug.Assert(Picker != null);

        Picker.Render(Renderer, renderContext);
        Picker.DispatchResults();
    }

    public void Delete() => Picker?.Delete();

    /// <summary>Selects a node as a click does, for the tools of the automation server.</summary>
    /// <param name="node">Node to select.</param>
    /// <param name="isAdded">Whether the click has Ctrl, which adds or removes the node in a view that selects several.</param>
    public void Click(SceneNode node, bool isAdded = false)
    {
        Select(node, isAdded);

        if (DescribeNode != null)
        {
            Report(DescribeNode(node));
        }
    }

    /// <summary>Raises <see cref="ObjectClicked"/> for an object that was selected without the mouse. Opens no details.</summary>
    public void Report(ObjectDescription description) => UiQueue.Post(() => ObjectClicked?.Invoke(description, false));

    private void OnClick(ViewerClick click)
    {
        var press = Input.PressCount;

        Values.Send(() =>
        {
            Debug.Assert(Picker != null);

            var position = click.Position ?? new Point(Picker.Texture.Width / 2, Picker.Texture.Height / 2);
            var modifiers = click.HasCtrl ? PickModifiers.Control : PickModifiers.None;

            if (click.IsDouble && !click.HasCtrl)
            {
                // Selects the object too
                Request(PickIntent.Details);
                return;
            }

            Request(PickIntent.Select);

            if (click.IsDouble)
            {
                Request(PickIntent.Open);
            }

            void Request(PickIntent intent)
            {
                Presses.Enqueue(press);
                Picker.Request(new PickRequest(position.X, position.Y, intent, modifiers));
            }
        });
    }

    /// <summary>Handles a key of <see cref="ViewerInput.PressSelectionKey"/>. UI thread only.</summary>
    private bool PressKey(Key key)
    {
        switch (key)
        {
            case Key.Escape when !HasSelected.Value:
                return false;

            case Key.Escape:
                Clear();
                return true;

            case Key.U:
                Values.Send(ShowHidden);
                return true;

            case Key.Delete:
                Values.Send(ToggleOrShowHidden);
                return true;

            default:
                Values.Send(ToggleSelected);
                return true;
        }
    }

    /// <summary>Clears the selection. UI thread only.</summary>
    private void Clear() => HasSelected.Set(false, Selected.Clear);

    private void ToggleOrShowHidden()
    {
        if (Selected.IsEmpty)
        {
            ShowHidden();
        }
        else
        {
            ToggleSelected();
        }
    }

    /// <summary>Hides each selected node, or shows a hidden one again.</summary>
    private void ToggleSelected()
    {
        foreach (var node in Selected.Nodes)
        {
            node.Visible = !node.Visible;

            if (node.Visible)
            {
                HiddenNodes.Remove(node);
            }
            else
            {
                HiddenNodes.AddOrUpdate(node, null);
            }
        }
    }

    private void ShowHidden()
    {
        foreach (var (node, _) in HiddenNodes)
        {
            node.Visible = true;
        }

        HiddenNodes.Clear();
    }

    private void OnPicked(PickResult result)
    {
        var press = Presses.Dequeue();

        if (result.HitNothing)
        {
            Selected.Clear();
            return;
        }

        if (result.Intent == PickIntent.Open)
        {
            if (FindFile(result) is { } file)
            {
                PostUnlessPressed(press, () => FileOpened?.Invoke(file));
            }

            return;
        }

        if (Renderer.FindPickedNode(result) is not { } node)
        {
            return;
        }

        Select(node, isAdded: result.Has(PickModifiers.Control));

        if (DescribeNode != null)
        {
            var description = DescribeNode(node);
            var opensDetails = result.Intent == PickIntent.Details;
            PostUnlessPressed(press, () => ObjectClicked?.Invoke(description, opensDetails));
        }
    }

    private void Select(SceneNode node, bool isAdded)
    {
        if (isAdded && SelectsSeveral)
        {
            Selected.Toggle(node);
        }
        else
        {
            Selected.Select(node);
        }
    }

    /// <summary>Runs an action on the UI thread, unless the user has pressed a button in the view again.</summary>
    /// <param name="press">Value of <see cref="ViewerInput.PressCount"/> at the click.</param>
    /// <param name="action">Action to run.</param>
    private void PostUnlessPressed(int press, Action action) => UiQueue.Post(() =>
    {
        if (press == Input.PressCount)
        {
            action();
        }
    });
}
