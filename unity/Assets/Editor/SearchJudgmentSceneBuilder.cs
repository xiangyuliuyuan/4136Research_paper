using System.IO;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// One-click generation of the search relevance judgment scene (Scene 5, standalone scene).
/// Menu: Tools/PDEyeTracking/Generate Search Judgment Scene
/// Generates: XR Origin + Japanese school classroom FBX + search interface in front of the blackboard (query + 10 result entries + Relevant/Not Relevant buttons + Submit) + task manager.
/// </summary>
public static class SearchJudgmentSceneBuilder
{
    private const string MenuPath = "Tools/PDEyeTracking/生成 检索判断场景";
    private const string ScenePath = "Assets/Scenes/SearchJudgmentScene.unity";

    // Base scene: world position of the search screen (Canvas)
    private const float CanvasWorldY = 1.7f;
    private const float CanvasWorldZ = 3.2f;

    [MenuItem(MenuPath)]
    public static void BuildScene()
    {
        if (Application.isPlaying)
        {
            Debug.LogError("[SearchJudgmentBuilder] 请先退出播放模式再生成场景。");
            return;
        }

        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        // 1. XR Origin
        GameObject xrOrigin = InstantiateXROrigin();
        if (xrOrigin == null) return;
        xrOrigin.transform.position = new Vector3(0.226f, 0.762f, 1.13f);
        Transform mainCamera = FindChild(xrOrigin.transform, "Main Camera");
        if (mainCamera == null) mainCamera = FindChild(xrOrigin.transform, "MainCamera");
        if (mainCamera != null)
        {
            mainCamera.gameObject.tag = "MainCamera";
            if (mainCamera.GetComponent<AudioListener>() == null)
                mainCamera.gameObject.AddComponent<AudioListener>();
        }

        // 2. Search interface (base scene: no classroom, just XR Origin + floating screen)
        GameObject ui = BuildSearchScreen();

        // 4. Task manager
        GameObject managers = new GameObject("SearchJudgmentManager");
        var task = managers.AddComponent<SearchJudgmentTaskManager>();

        // 5. Resident managers
        new GameObject("EyeTrackingManager").AddComponent<EyeTrackingManager>();
        new GameObject("DataStorageManager").AddComponent<DataStorageManager>();
        new GameObject("VoicePromptManager").AddComponent<VoicePromptManager>();
        new GameObject("StatusUpdateManager").AddComponent<StatusUpdateManager>();

        // 6. Wire-up
        SetField(task, "promptText", ui.transform.Find("PromptText").GetComponent<TextMeshProUGUI>());
        SetField(task, "queryText", ui.transform.Find("QueryText").GetComponent<TextMeshProUGUI>());
        SetField(task, "debugText", ui.transform.Find("DebugText").GetComponent<TextMeshProUGUI>());
        SetField(task, "submitButton", ui.transform.Find("SubmitButton").GetComponent<SearchButton>());
        SetField(task, "rightController", FindChild(xrOrigin.transform, "Right Controller"));
        SetField(task, "rayVisual", CreateRayVisual());

        var so = new SerializedObject(task);
        string[] textArrNames = { "entryTitleTexts", "entrySummaryTexts" };
        string[] btnArrNames = { "relevantButtons", "notRelevantButtons" };
        foreach (var n in textArrNames)
        {
            var arr = so.FindProperty(n);
            arr.arraySize = 10;
            for (int i = 0; i < 10; i++)
                arr.GetArrayElementAtIndex(i).objectReferenceValue =
                    ui.transform.Find(n + "_" + i).GetComponent<TextMeshProUGUI>();
        }
        foreach (var n in btnArrNames)
        {
            var arr = so.FindProperty(n);
            arr.arraySize = 10;
            for (int i = 0; i < 10; i++)
                arr.GetArrayElementAtIndex(i).objectReferenceValue =
                    ui.transform.Find(n + "_" + i).GetComponent<SearchButton>();
        }
        so.ApplyModifiedProperties();

        // Initially hidden
        ui.transform.Find("PromptText").gameObject.SetActive(false);
        ui.transform.Find("QueryText").gameObject.SetActive(false);
        ui.transform.Find("SubmitButton").gameObject.SetActive(false);
        for (int i = 0; i < 10; i++)
        {
            ui.transform.Find("entryTitleTexts_" + i).gameObject.SetActive(false);
            ui.transform.Find("entrySummaryTexts_" + i).gameObject.SetActive(false);
            ui.transform.Find("relevantButtons_" + i).gameObject.SetActive(false);
            ui.transform.Find("notRelevantButtons_" + i).gameObject.SetActive(false);
        }

        // 7. Save
        EditorSceneManager.SaveScene(scene, ScenePath);
        Debug.Log($"[SearchJudgmentBuilder] 场景已保存到 {ScenePath}");
    }

