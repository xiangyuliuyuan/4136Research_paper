using System.IO;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// One-click generation of the SART scene (Sustained Attention to Response Task with digits, standalone scene).
/// Menu: Tools/PDEyeTracking/Generate SART Scene
/// Generates: XR Origin + black-background camera + front Canvas (white digit / ring mask / instruction) + SARTTaskManager.
/// Resident managers (EyeTrackingManager/DataStorageManager/VoicePromptManager/StatusUpdateManager) are also created,
/// and new instances are destroyed automatically if already resident from the main flow.
/// </summary>
public static class SARTSceneBuilder
{
    private const string MenuPath = "Tools/PDEyeTracking/生成 SART 场景";
    private const string ScenePath = "Assets/Scenes/SARTScene.unity";

    [MenuItem(MenuPath)]
    public static void BuildScene()
    {
        if (Application.isPlaying)
        {
            Debug.LogError("[SARTBuilder] 请先退出播放模式再生成场景。");
            return;
        }

        // 1. New scene
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        // 2. XR Origin
        GameObject xrOrigin = InstantiateXROrigin();
        if (xrOrigin == null) return;

        Transform mainCamera = FindChild(xrOrigin.transform, "Main Camera");
        if (mainCamera == null) mainCamera = FindChild(xrOrigin.transform, "MainCamera");
        if (mainCamera != null)
        {
            mainCamera.gameObject.tag = "MainCamera";
            if (mainCamera.GetComponent<AudioListener>() == null)
                mainCamera.gameObject.AddComponent<AudioListener>();

            // Black background (white digit shown on black)
            var cam = mainCamera.GetComponent<Camera>();
            if (cam != null)
            {
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = Color.black;
            }
        }

        // 3. SART manager
        GameObject managers = new GameObject("SARTManager");
        var sart = managers.AddComponent<SARTTaskManager>();

        // 4. UI
        GameObject ui = BuildUI();

        // 5. Resident managers (duplicate instances destroyed automatically if already resident from the main flow)
        new GameObject("EyeTrackingManager").AddComponent<EyeTrackingManager>();
        new GameObject("DataStorageManager").AddComponent<DataStorageManager>();
        new GameObject("VoicePromptManager").AddComponent<VoicePromptManager>();
        new GameObject("StatusUpdateManager").AddComponent<StatusUpdateManager>();

        // 6. Wire up UI references
        SetField(sart, "digitText", ui.transform.Find("DigitText").GetComponent<TextMeshProUGUI>());
        SetField(sart, "maskObject", ui.transform.Find("Mask").gameObject);
        SetField(sart, "instructionText", ui.transform.Find("InstructionText").GetComponent<TextMeshProUGUI>());

        // Initially hidden (shown per trial at runtime)
        ui.transform.Find("DigitText").gameObject.SetActive(false);
        ui.transform.Find("Mask").gameObject.SetActive(false);
        ui.transform.Find("InstructionText").gameObject.SetActive(false);

        // 7. Save scene
        EditorSceneManager.SaveScene(scene, ScenePath);
        Debug.Log($"[SARTBuilder] 场景已保存到 {ScenePath}");
        Debug.Log("[SARTBuilder] 完成。检查：SARTManager / Canvas(DigitText,Mask,InstructionText) / XR Origin / 常驻管理器。");
    }

    // ==================== UI ====================

    private static GameObject BuildUI()
    {
        GameObject canvasGO = new GameObject("Canvas", typeof(RectTransform));
        var canvas = canvasGO.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        var canvasRect = canvasGO.GetComponent<RectTransform>();
        canvasRect.sizeDelta = new Vector2(1000f, 500f);
        canvasGO.transform.localScale = Vector3.one * 0.001f; // 1 unit = 1mm

        // Placed 1.2m in front of the participant at about 1.5m eye height, facing the participant
        canvasGO.transform.position = new Vector3(0f, 1.0f, 1.4f);
        canvasGO.transform.rotation = Quaternion.LookRotation(canvasGO.transform.position - new Vector3(0f, 1.0f, 0f));

        // Instruction text (top)
        var instruction = CreateTMPText("InstructionText", canvasGO.transform, "", 44f, Color.white, TextAlignmentOptions.Center);
        SetRect(instruction.rectTransform, new Vector2(0f, 180f), new Vector2(900f, 80f));

        // Digit (large centered white text)
        var digit = CreateTMPText("DigitText", canvasGO.transform, "8", 200f, Color.white, TextAlignmentOptions.Center);
        SetRect(digit.rectTransform, Vector2.zero, new Vector2(300f, 300f));

        // Ring mask (classic SART: white circle with black outline + an X pattern in the middle)
        var mask = new GameObject("Mask", typeof(RectTransform));
        mask.transform.SetParent(canvasGO.transform, false);
        var maskRect = mask.GetComponent<RectTransform>();
        SetRect(maskRect, Vector2.zero, new Vector2(300f, 300f));
        var circleImg = mask.AddComponent<Image>();
        circleImg.color = Color.white;
        circleImg.sprite = GetCircleSprite();

        // Black outline around the circle
        var outline = mask.AddComponent<Outline>();
        outline.effectColor = Color.black;
        outline.effectDistance = new Vector2(10f, 10f);

        // Pattern inside the circle (X)
        var cross = CreateTMPText("MaskCross", mask.transform, "X", 150f, Color.black, TextAlignmentOptions.Center);
        SetRect(cross.rectTransform, Vector2.zero, new Vector2(300f, 300f));

        return canvasGO;
    }

    private static Sprite GetCircleSprite()
    {
        // Unity's built-in circular control sprite (knob); returns null if not found (mask degrades to a plain colored square)
        return AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Knob.psd");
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

    // ==================== Utilities ====================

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
            Debug.LogError("[SARTBuilder] 未找到 XR Origin 预制件，已中止生成。");
            return null;
        }

        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        instance.name = "XR Origin";
        Debug.Log("[SARTBuilder] 已实例化 XR Origin: " + path);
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
            Debug.LogWarning($"[SARTBuilder] 字段 {target.GetType().Name}.{field} 未找到");
            return;
        }
        if (value is UnityEngine.Object o) prop.objectReferenceValue = o;
        else if (value is int i) prop.intValue = i;
        else if (value is float f) prop.floatValue = f;
        so.ApplyModifiedProperties();
    }
}
