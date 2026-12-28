using System.IO;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// One-click generation of the "Virtual Classroom Visual Sequence Monitoring" scene.
/// Menu: Tools/PDEyeTracking/Generate Classroom Monitoring Scene
/// Generates: XR Origin + primitive-geometry classroom (floor/four walls/desk) + front-wall blackboard screen (world-space Canvas showing words) + task manager.
/// </summary>
public static class ClassroomSceneBuilder
{
    private const string MenuPath = "Tools/PDEyeTracking/生成 课堂监控场景";
    private const string ScenePath = "Assets/Scenes/ClassroomMonitorScene.unity";
    private const string MaterialsFolder = "Assets/Materials";

    [MenuItem(MenuPath)]
    public static void BuildScene()
    {
        if (Application.isPlaying)
        {
            Debug.LogError("[ClassroomBuilder] 请先退出播放模式再生成场景。");
            return;
        }

        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        // 1. XR Origin
        GameObject xrOrigin = InstantiateXROrigin();
        if (xrOrigin == null) return;
        xrOrigin.transform.position = new Vector3(0f, CameraHeightOffset, 0f); // Raise the viewpoint
        Transform mainCamera = FindChild(xrOrigin.transform, "Main Camera");
        if (mainCamera == null) mainCamera = FindChild(xrOrigin.transform, "MainCamera");
        if (mainCamera != null)
        {
            mainCamera.gameObject.tag = "MainCamera";
            if (mainCamera.GetComponent<AudioListener>() == null)
                mainCamera.gameObject.AddComponent<AudioListener>();
        }

        // 2. Classroom
        BuildClassroom();

        // 3. Blackboard screen (world-space Canvas)
        GameObject ui = BuildScreen();

        // 4. Task manager
        GameObject managers = new GameObject("ClassroomManager");
        var task = managers.AddComponent<ClassroomMonitorTaskManager>();

        // 5. Resident managers (duplicate instances are destroyed automatically if already resident from the main flow)
        new GameObject("EyeTrackingManager").AddComponent<EyeTrackingManager>();
        new GameObject("DataStorageManager").AddComponent<DataStorageManager>();
        new GameObject("VoicePromptManager").AddComponent<VoicePromptManager>();
        new GameObject("StatusUpdateManager").AddComponent<StatusUpdateManager>();

        // 6. Wire-up
        SetField(task, "wordText", ui.transform.Find("WordText").GetComponent<TextMeshProUGUI>());
        SetField(task, "instructionText", ui.transform.Find("InstructionText").GetComponent<TextMeshProUGUI>());
        SetField(task, "maskText", ui.transform.Find("MaskText").GetComponent<TextMeshProUGUI>());

        ui.transform.Find("WordText").gameObject.SetActive(false);
        ui.transform.Find("InstructionText").gameObject.SetActive(false);
        ui.transform.Find("MaskText").gameObject.SetActive(false);

        // 7. Save
        EditorSceneManager.SaveScene(scene, ScenePath);
        Debug.Log($"[ClassroomBuilder] 场景已保存到 {ScenePath}");
    }

    // ==================== Classroom ====================

    private const string ClassroomModelPath =
        "Assets/the-japanese-school-classroom/source/The Japanese School Classroom/The Japanese School Classroom.fbx";

    // Classroom and screen both rotated right 90 degrees (if it is reversed, change 90 to -90)
    private static readonly Quaternion ClassroomRotation = Quaternion.Euler(0f, 90f, 0f);

    // Raise the viewpoint (meters) to avoid the desk blocking the view; adjust as needed
    private const float CameraHeightOffset = 0.5f;

    // Blackboard world position found from the FBX (default used when not found)
    private static Vector3 blackboardPos = new Vector3(0f, 1.6f, 3.2f);

    private static void BuildClassroom()
    {
        // Prefer the downloaded "Japanese School Classroom" FBX model
        GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(ClassroomModelPath);
        if (model != null)
        {
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(model);
            instance.name = "Classroom";
            instance.transform.position = Vector3.zero;
            instance.transform.localScale = Vector3.one;
            instance.transform.rotation = ClassroomRotation;
            ReplaceWithTexturedMaterials(instance); // Replace embedded materials with standalone textured materials
            FindBlackboard(instance);               // Locate the blackboard position for text alignment
            Debug.Log("[ClassroomBuilder] 已使用教室 FBX 模型（如位置/缩放/朝向不对，在场景里手动调 Classroom 物体）");
            return;
        }

        Debug.LogWarning("[ClassroomBuilder] 未找到教室 FBX，退回基础几何体教室");
        BuildPrimitiveClassroom();
    }

