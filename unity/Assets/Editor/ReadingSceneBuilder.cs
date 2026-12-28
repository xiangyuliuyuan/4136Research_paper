using System.IO;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// One-click generation of the personal reading scene (Scene 4, pure reading with no questions).
/// Menu: Tools/PDEyeTracking/Generate Personal Reading Scene
/// Generates: XR Origin + Japanese school classroom FBX + a light-gray screen in front of the blackboard, the same size as the blackboard (title/body/ready screen) + task manager.
/// The camera (participant start position) faces the blackboard, and the reading screen floats 0.1m directly in front of it.
/// </summary>
public static class ReadingSceneBuilder
{
    private const string MenuPath = "Tools/PDEyeTracking/生成 个人阅读场景";
    private const string ScenePath = "Assets/Scenes/ReadingScene.unity";
    private const string ClassroomModelPath =
        "Assets/the-japanese-school-classroom/source/The Japanese School Classroom/The Japanese School Classroom.fbx";

    // Classroom rotated right 90 degrees (change 90 to -90 if it is reversed)
    private static readonly Quaternion ClassroomRotation = Quaternion.Euler(0f, 90f, 0f);
    private const float CameraHeightOffset = 0.5f;

    // Blackboard position and size found from the FBX (defaults used when not found)
    private static Vector3 blackboardPos = new Vector3(0f, 1.6f, 3.2f);
    private static float blackboardWidth = 2.2f;
    private static float blackboardHeight = 1.2f;
    private static Transform blackboardTransform;

    [MenuItem(MenuPath)]
    public static void BuildScene()
    {
        if (Application.isPlaying)
        {
            Debug.LogError("[ReadingBuilder] 请先退出播放模式再生成场景。");
            return;
        }

        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        // 1. XR Origin (start position facing the blackboard)
        GameObject xrOrigin = InstantiateXROrigin();
        if (xrOrigin == null) return;
        xrOrigin.transform.position = new Vector3(0.56f, 0.68f, 1.13f); // manually adjusted position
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

        // 3. Reading screen (in front of the blackboard, same size as the blackboard)
        GameObject ui = BuildScreen();

        // 4. Task manager
        GameObject managers = new GameObject("ReadingManager");
        var task = managers.AddComponent<ReadingComprehensionTaskManager>();

        // 5. Resident managers
        new GameObject("EyeTrackingManager").AddComponent<EyeTrackingManager>();
        new GameObject("DataStorageManager").AddComponent<DataStorageManager>();
        new GameObject("VoicePromptManager").AddComponent<VoicePromptManager>();
        new GameObject("StatusUpdateManager").AddComponent<StatusUpdateManager>();

        // 6. Wire-up
        SetField(task, "titleText", ui.transform.Find("TitleText").GetComponent<TextMeshProUGUI>());
        SetField(task, "bodyText", ui.transform.Find("BodyText").GetComponent<TextMeshProUGUI>());
        SetField(task, "promptText", ui.transform.Find("PromptText").GetComponent<TextMeshProUGUI>());
        SetField(task, "debugText", ui.transform.Find("DebugText").GetComponent<TextMeshProUGUI>());

        ui.transform.Find("TitleText").gameObject.SetActive(false);
        ui.transform.Find("BodyText").gameObject.SetActive(false);
        ui.transform.Find("PromptText").gameObject.SetActive(false);

        // 7. Save
        EditorSceneManager.SaveScene(scene, ScenePath);
        Debug.Log($"[ReadingBuilder] 场景已保存到 {ScenePath}");
    }

    // ==================== Classroom ====================

    private static void BuildClassroom()
    {
        GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(ClassroomModelPath);
        if (model != null)
        {
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(model);
            instance.name = "Classroom";
            instance.transform.position = Vector3.zero;
            instance.transform.localScale = Vector3.one;
            instance.transform.rotation = ClassroomRotation;
            ReplaceWithTexturedMaterials(instance);
            FindBlackboard(instance);
            Debug.Log("[ReadingBuilder] 已使用教室 FBX 模型");
            return;
        }

        Debug.LogWarning("[ReadingBuilder] 未找到教室 FBX，请检查 ClassroomModelPath");
    }

    /// <summary>Finds the blackboard object in the classroom model and records its world position and size (using the Renderer bounding box).</summary>
    private static void FindBlackboard(GameObject classroom)
    {
        foreach (var r in classroom.GetComponentsInChildren<Renderer>(true))
        {
            string n = r.name.ToLower();
            if (n.Contains("blackboard") || n.Contains("board"))
            {
                blackboardPos = r.bounds.center;
                blackboardTransform = r.transform;
                // Use the mesh local size (x lossyScale) to get the blackboard's true width/height, avoiding the rotated bounding box inflating the size
                var mf = r.GetComponent<MeshFilter>();
                if (mf != null && mf.sharedMesh != null)
                {
                    Vector3 world = Vector3.Scale(mf.sharedMesh.bounds.size, r.transform.lossyScale);
                    blackboardHeight = world.y;
                    blackboardWidth = Mathf.Max(world.x, world.z);
                }
                else
                {
                    Vector3 s = r.bounds.size;
                    blackboardHeight = s.y;
                    blackboardWidth = Mathf.Max(s.x, s.z);
                }
                Debug.Log($"[ReadingBuilder] 黑板 {r.name} 中心={r.bounds.center} 宽={blackboardWidth} 高={blackboardHeight}");
                return;
            }
        }
        Debug.LogWarning("[ReadingBuilder] 未找到黑板对象，使用默认位置/尺寸");
    }

