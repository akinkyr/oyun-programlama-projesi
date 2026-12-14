#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

namespace BombTag.Editor
{
    /// <summary>
    /// Imports the game's 2D art as sprites with no manual setup:
    ///  - pixel art (Assets/Resources/Bomb/, Assets/Resources/Abilities/Pixel/): crisp point filtering, no mipmaps
    ///  - smooth icons (Assets/Resources/Abilities/Smooth/): bilinear filtering with mipmaps
    /// </summary>
    public sealed class BombAssetImporter : AssetPostprocessor
    {
        static readonly string[] PixelFolders = { "Assets/Resources/Bomb/", "Assets/Resources/Abilities/Pixel/" };
        static readonly string[] SmoothFolders = { "Assets/Resources/Abilities/Smooth/" };

        void OnPreprocessTexture()
        {
            bool pixel = StartsWithAny(assetPath, PixelFolders);
            bool smooth = StartsWithAny(assetPath, SmoothFolders);
            if (!pixel && !smooth) return;

            var ti = (TextureImporter)assetImporter;
            ti.textureType = TextureImporterType.Sprite;
            ti.spriteImportMode = SpriteImportMode.Single;
            ti.textureCompression = TextureImporterCompression.Uncompressed;
            ti.alphaIsTransparency = true;
            ti.wrapMode = TextureWrapMode.Clamp;
            if (pixel)
            {
                ti.spritePixelsPerUnit = 32f;
                ti.filterMode = FilterMode.Point;
                ti.mipmapEnabled = false;
            }
            else
            {
                ti.spritePixelsPerUnit = 256f;
                ti.filterMode = FilterMode.Bilinear;
                ti.mipmapEnabled = true;
            }
        }

        static bool StartsWithAny(string path, string[] prefixes)
        {
            foreach (var p in prefixes)
                if (path.StartsWith(p)) return true;
            return false;
        }
    }
}
#endif
