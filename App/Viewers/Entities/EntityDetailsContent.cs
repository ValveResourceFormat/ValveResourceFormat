using System.Threading.Tasks;
using ValveResourceFormat.ResourceTypes;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Controls;

namespace ValveResourceFormat.App.Viewers;

/// <summary>Title and rows that <see cref="EntityDetails"/> shows for one entity or part of a map. New rows for each one begin at the top and unsorted.</summary>
/// <param name="title">Heading of the details.</param>
/// <param name="jobs">Owner of the sorting.</param>
/// <param name="firesConnections">Whether the connections have a button to fire them.</param>
internal sealed class EntityDetailsContent(string title, JobOwner jobs, bool firesConnections)
{
    public string Title { get; } = title;

    /// <summary>Entities that the links in the tables can lead to.</summary>
    public IReadOnlyList<EntityLump.Entity> Entities { get; private set; } = [];

    public TableRows<EntityProperty> Properties { get; } = new(jobs, EntityProperty.Columns, isForReading: true);

    /// <summary>Connections that the entity fires.</summary>
    public TableRows<EntityLump.Connection> Outputs { get; } = new(jobs, firesConnections ? ConnectionColumns.OutputsToFire : ConnectionColumns.Outputs, isForReading: true);

    /// <summary>Connections of all entities that fire an input of the entity.</summary>
    public TableRows<EntityLump.Connection> Inputs { get; } = new(jobs, firesConnections ? ConnectionColumns.InputsToFire : ConnectionColumns.Inputs, isForReading: true);

    /// <summary>Properties of other entities that name the entity.</summary>
    public TableRows<EntityReference> References { get; } = new(jobs, EntityReference.Columns, isForReading: true);

    /// <summary>Fills the tables, and waits until they can show.</summary>
    /// <param name="description">Entity or part of a map to read.</param>
    /// <param name="job">Job that does the work.</param>
    public async Task LoadAsync(ObjectDescription description, Job job)
    {
        Entities = description.Entities;
        var properties = new List<EntityProperty>();

        if (description.Entity is { } entity)
        {
            var entities = description.Entities;
            properties.AddRange(await job.Run(() => EntityProperty.ReadAll(entity)));
            var inputs = await job.Run(() => entity.GetInputConnections(entities).ToArray());
            var references = await job.Run(() => EntityReference.FindAll(entity, entities, job.Token));

            Outputs.Show([.. entity.Connections ?? []]);
            Inputs.Show(inputs);
            References.Show(references);
        }

        if (description.ReadMapRows != null)
        {
            properties.AddRange(await job.Run(description.ReadMapRows));
        }

        Properties.Show([.. properties]);
        await job.Wait(Task.WhenAll(Properties.Sorted, Outputs.Sorted, Inputs.Sorted, References.Sorted));
    }
}