    /// <summary>Replaces the embedded materials on the FBX instance with standalone textured materials from the Materials folder.</summary>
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

    // ==================== Reading Screen ====================

    private static GameObject BuildScreen()
    {
        // ---- The Canvas / ScreenBg sizes and coordinates below use the values you manually adjusted in Unity ----
        var canvasGO = new GameObject("Canvas", typeof(RectTransform));
        var canvas = canvasGO.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvasGO.transform.localScale = Vector3.one * 0.001f; // 1 unit = 1mm
        canvasGO.transform.rotation = Quaternion.identity;
        canvasGO.transform.position = new Vector3(0f, 0f, 3.778f);
        var canvasRect = canvasGO.GetComponent<RectTransform>();
        canvasRect.anchorMin = new Vector2(0.5f, 0.5f);
        canvasRect.anchorMax = new Vector2(0.5f, 0.5f);
        canvasRect.pivot = new Vector2(0.5f, 0.5f);
        canvasRect.sizeDelta = new Vector2(2656.667f, 4355.145f);
        canvasRect.anchoredPosition = new Vector2(0.72f, 1.666f);

        // White background panel (size/position you manually adjusted)
        var bg = new GameObject("ScreenBg", typeof(RectTransform), typeof(CanvasRenderer), typeof(UnityEngine.UI.Image));
        bg.transform.SetParent(canvasGO.transform, false);
        bg.GetComponent<UnityEngine.UI.Image>().color = new Color(240f / 255f, 240f / 255f, 240f / 255f);
        var bgRect = bg.GetComponent<RectTransform>();
        bgRect.anchorMin = Vector2.zero;
        bgRect.anchorMax = Vector2.one;
        bgRect.pivot = new Vector2(0.5f, 0.5f);
        bgRect.anchoredPosition = new Vector2(-293.3f, 263.1f);
        bgRect.sizeDelta = new Vector2(161.3f, -2460.9f);

        // Text placed near the background panel center (panel center is about (-293.3, 263.1))
        Vector2 bgCenter = new Vector2(-293.3f, 263.1f);

        // Title (bold, centered, scaled 2x, follows the whole text)
        var title = CreateTMPText("TitleText", canvasGO.transform, "", 104f, Color.black, TextAlignmentOptions.Center);
        title.fontStyle = FontStyles.Bold;
        title.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
        title.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
        title.rectTransform.pivot = new Vector2(0.5f, 0.5f);
        title.rectTransform.anchoredPosition = bgCenter + new Vector2(0f, 620f);
        title.rectTransform.sizeDelta = new Vector2(2400f, 240f);

        // Body (black, word wrap)
        var body = CreateTMPText("BodyText", canvasGO.transform, "", 80f, Color.black, TextAlignmentOptions.TopLeft);
        body.enableWordWrapping = true;
        body.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
        body.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
        body.rectTransform.pivot = new Vector2(0.5f, 0.5f);
        body.rectTransform.anchoredPosition = bgCenter + new Vector2(0f, -80f);
        body.rectTransform.sizeDelta = new Vector2(2400f, 1300f);

        // Ready screen / status prompt (centered)
        var prompt = CreateTMPText("PromptText", canvasGO.transform, "", 48f, Color.black, TextAlignmentOptions.Center);
        prompt.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
        prompt.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
        prompt.rectTransform.pivot = new Vector2(0.5f, 0.5f);
        prompt.rectTransform.anchoredPosition = bgCenter;
        prompt.rectTransform.sizeDelta = new Vector2(2400f, 260f);

        // Debug display (AOI alignment verification, below the body)
        var debug = CreateTMPText("DebugText", canvasGO.transform, "", 45f, Color.black, TextAlignmentOptions.Left);
        debug.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
        debug.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
        debug.rectTransform.pivot = new Vector2(0.5f, 0.5f);
        debug.rectTransform.anchoredPosition = bgCenter + new Vector2(0f, -900f);
        debug.rectTransform.sizeDelta = new Vector2(2200f, 260f);

        return canvasGO;
    }

    // ==================== Utilities ====================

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
        tmp.raycastTarget = false;
        tmp.enableWordWrapping = true;
        var font = ResolveChineseFont();
        if (font != null) tmp.font = font;
        return tmp;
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
            Debug.LogError("[ReadingBuilder] 未找到 XR Origin 预制件，已中止生成。");
            return null;
        }
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        instance.name = "XR Origin";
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
            Debug.LogWarning($"[ReadingBuilder] 字段 {target.GetType().Name}.{field} 未找到");
            return;
        }
        if (value is UnityEngine.Object o) prop.objectReferenceValue = o;
        so.ApplyModifiedProperties();
    }
}
