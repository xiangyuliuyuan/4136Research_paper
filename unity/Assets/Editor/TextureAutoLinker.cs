using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>
/// One-click automatic matching of FBX materials to textures.
/// Rule: textures are named <MaterialName>_<TextureType>.png, e.g. Floor_Base_Color.png / Floor_Normal.png / Floor_Roughness.png.
/// Supported texture type suffixes:
///   _Base_Color → BaseMap (base color)
///   _Normal / _Normal_OpenGL → BumpMap (normal, automatically set as Normal Map)
///   _Metallic → MetallicGlossMap (metallic)
///   _Mixed_AO / _AO → OcclusionMap (ambient occlusion)
///   _Emissive → EmissionMap (emissive)
///   _Roughness / _Height / _Opacity are not auto-processed for now (Unity's roughness must be inverted into the smoothness channel; adjust manually)
/// </summary>
public static class TextureAutoLinker
{
    private const string ClassroomFbx =
        "Assets/the-japanese-school-classroom/source/The Japanese School Classroom/The Japanese School Classroom.fbx";
    private const string ClassroomTextures = "Assets/the-japanese-school-classroom/textures";

    [MenuItem("Tools/PDEyeTracking/自动匹配教室贴图")]
    public static void AutoLinkClassroom()
    {
        AutoLink(ClassroomFbx, ClassroomTextures);
    }

    [MenuItem("Tools/PDEyeTracking/自动匹配贴图（选中FBX）")]
    public static void AutoLinkSelected()
    {
        var obj = Selection.activeObject;
        if (obj == null)
        {
            Debug.LogWarning("[TextureAutoLinker] 请先在 Project 窗口选中一个 FBX 文件");
            return;
        }
        string fbxPath = AssetDatabase.GetAssetPath(obj);
        if (string.IsNullOrEmpty(fbxPath) || !fbxPath.ToLower().EndsWith(".fbx"))
        {
            Debug.LogWarning("[TextureAutoLinker] 选中的不是 FBX 文件：" + fbxPath);
            return;
        }

        string texturesFolder = FindTexturesFolder(fbxPath);
        if (string.IsNullOrEmpty(texturesFolder))
        {
            Debug.LogWarning("[TextureAutoLinker] 没找到同级 textures 文件夹，请确认贴图和 FBX 放在一起");
            return;
        }
        AutoLink(fbxPath, texturesFolder);
    }

    /// <summary>Matches textures to all materials of the given FBX. fbxPath=FBX path, texturesFolder=textures folder path.</summary>
    public static void AutoLink(string fbxPath, string texturesFolder)
    {
        if (string.IsNullOrEmpty(fbxPath) || string.IsNullOrEmpty(texturesFolder)) return;

        var embedded = AssetDatabase.LoadAllAssetsAtPath(fbxPath).OfType<Material>().ToArray();
        if (embedded.Length == 0)
        {
            Debug.LogWarning("[TextureAutoLinker] 未在 FBX 里找到材质，请先让 Unity 导入该 FBX");
            return;
        }

        // Extract into a standalone Materials folder: embedded materials are reset when the FBX is re-imported at build, so standalone .mat assets are needed to keep the textures
        string materialsFolder = Path.GetDirectoryName(fbxPath).Replace('\\', '/') + "/Materials";
        EnsureFolder(materialsFolder);

        var texPaths = AssetDatabase.FindAssets("t:Texture2D", new[] { texturesFolder })
            .Select(AssetDatabase.GUIDToAssetPath).ToArray();

        int linked = 0;
        foreach (var mat in embedded)
        {
            string matPath = materialsFolder + "/" + mat.name + ".mat";
            var extracted = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (extracted == null)
            {
                extracted = new Material(mat);
                AssetDatabase.CreateAsset(extracted, matPath);
            }
            if (LinkMaterial(extracted, mat.name, texPaths)) linked++;
            EditorUtility.SetDirty(extracted);
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log($"[TextureAutoLinker] 完成：{linked}/{embedded.Length} 个材质已抽取并匹配贴图（在 {materialsFolder}）");
    }

    private static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = Path.GetDirectoryName(path).Replace('\\', '/');
        string leaf = Path.GetFileName(path);
        AssetDatabase.CreateFolder(parent, leaf);
    }

    private static bool LinkMaterial(Material mat, string matName, string[] texPaths)
    {
        string norm = Normalize(matName);
        if (string.IsNullOrEmpty(norm)) return false;

        bool any = false;
        foreach (var texPath in texPaths)
        {
            string texName = Normalize(Path.GetFileNameWithoutExtension(texPath));
            if (!texName.StartsWith(norm + "_")) continue;

            string suffix = texName.Substring(norm.Length + 1); // strip "<MaterialName>_"
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
            if (tex == null) continue;

            if (suffix == "base_color")
            {
                mat.SetTexture("_BaseMap", tex);
                any = true;
            }
            else if (suffix == "normal" || suffix == "normal_opengl")
            {
                SetTextureAsNormalMap(texPath);
                mat.SetTexture("_BumpMap", tex);
                mat.EnableKeyword("_NORMALMAP");
                any = true;
            }
            else if (suffix == "metallic")
            {
                mat.SetTexture("_MetallicGlossMap", tex);
                mat.EnableKeyword("_METALLICSPECGLOSSMAP");
                any = true;
            }
            else if (suffix == "mixed_ao" || suffix == "ao")
            {
                mat.SetTexture("_OcclusionMap", tex);
                mat.EnableKeyword("_OCCLUSIONMAP");
                any = true;
            }
            else if (suffix == "emissive")
            {
                mat.SetTexture("_EmissionMap", tex);
                mat.EnableKeyword("_EMISSION");
                any = true;
            }
        }
        return any;
    }

    private static string Normalize(string name)
    {
        return name.ToLower().Replace(' ', '_').Replace("(instance)", "").Trim();
    }

    private static void SetTextureAsNormalMap(string texPath)
    {
        var importer = AssetImporter.GetAtPath(texPath) as TextureImporter;
        if (importer != null && importer.textureType != TextureImporterType.NormalMap)
        {
            importer.textureType = TextureImporterType.NormalMap;
            importer.SaveAndReimport();
        }
    }

    private static string FindTexturesFolder(string fbxPath)
    {
        string dir = Path.GetDirectoryName(fbxPath).Replace('\\', '/');

        // Sibling textures folder
        string sibling = dir + "/../textures";
        if (AssetDatabase.IsValidFolder(sibling)) return sibling;

        // textures folder in the FBX's directory
        sibling = dir + "/textures";
        if (AssetDatabase.IsValidFolder(sibling)) return sibling;

        // One more level up for textures
        sibling = dir + "/../../textures";
        if (AssetDatabase.IsValidFolder(sibling)) return sibling;

        return null;
    }
}
