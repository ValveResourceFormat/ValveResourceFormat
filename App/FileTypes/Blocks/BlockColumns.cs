using ValveResourceFormat.ResourceTypes;
using ValveResourceFormat.UI.Controls;
using static ValveResourceFormat.Blocks.ResourceIntrospectionManifest;

namespace ValveResourceFormat.App.FileTypes;

/// <summary>Columns for the structs, enums and images of a block, titled like their properties.</summary>
internal static class BlockColumns
{
    public static readonly TableColumn<ResourceDiskStruct>[] Structs =
    [
        TableColumn.CreateNumber<ResourceDiskStruct>("IntrospectionVersion", static item => item.IntrospectionVersion, 5),
        TableColumn.CreateNumber<ResourceDiskStruct>("Id", static item => item.Id, 10),
        new("Name", static (item, ref text) => text.AppendLiteral(item.Name)),
        TableColumn.CreateNumber<ResourceDiskStruct>("DiskCrc", static item => item.DiskCrc, 10),
        TableColumn.CreateNumber<ResourceDiskStruct>("UserVersion", static item => item.UserVersion, 5),
        TableColumn.CreateNumber<ResourceDiskStruct>("DiskSize", static item => item.DiskSize, 5),
        TableColumn.CreateNumber<ResourceDiskStruct>("Alignment", static item => item.Alignment, 5),
        TableColumn.CreateNumber<ResourceDiskStruct>("BaseStructId", static item => item.BaseStructId, 10),
        TableColumn.CreateNumber<ResourceDiskStruct>("StructFlags", static item => item.StructFlags, 5),
    ];

    public static readonly TableColumn<ResourceDiskEnum>[] Enums =
    [
        TableColumn.CreateNumber<ResourceDiskEnum>("IntrospectionVersion", static item => item.IntrospectionVersion, 5),
        TableColumn.CreateNumber<ResourceDiskEnum>("Id", static item => item.Id, 10),
        new("Name", static (item, ref text) => text.AppendLiteral(item.Name)),
        TableColumn.CreateNumber<ResourceDiskEnum>("DiskCrc", static item => item.DiskCrc, 10),
        TableColumn.CreateNumber<ResourceDiskEnum>("UserVersion", static item => item.UserVersion, 5),
    ];

    public static readonly TableColumn<Panorama.ImageEntry>[] Images =
    [
        new("Name", static (image, ref text) => text.AppendLiteral(image.Name)),
        TableColumn.CreateNumber<Panorama.ImageEntry>("Width", static image => image.Width, 5),
        TableColumn.CreateNumber<Panorama.ImageEntry>("Height", static image => image.Height, 5),
        TableColumn.CreateNumber<Panorama.ImageEntry>("CRC32", static image => image.CRC32, 10),
    ];
}
