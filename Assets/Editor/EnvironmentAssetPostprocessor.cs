using UnityEditor;
using UnityEditor.AssetImporters;
using UnityEngine;

// Import-time settings for the free CC0 environment art dropped into
// Assets/Art/Environment and Assets/Art/Textures/Ground (Kenney Nature Kit
// models, Poly Haven ground texture). Keeps everything mobile-friendly by
// default instead of relying on manually-tweaked per-asset import settings:
// FBX materials get remapped from Standard to URP/Lit and shared by name
// across all models (Kenney kits reuse a handful of flat colors per
// material name), and the ground texture gets compressed instead of
// imported at full uncompressed size.
public class EnvironmentAssetPostprocessor : AssetPostprocessor
{
    const string ModelsFolder = "Assets/Art/Environment/Models";
    const string GroundTextureFolder = "Assets/Art/Textures/Ground";

    void OnPreprocessModel()
    {
        if (!assetPath.Replace('\\', '/').StartsWith(ModelsFolder)) return;

        ModelImporter importer = (ModelImporter)assetImporter;
        importer.materialLocation = ModelImporterMaterialLocation.External;
        importer.materialSearch = ModelImporterMaterialSearch.RecursiveUp;
        importer.animationType = ModelImporterAnimationType.None;
        importer.importAnimation = false;
        importer.meshCompression = ModelImporterMeshCompression.Medium;
        importer.optimizeMeshPolygons = true;
        importer.optimizeMeshVertices = true;
        importer.isReadable = false;
        importer.importNormals = ModelImporterNormals.Import;
        importer.importTangents = ModelImporterTangents.None;
    }

    void OnPreprocessMaterialDescription(MaterialDescription description, Material material, AnimationClip[] animations)
    {
        if (!assetPath.Replace('\\', '/').StartsWith(ModelsFolder)) return;

        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
        if (urpLit == null) return;

        Vector4 diffuse = new Vector4(0.8f, 0.8f, 0.8f, 1f);
        description.TryGetProperty("DiffuseColor", out diffuse);

        material.shader = urpLit;
        material.SetColor("_BaseColor", new Color(diffuse.x, diffuse.y, diffuse.z, 1f));
        material.SetFloat("_Smoothness", 0.1f);
        material.SetFloat("_Metallic", 0f);
        material.enableInstancing = true;
    }

    void OnPreprocessTexture()
    {
        if (!assetPath.Replace('\\', '/').StartsWith(GroundTextureFolder)) return;

        TextureImporter importer = (TextureImporter)assetImporter;
        importer.textureType = TextureImporterType.Default;
        importer.mipmapEnabled = true;
        importer.wrapMode = TextureWrapMode.Repeat;
        importer.maxTextureSize = 1024;
        importer.textureCompression = TextureImporterCompression.Compressed;

        TextureImporterPlatformSettings androidSettings = importer.GetPlatformTextureSettings("Android");
        androidSettings.overridden = true;
        androidSettings.maxTextureSize = 1024;
        androidSettings.format = TextureImporterFormat.ASTC_6x6;
        importer.SetPlatformTextureSettings(androidSettings);
    }
}