    // ==================== Search Interface ====================

    private static GameObject BuildSearchScreen()
    {
        var canvasGO = new GameObject("Canvas", typeof(RectTransform));
        var canvas = canvasGO.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.GetComponent<RectTransform>().sizeDelta = new Vector2(2600f, 3000f);
        canvasGO.transform.localScale = Vector3.one * 0.001f; // 1 unit = 1mm

        // Base scene: fixed position, facing the participant (no classroom; the screen floats about 2m in front of the participant, slightly below eye level)
        canvasGO.transform.position = new Vector3(0f, CanvasWorldY, CanvasWorldZ);
        canvasGO.transform.rotation = Quaternion.identity;

        // Semi-transparent dark background
        var bg = new GameObject("Bg", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        bg.transform.SetParent(canvasGO.transform, false);
        bg.GetComponent<Image>().color = new Color(0.14f, 0.15f, 0.17f, 0.96f);
        var bgRect = bg.GetComponent<RectTransform>();
        bgRect.anchorMin = Vector2.zero;
        bgRect.anchorMax = Vector2.one;
        bgRect.offsetMin = Vector2.zero;
        bgRect.offsetMax = Vector2.zero;

        // Ready screen
        var prompt = CreateText("PromptText", canvasGO.transform, "", 66f, Color.white, TextAlignmentOptions.Center);
        SetCenter(prompt.rectTransform, Vector2.zero, new Vector2(2200f, 600f));

        // Query text (top)
        var query = CreateText("QueryText", canvasGO.transform, "", 66f, new Color(1f, 0.85f, 0.3f), TextAlignmentOptions.Center);
        query.fontStyle = FontStyles.Bold;
        SetCenter(query.rectTransform, new Vector2(0f, 1440f), new Vector2(2400f, 110f));

        // 10 result entries
        float startY = 1250f;
        float rowH = 255f;
        for (int i = 0; i < 10; i++)
        {
            float y = startY - i * rowH;

            var title = CreateText("entryTitleTexts_" + i, canvasGO.transform, "", 51f, Color.white, TextAlignmentOptions.Left);
            title.fontStyle = FontStyles.Bold;
            SetLeft(title.rectTransform, new Vector2(120f, y + 82f), new Vector2(1500f, 70f));

            var summary = CreateText("entrySummaryTexts_" + i, canvasGO.transform, "", 42f, new Color(0.85f, 0.87f, 0.9f), TextAlignmentOptions.Left);
            SetLeft(summary.rectTransform, new Vector2(120f, y - 40f), new Vector2(1500f, 175f));

            CreateButton("relevantButtons_" + i, canvasGO.transform, new Vector2(660f, y), new Vector2(280f, 70f),
                new Color(0.35f, 0.55f, 0.8f), "Relevant", i, true, false);
            CreateButton("notRelevantButtons_" + i, canvasGO.transform, new Vector2(960f, y), new Vector2(280f, 70f),
                new Color(0.6f, 0.5f, 0.4f), "Not Rel.", i, false, false);
        }

        // Submit button
        CreateButton("SubmitButton", canvasGO.transform, new Vector2(0f, -1400f), new Vector2(420f, 90f),
            new Color(0.25f, 0.45f, 0.7f), "Submit", -1, false, true);

        // Debug display (lower-left of the screen, shows the ray state in real time)
        var debugText = CreateText("DebugText", canvasGO.transform, "", 45f, Color.white, TextAlignmentOptions.Left);
        SetLeft(debugText.rectTransform, new Vector2(120f, -1320f), new Vector2(2000f, 400f));

        return canvasGO;
    }

    private static SearchButton CreateButton(string name, Transform parent, Vector2 pos, Vector2 size, Color color,
        string labelText, int entryIndex, bool isRelevant, bool isSubmit)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(BoxCollider));
        go.transform.SetParent(parent, false);
        var rt = go.GetComponent<RectTransform>();
        SetCenter(rt, pos, size);
        var img = go.GetComponent<Image>();
        img.color = color;
        var col = go.GetComponent<BoxCollider>();
        col.size = new Vector3(size.x, size.y, 10f);
        var btn = go.AddComponent<SearchButton>();
        btn.entryIndex = entryIndex;
        btn.isRelevant = isRelevant;
        btn.isSubmit = isSubmit;
        btn.Init(color);