    /// <summary>Finds the blackboard object in the classroom model and records its world position (for text alignment).
    /// Uses the Renderer's bounding-box center, because the FBX blackboard's Transform may be at the origin while the geometry actually sits on the wall.</summary>
    private static void FindBlackboard(GameObject classroom)
    {
        foreach (var r in classroom.GetComponentsInChildren<Renderer>(true))
        {
            string n = r.name.ToLower();
            if (n.Contains("blackboard") || n.Contains("board"))
            {
                blackboardPos = r.bounds.center;
                Debug.Log("[ClassroomBuilder] 找到黑板 " + r.name + " 包围盒中心=" + r.bounds.center);
                return;
            }
        }

        // Fallback: use the Transform position
        foreach (var t in classroom.GetComponentsInChildren<Transform>(true))
        {
            string n = t.name.ToLower();
            if (n.Contains("blackboard") || n.Contains("board"))
            {
                blackboardPos = t.position;
                Debug.Log("[ClassroomBuilder] 黑板 Transform 位置=" + t.position);
                return;
            }
        }
        Debug.LogWarning("[ClassroomBuilder] 未找到黑板对象，文字使用默认位置");
    }

    /// <summary>Replaces the embedded materials on the FBX instance with standalone textured materials from the Materials folder (so textures are not lost after build).</summary>
    private static void ReplaceWithTexturedMaterials(GameObject model)
    {
        string materialsFolder = Path.GetDirectoryName(ClassroomModelPath).Replace('\\', '/') + "/Materials";
        foreach (var r in model.GetComponentsInChildren<Renderer>(true))
        {
            var mats = r.sharedMaterials;
            bool changed = false;
            for (int i = 0; i < mats.Length; i++)
            {
                if (mats[i] == null) continue;
                string matName = mats[i].name.Replace(" (Instance)", "");
                var texMat = AssetDatabase.LoadAssetAtPath<Material>(materialsFolder + "/" + matName + ".mat");
                if (texMat != null)
                {
                    mats[i] = texMat;
                    changed = true;
                }
            }
            if (changed) r.sharedMaterials = mats;
        }
    }

    private static void BuildPrimitiveClassroom()
    {
        var room = new GameObject("Classroom");

        CreateBox(room.transform, "Floor", new Vector3(8f, 0.1f, 8f), new Vector3(0f, -0.05f, 0f),
            "FloorMat", new Color(0.55f, 0.5f, 0.45f));
        CreateBox(room.transform, "FrontWall", new Vector3(8f, 3f, 0.1f), new Vector3(0f, 1.5f, 4f),
            "WallMat", new Color(0.85f, 0.83f, 0.78f));
        CreateBox(room.transform, "BackWall", new Vector3(8f, 3f, 0.1f), new Vector3(0f, 1.5f, -4f),
            "WallMat", new Color(0.85f, 0.83f, 0.78f));
        CreateBox(room.transform, "LeftWall", new Vector3(0.1f, 3f, 8f), new Vector3(-4f, 1.5f, 0f),
            "WallMat", new Color(0.82f, 0.8f, 0.75f));
        CreateBox(room.transform, "RightWall", new Vector3(0.1f, 3f, 8f), new Vector3(4f, 1.5f, 0f),
            "WallMat", new Color(0.82f, 0.8f, 0.75f));
        CreateBox(room.transform, "Desk", new Vector3(1.5f, 0.8f, 0.8f), new Vector3(0f, 0.4f, 1.6f),
            "DeskMat", new Color(0.6f, 0.4f, 0.25f));
    }

