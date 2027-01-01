using ValveKeyValue;
using ValveResourceFormat.ResourceTypes;

namespace Tests.Viewer
{
    /// <summary>Entities and connections without a file.</summary>
    internal static class TestEntity
    {
        public static EntityLump.Entity Create(string classname, string name, params (string Key, KVObject Value)[] properties)
        {
            var entity = new EntityLump.Entity
            {
                ParentLump = new EntityLump { Resource = new ValveResourceFormat.Resource() },
                ["classname"] = classname,
                ["targetname"] = name,
            };

            foreach (var (key, value) in properties)
            {
                entity[key] = value;
            }

            return entity;
        }

        public static EntityLump.Connection Connect(EntityLump.Entity source, string output, string target, string input) => new()
        {
            SourceEntity = source,
            OutputName = output,
            TargetName = target,
            InputName = input,
            OverrideParam = string.Empty,
            Delay = 0,
            TimesToFire = -1,
            TargetType = default,
        };
    }
}