        // Button label (as a child, rendered on top of the button)
        var labelGO = new GameObject("Label", typeof(RectTransform));
        labelGO.transform.SetParent(go.transform, false);
        var label = labelGO.AddComponent<TextMeshProUGUI>();
        label.text = labelText;
        label.fontSize = 39f;
        label.color = Color.white;
        label.alignment = TextAlignmentOptions.Center;
        label.raycastTarget = false;
        var font = ResolveFont();
        if (font != null) label.font = font;
        var lrt = label.GetComponent<RectTransform>();
        lrt.anchorMin = Vector2.zero;
        lrt.anchorMax = Vector2.one;
        lrt.offsetMin = Vector2.zero;
        lrt.offsetMax = Vector2.zero;

        return btn;
    }

    private static TextMeshProUGUI CreateText(string name, Transform parent, string text, float fontSize, Color color, TextAlignmentOptions align)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var tmp = go.AddComponent<TextMeshProUGUI>();
        tmp.text = text;
        tmp.fontSize = fontSize;
        tmp.color = color;
        tmp.alignment = align;
        tmp.raycastTarget = false;
        var font = ResolveFont();
        if (font != null) tmp.font = font;
        return tmp;
    }

    private static LineRenderer CreateRayVisual()
    {
        var go = new GameObject("HandRay", typeof(LineRenderer));
        var lr = go.GetComponent<LineRenderer>();
        lr.useWorldSpace = true;
        lr.positionCount = 2;
        lr.startWidth = 0.004f;
        lr.endWidth = 0.004f;
        Shader shader = Shader.Find("Sprites/Default");
        if (shader == null) shader = Shader.Find("Unlit/Color");
        var mat = new Material(shader);
        mat.color = Color.white;
        lr.material = mat;
        lr.startColor = Color.white;
        lr.endColor = Color.white;
        lr.enabled = true;
        return lr;
    }

    private static void SetCenter(RectTransform rt, Vector2 anchoredPos, Vector2 size)
    {
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = anchoredPos;
        rt.sizeDelta = size;
    }

    private static void SetLeft(RectTransform rt, Vector2 anchoredPos, Vector2 size)
    {
        rt.anchorMin = new Vector2(0f, 0.5f);
        rt.anchorMax = new Vector2(0f, 0.5f);
        rt.pivot = new Vector2(0f, 0.5f);
        rt.anchoredPosition = anchoredPos;
        rt.sizeDelta = size;
    }

    // ==================== Utilities ====================

    private static TMP_FontAsset chineseFontAsset;

    private static TMP_FontAsset ResolveFont()
    {
        if (chineseFontAsset != null) return chineseFontAsset;
        chineseFontAsset = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/MSYH SDF.asset");
        if (chineseFontAsset == null)
            chineseFontAsset = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/TextMesh Pro/Fonts/MSYH SDF.asset");
        if (chineseFontAsset == null)
            chineseFontAsset = TMP_Settings.defaultFontAsset;
        return chineseFontAsset;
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
            Debug.LogError("[SearchJudgmentBuilder] 未找到 XR Origin 预制件，已中止生成。");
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
            Debug.LogWarning($"[SearchJudgmentBuilder] 字段 {target.GetType().Name}.{field} 未找到");
            return;
        }
        if (value is UnityEngine.Object o) prop.objectReferenceValue = o;
        so.ApplyModifiedProperties();
    }
}
