using ValveResourceFormat.App.Drawing;
using ValveResourceFormat.Renderer.Editor;
using ValveResourceFormat.Renderer.Entities;
using ValveResourceFormat.ResourceTypes;

namespace ValveResourceFormat.App.Viewers;

/// <summary>Logic of the entities in a map, which the user plays, pauses and stops. Walking plays a stopped map.</summary>
internal sealed class MapSimulation
{
    private readonly ViewerValues Values;
    private readonly ViewerInput Input;
    private readonly EntitySystem Entities;
    private readonly ToolsVisibility Tools;
    private readonly Action<SimulationState> Respawn;

    private readonly ViewerValue<SimulationState> StateValue;

    /// <summary>State on the viewer thread, published as <see cref="State"/>.</summary>
    private SimulationState AppliedState;

    /// <summary>Whether the tools showed before Play has hidden them.</summary>
    private bool ShowedToolsBeforePlay;

    /// <summary>State for the buttons, with a choice that the viewer hasn't applied yet. UI thread only.</summary>
    public SimulationState State => StateValue.Value;

    /// <summary>Whether the logic of the map runs. Viewer thread only.</summary>
    public bool IsPlaying => AppliedState == SimulationState.Playing;

    /// <summary>Text for the upper edge of the picture, or null while stopped. Viewer thread only.</summary>
    public string? Label => AppliedState switch
    {
        SimulationState.Playing => "PLAY MODE",
        SimulationState.Paused => "PLAY MODE (PAUSED)",
        _ => null,
    };

    /// <param name="values">Values of the viewer.</param>
    /// <param name="input">Input of the view, which starts and stops walking.</param>
    /// <param name="entities">Entities of the map.</param>
    /// <param name="tools">Filter for tools materials, which Play turns off until Stop.</param>
    /// <param name="respawn">Callback for the viewer thread that spawns all entities again for the new state, when the map starts or stops.</param>
    public MapSimulation(ViewerValues values, ViewerInput input, EntitySystem entities, ToolsVisibility tools, Action<SimulationState> respawn)
    {
        Values = values;
        Input = input;
        Entities = entities;
        Tools = tools;
        Respawn = respawn;
        StateValue = values.Add(() => AppliedState, Apply);
        input.WalkingStarts += PlayIfStopped;
    }

    /// <summary>Plays, pauses or stops the map. Stopping also ends walking. UI thread only.</summary>
    public void Set(SimulationState state)
    {
        if (state == SimulationState.Stopped)
        {
            Input.SetWalking(false);
        }

        StateValue.Set(state);
    }

    /// <summary>
    /// Sends the input of a connection to the target, with the player as activator. Ignores the delay and the limit of the connection.
    /// A paused map runs the input once the map goes on. UI thread only.
    /// </summary>
    public void Fire(EntityLump.Connection connection) => Values.Send(() => Entities.QueueConnection(connection, Entities.Player));

    private void PlayIfStopped()
    {
        if (State == SimulationState.Stopped)
        {
            StateValue.Set(SimulationState.Playing);
        }
    }

    private void Apply(SimulationState state)
    {
        if (state == AppliedState)
        {
            return;
        }

        var starts = AppliedState == SimulationState.Stopped;
        var stops = state == SimulationState.Stopped;
        AppliedState = state;

        // Before the entities spawn, so that the game hides the disabled ones
        Entities.Enabled = state == SimulationState.Playing;

        if (starts)
        {
            ShowedToolsBeforePlay = Tools.ShowTools;
            Tools.ShowTools = false;
        }
        else if (stops)
        {
            Tools.ShowTools = ShowedToolsBeforePlay;
        }

        if (starts || stops)
        {
            Respawn(state);
        }
    }
}