    private static void CreateBox(Transform parent, string name, Vector3 scale, Vector3 pos, string matName, Color color)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        go.transform.SetParent(parent);
        go.transform.localScale = scale;
        go.transform.position = pos;
        var renderer = go.GetComponent<Renderer>();
        renderer.sharedMaterial = CreateColorMaterial(matName, color);
    }

    // ==================== Blackboard Screen ====================

    private static GameObject BuildScreen()
    {
        // Only word text, shown directly on the classroom's built-in blackboard (no separate dark background panel)
        var canvasGO = new GameObject("Canvas", typeof(RectTransform));
        var canvas = canvasGO.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.GetComponent<RectTransform>().sizeDelta = new Vector2(2200f, 1200f);
        canvasGO.transform.localScale = Vector3.one * 0.001f; // 1 unit = 1mm

        // Place the text 0.1m directly in front of the FBX blackboard (facing the participant)
        Vector3 bb = blackboardPos;
        Vector3 eye = new Vector3(0f, bb.y, 0f);
        Vector3 toEye = (eye - bb).normalized;
        if (toEye.magnitude < 0.001f) toEye = Vector3.back;
        Vector3 canvasPos = bb + toEye * 0.1f;
        canvasGO.transform.position = canvasPos;
        canvasGO.transform.rotation = Quaternion.LookRotation(canvasPos - eye);

        // Word (large centered text)
        var word = CreateTMPText("WordText", canvasGO.transform, "", 160f, Color.white, TextAlignmentOptions.Center);
        SetRect(word.rectTransform, Vector2.zero, new Vector2(1400f, 500f));

        // Mask (shown after the word disappears, centered)
        var mask = CreateTMPText("MaskText", canvasGO.transform, "XXXX", 160f, Color.white, TextAlignmentOptions.Center);
        SetRect(mask.rectTransform, Vector2.zero, new Vector2(1400f, 500f));

        // Instruction (below)
        var instruction = CreateTMPText("InstructionText", canvasGO.transform, "", 80f, Color.white, TextAlignmentOptions.Center);
        SetRect(instruction.rectTransform, new Vector2(0f, -350f), new Vector2(1800f, 160f));

        return canvasGO;
    }

    // ==================== Utilities ====================

    private static Material CreateColorMaterial(string name, Color color)
    {
        string path = Path.Combine(MaterialsFolder, name + ".mat").Replace('\\', '/');
        var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (existing != null) return existing;

        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) shader = Shader.Find("Standard");
        if (shader == null) shader = Shader.Find("Unlit/Color");
        var mat = new Material(shader);
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
        if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
        AssetDatabase.CreateAsset(mat, path);
        return mat;
    }

    private static TMP_FontAsset chineseFontAsset;

    private static TMP_FontAsset ResolveChineseFont()
    {
        if (chineseFontAsset != null) return chineseFontAsset;
        chineseFontAsset = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/MSYH SDF.asset");
        if (chineseFontAsset == null)
            chineseFontAsset = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/TextMesh Pro/Fonts/MSYH SDF.asset");
        if (chineseFontAsset == null)
            chineseFontAsset = TMP_Settings.defaultFontAsset;
        return chineseFontAsset;
    }

    private static TextMeshProUGUI CreateTMPText(string name, Transform parent, string text, float fontSize, Color color, TextAlignmentOptions align)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var tmp = go.AddComponent<TextMeshProUGUI>();
        tmp.text = text;
        tmp.fontSize = fontSize;
        tmp.color = color;
        tmp.alignment = align;
        var font = ResolveChineseFont();
        if (font != null) tmp.font = font;
        return tmp;
    }

    private static void SetRect(RectTransform rt, Vector2 anchoredPos, Vector2 size)
    {
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = anchoredPos;
        rt.sizeDelta = size;
    }

    private static GameObject InstantiateXROrigin()
    {
        string[] guids = AssetDatabase.FindAssets("Complete XR Origin Set Up Variant Variant t:Prefab");
        string path = null;
        foreach (var g in guids)
        {
            string p = AssetDatabase.GUIDToAssetPath(g);
            if (p.Contains("Assets/Prefabs/CharacterController/")) { path = p; break; }
            if (path == null) path = p;
        }
        if (path == null)
        {
            guids = AssetDatabase.FindAssets("XR Origin t:Prefab");
            foreach (var g in guids)
            {
                string p = AssetDatabase.GUIDToAssetPath(g);
                if (path == null) path = p;
            }
        }
        if (path == null)
        {
            Debug.LogError("[ClassroomBuilder] 未找到 XR Origin 预制件，已中止生成。");
            return null;
        }

        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        instance.name = "XR Origin";
        Debug.Log("[ClassroomBuilder] 已实例化 XR Origin: " + path);
        return instance;
    }

    private static Transform FindChild(Transform root, string name)
    {
        if (root == null) return null;
        if (root.name == name) return root;
        for (int i = 0; i < root.childCount; i++)
        {
            var r = FindChild(root.GetChild(i), name);
            if (r != null) return r;
        }
        return null;
    }

    private static void SetField(UnityEngine.Object target, string field, object value)
    {
        if (target == null) return;
        var so = new SerializedObject(target);
        var prop = so.FindProperty(field);
        if (prop == null)
        {
            Debug.LogWarning($"[ClassroomBuilder] 字段 {target.GetType().Name}.{field} 未找到");
            return;
        }
        if (value is UnityEngine.Object o) prop.objectReferenceValue = o;
        else if (value is int i) prop.intValue = i;
        else if (value is float f) prop.floatValue = f;
        so.ApplyModifiedProperties();
    }
}
