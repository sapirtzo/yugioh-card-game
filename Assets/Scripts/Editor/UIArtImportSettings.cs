#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

/// Crisp import settings for the game's UI art and card artwork.
public class UIArtImportSettings : AssetPostprocessor
{
    public override uint GetVersion() => 3;

    void OnPreprocessTexture()
    {
        bool ui = assetPath.StartsWith("Assets/Resources/UI/");
        bool art = assetPath.StartsWith("Assets/Resources/CardArt/") || assetPath.StartsWith("Assets/Resources/Portraits/");
        if (!ui && !art) return;

        var ti = (TextureImporter)assetImporter;
        ti.textureType = TextureImporterType.Sprite;
        ti.spriteImportMode = SpriteImportMode.Single;
        ti.mipmapEnabled = false;
        ti.alphaIsTransparency = true;
        ti.wrapMode = TextureWrapMode.Clamp;
        ti.filterMode = FilterMode.Bilinear;
        ti.npotScale = TextureImporterNPOTScale.None;
        ti.textureCompression = ui ? TextureImporterCompression.Uncompressed : TextureImporterCompression.CompressedHQ;
        ti.maxTextureSize = 2048;
    }

    [MenuItem("YuGiOh/Tools/Reimport UI Art")]
    static void Reimport()
    {
        AssetDatabase.ImportAsset("Assets/Resources/UI", ImportAssetOptions.ImportRecursive | ImportAssetOptions.ForceUpdate);
    }
}
#endif
