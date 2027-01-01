using System.Collections.Concurrent;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.IO;
using ValveResourceFormat.IO.Fgd;
using ValveResourceFormat.Renderer.Editor.Helpers;
using ValveResourceFormat.ResourceTypes;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.App.FileTypes;

/// <summary>Icons of entity classes, from the materials for the map editor of a game.</summary>
internal static class EntityIcons
{
    /// <summary>Textures of a material that can have the picture, in the order in which they count.</summary>
    private static readonly string[] TextureNames = ["g_tColorA", "g_tColorB", "g_tColorC", "g_tColor"];

    /// <summary>Loaded icons by the name of the game and the path of the material. Kept for all files, because an <see cref="Icon"/> is never freed.</summary>
    private static readonly ConcurrentDictionary<(string? Game, string Material), Icon> Icons = [];

    /// <summary>Loads the icon of a class. Slow, so call in the background.</summary>
    /// <param name="entityClass">Class that names the material in a helper.</param>
    /// <param name="fileLoader">Loader of the game, which opens and keeps the files.</param>
    /// <returns>The icon of the first helper with a picture, or null for none.</returns>
    public static Icon? Load(EntityClass entityClass, GameFileLoader fileLoader)
    {
        foreach (var helper in entityClass.Helpers)
        {
            if (!helper.Name.Equals("iconsprite", StringComparison.OrdinalIgnoreCase) || IconHelper.GetDeclaredMaterialName(helper) is not { } material)
            {
                continue;
            }

            var key = (fileLoader.GameInfo.Name, material);

            if (Icons.TryGetValue(key, out var icon))
            {
                return icon;
            }

            if (LoadMaterial(material, fileLoader) is { } loaded)
            {
                return Icons.GetOrAdd(key, loaded);
            }
        }

        return null;
    }

    private static Icon? LoadMaterial(string path, GameFileLoader fileLoader)
    {
        if (fileLoader.LoadFileCompiled(path)?.DataBlock is not Material material
            || FindTexture(material) is not { } texturePath
            || fileLoader.LoadFileCompiled(texturePath)?.DataBlock is not Texture texture)
        {
            return null;
        }

        using var picture = texture.GenerateBitmap();
        return new Icon(picture);
    }

    private static string? FindTexture(Material material)
    {
        foreach (var name in TextureNames)
        {
            if (material.TextureParams.TryGetValue(name, out var path) && !string.IsNullOrEmpty(path))
            {
                return path;
            }
        }

        return null;
    }
}
