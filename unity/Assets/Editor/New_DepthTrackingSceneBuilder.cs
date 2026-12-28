using System.IO;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// One-click generation of New_DepthTrackingScene: BallPrefab prefab + the complete scene hierarchy with references wired up.
/// Menu: Tools/PDEyeTracking/Generate New_DepthTrackingScene
/// </summary>
public static class New_DepthTrackingSceneBuilder
{
    private const string MenuPath = "Tools/PDEyeTracking/生成 New_DepthTrackingScene";
    private const string DemoMenuPath = "Tools/PDEyeTracking/生成 Demo_DepthTrackingScene";
    private const string ScenePath = "Assets/Scenes/New_DepthTrackingScene.unity";
    private const string DemoScenePath = "Assets/Scenes/Demo_DepthTrackingScene.unity";
    private const string PrefabPath = "Assets/Prefabs/BallPrefab.prefab";
    private const string MaterialsFolder = "Assets/Materials";

    /// <summary>Depth-tracking scene generation parameters: the real vs demo content differs, and demo has fewer balls/closer/slower, so patients don't become familiar with the real parameters by practicing the demo.</summary>
    private class DepthSceneConfig
    {
        public int totalTrials = 30;
        public int ballCount = 25;
        public float ballSpeed = 0.3f;
        public float distractorDepthMin = 0.80f;
        public float distractorDepthMax = 1.50f;
        public float[] depthPlanes = { 0.90f, 1.15f, 1.40f };
        public string[] shapeGlyphs = { "▲", "●", "■" };
        public Color[] memoryColors = { Color.red, Color.blue, Color.yellow };
        public Color[] ballColors = new Color[]
        {
            new Color(1f, 0f, 0f), new Color(0f, 1f, 0f), new Color(0f, 0f, 1f),
            new Color(1f, 1f, 0f), new Color(0f, 1f, 1f), new Color(1f, 0f, 1f),
        };
    }

    private static readonly DepthSceneConfig RealConfig = new DepthSceneConfig();

    private static readonly DepthSceneConfig DemoConfig = new DepthSceneConfig
    {
        totalTrials = 10,
        ballCount = 12,
        ballSpeed = 0.2f,
        distractorDepthMin = 0.50f,
        distractorDepthMax = 0.90f,
        depthPlanes = new float[] { 0.55f, 0.70f, 0.85f },
        shapeGlyphs = new string[] { "★", "◆", "♥" },
        memoryColors = new Color[] { Color.green, new Color(1f, 0.5f, 0f), new Color(0.6f, 0.2f, 0.8f) },
        ballColors = new Color[]
        {
            new Color(0f, 1f, 0f), new Color(0f, 1f, 1f), new Color(1f, 0.5f, 0f),
            new Color(0.6f, 0.2f, 0.8f), new Color(1f, 1f, 1f), new Color(0.5f, 0.5f, 0.5f),
        },
    };

    [MenuItem(MenuPath)]
    public static void BuildScene() => BuildScene(ScenePath, RealConfig);

    [MenuItem(DemoMenuPath)]
    public static void BuildDemoScene() => BuildScene(DemoScenePath, DemoConfig);

    private static void BuildScene(string scenePath, DepthSceneConfig cfg)
    {
        if (Application.isPlaying)
        {
            Debug.LogError("[Builder] 请先退出播放模式再生成场景。");
            return;
        }

        EnsureFolder(MaterialsFolder);

        // 1. Generate the BallPrefab prefab
        GameObject ballPrefab = BuildBallPrefab();
        if (ballPrefab == null) return;

        // 2. Create a new scene
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        // 3. Instantiate XR Origin (abort if not found)
        GameObject xrOrigin = InstantiateXROrigin();
        if (xrOrigin == null) return;

        Transform mainCamera = FindChild(xrOrigin.transform, "Main Camera");
        Transform rightController = FindChild(xrOrigin.transform, "Right Controller");
        if (mainCamera == null) mainCamera = FindChild(xrOrigin.transform, "MainCamera");
        if (mainCamera != null) mainCamera.gameObject.tag = "MainCamera";
        if (mainCamera != null && mainCamera.GetComponent<AudioListener>() == null)
            mainCamera.gameObject.AddComponent<AudioListener>(); // Ensure audio output, otherwise voice prompts cannot be heard

        // ===== Managers =====
        GameObject managers = new GameObject("Managers");
        var coreTask = managers.AddComponent<CoreTaskManager>();
        var ballSpawner = managers.AddComponent<BallSpawner>();
        var depthPlane = managers.AddComponent<DepthPlaneManager>();
        managers.AddComponent<LSLMarkerManager>();

        // Apply scene parameters (different content for real vs demo, to prevent becoming familiar with real parameters by practicing the demo)
        ApplyConfig(coreTask, ballSpawner, depthPlane, cfg);

        // ===== Environment =====
        GameObject environment = new GameObject("Environment");
        var lightGO = new GameObject("Directional Light", typeof(Light));
        lightGO.transform.SetParent(environment.transform);
        var light = lightGO.GetComponent<Light>();
        light.type = LightType.Directional;
        light.intensity = 1f;
        lightGO.transform.rotation = Quaternion.Euler(50f, -30f, 0f);

        // ===== Balls =====
        GameObject balls = new GameObject("Balls");

        // ===== Target =====
        GameObject target = new GameObject("Target");

        // ===== Hand =====
        GameObject hand = new GameObject("Hand");
        var handRayController = hand.AddComponent<HandRayController>();
        GameObject handRay = new GameObject("HandRay");
        handRay.transform.SetParent(hand.transform);
        var line = handRay.AddComponent<LineRenderer>();
        line.positionCount = 2;
        line.startWidth = 0.004f;
        line.endWidth = 0.004f;
        line.useWorldSpace = true;
        line.material = CreateMaterial(Path.Combine(MaterialsFolder, "HandRayMat.mat"),
            new[] { "Sprites/Default", "Unlit/Color" }, new Color(0f, 1f, 1f, 1f));
        line.startColor = Color.cyan;
        line.endColor = Color.cyan;

        // ===== UI =====
        GameObject ui = BuildUI();

        // ===== EventSystem =====
        GameObject eventSystem = new GameObject("EventSystem");
        eventSystem.AddComponent<EventSystem>();
        eventSystem.AddComponent<StandaloneInputModule>();

        // ===== EyeTrackingManager =====
        GameObject eyeTrackingGO = new GameObject("EyeTrackingManager");
        var eyeTracking = eyeTrackingGO.AddComponent<EyeTrackingManager>();
        if (mainCamera != null)
            SetField(eyeTracking, "MainCamera", mainCamera);

        // ===== DataStorageManager (data recording + JSON export singleton) =====
        GameObject dataStorageGO = new GameObject("DataStorageManager");
        dataStorageGO.AddComponent<DataStorageManager>();

        // ===== VoicePromptManager (Chinese voice prompts: prefill 8 text entries, user drags .mp3 into the corresponding clip) =====
        GameObject voicePromptGO = new GameObject("VoicePromptManager");
        var voicePrompt = voicePromptGO.AddComponent<VoicePromptManager>();
        PrepopulateVoiceClips(voicePrompt);

        // ===== StatusUpdateManager (writes test_status.txt so AttentionDataParser detects completion and pulls automatically) =====
        GameObject statusUpdateGO = new GameObject("StatusUpdateManager");
        statusUpdateGO.AddComponent<StatusUpdateManager>();

        // ===== Wire-up =====
        SetField(ballSpawner, "ballPrefab", ballPrefab);
        SetField(ballSpawner, "ballsParent", balls.transform);

        SetField(handRayController, "handAnchor", rightController);
        SetField(handRayController, "rayVisual", line);
        SetField(handRayController, "ballSpawner", ballSpawner);

        SetField(coreTask, "ballSpawner", ballSpawner);
        SetField(coreTask, "depthPlaneManager", depthPlane);
        SetField(coreTask, "handRayController", handRayController);
        SetField(coreTask, "eyeTrackingManager", eyeTracking);

        // UI references
        SetField(coreTask, "instructionText", ui.transform.Find("InstructionText") != null ? ui.transform.Find("InstructionText").GetComponent<TextMeshProUGUI>() : null);
        SetField(coreTask, "fixationCross", ui.transform.Find("FixationCross") != null ? ui.transform.Find("FixationCross").GetComponent<TextMeshProUGUI>() : null);
        SetField(coreTask, "memoryPromptUI", ui.transform.Find("MemoryPromptUI") != null ? ui.transform.Find("MemoryPromptUI").GetComponent<TextMeshProUGUI>() : null);
        SetField(coreTask, "memoryPromptPanel", ui.transform.Find("MemoryPromptPanel") != null ? ui.transform.Find("MemoryPromptPanel").gameObject : null);
        SetField(coreTask, "memoryTestLeft", ui.transform.Find("MemoryTestLeft") != null ? ui.transform.Find("MemoryTestLeft").GetComponent<TextMeshProUGUI>() : null);
        SetField(coreTask, "memoryTestRight", ui.transform.Find("MemoryTestRight") != null ? ui.transform.Find("MemoryTestRight").GetComponent<TextMeshProUGUI>() : null);
        SetField(coreTask, "memoryTestLeftCollider", ui.transform.Find("MemoryTestLeft") != null ? ui.transform.Find("MemoryTestLeft").GetComponent<Collider>() : null);
        SetField(coreTask, "memoryTestRightCollider", ui.transform.Find("MemoryTestRight") != null ? ui.transform.Find("MemoryTestRight").GetComponent<Collider>() : null);
        SetField(coreTask, "restText", ui.transform.Find("RestText") != null ? ui.transform.Find("RestText").GetComponent<TextMeshProUGUI>() : null);
        SetField(coreTask, "feedbackText", ui.transform.Find("Feedback") != null ? ui.transform.Find("Feedback").GetComponent<TextMeshProUGUI>() : null);
        SetField(coreTask, "uiLayerMask", LayerMask.GetMask("UI"));

        // Initially hide UI (shown per phase at runtime)
        if (ui.transform.Find("InstructionText") != null) ui.transform.Find("InstructionText").gameObject.SetActive(false);
        if (ui.transform.Find("MemoryPromptUI") != null) ui.transform.Find("MemoryPromptUI").gameObject.SetActive(false);
        if (ui.transform.Find("MemoryPromptPanel") != null) ui.transform.Find("MemoryPromptPanel").gameObject.SetActive(false);
        if (ui.transform.Find("MemoryTestLeft") != null) ui.transform.Find("MemoryTestLeft").gameObject.SetActive(false);
        if (ui.transform.Find("MemoryTestRight") != null) ui.transform.Find("MemoryTestRight").gameObject.SetActive(false);
        if (ui.transform.Find("RestText") != null) ui.transform.Find("RestText").gameObject.SetActive(false);
        if (ui.transform.Find("Feedback") != null) ui.transform.Find("Feedback").gameObject.SetActive(false);

        // ===== Save scene =====
        EditorSceneManager.SaveScene(scene, scenePath);
        Debug.Log($"[Builder] 场景已保存到 {scenePath}");
        Debug.Log("[Builder] 完成。检查：Managers/Environment/Balls/Target/Hand/UI/EventSystem/EyeTrackingManager + XR Origin。");
    }

    // ==================== Ball Prefab ====================

    private static GameObject BuildBallPrefab()
    {
        EnsureFolder("Assets/Prefabs");

        GameObject sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        sphere.name = "BallPrefab";
        sphere.transform.localScale = Vector3.one * 0.03f; // 3cm diameter

        var collider = sphere.GetComponent<SphereCollider>();
        if (collider != null) collider.isTrigger = false;

        sphere.AddComponent<Ball>();

        var renderer = sphere.GetComponent<MeshRenderer>();
        renderer.sharedMaterial = CreateMaterial(Path.Combine(MaterialsFolder, "BallMat.mat"),
            new[] { "Universal Render Pipeline/Lit", "Standard", "Unlit/Color" }, Color.white);

        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(sphere, PrefabPath);
        Object.DestroyImmediate(sphere);

        Debug.Log($"[Builder] BallPrefab 已生成: {PrefabPath}");
        return prefab;
    }

    // ==================== UI ====================

    private static GameObject BuildUI()
    {
        GameObject canvasGO = new GameObject("Canvas", typeof(RectTransform));
        var canvas = canvasGO.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        var canvasRect = canvasGO.GetComponent<RectTransform>();
        canvasRect.sizeDelta = new Vector2(1000f, 500f);
        canvasGO.transform.localScale = Vector3.one * 0.001f; // 1 unit = 1mm, so fontSize 36 is about 3.6cm

        // Placed 1.2m in front of the participant at about 1.5m eye height, facing the participant (front -Z faces the user).
        // Fixed in front of the origin (the experiment assumes the participant is at the origin facing +Z), avoiding dependence on the editor camera's momentary pose.
        canvasGO.transform.position = new Vector3(0f, 1.5f, 1.2f);
        canvasGO.transform.rotation = Quaternion.LookRotation(canvasGO.transform.position - new Vector3(0f, 1.5f, 0f));

        int uiLayer = LayerMask.NameToLayer("UI");

        // Top phase prompt text
        var instruction = CreateTMPText("InstructionText", canvasGO.transform, "", 44f, Color.white, TextAlignmentOptions.Center);
        SetRect(instruction.rectTransform, new Vector2(0f, 180f), new Vector2(900f, 80f));

        // Memory prompt background panel
        var panelGO = new GameObject("MemoryPromptPanel", typeof(RectTransform));
        panelGO.transform.SetParent(canvasGO.transform, false);
        var img = panelGO.AddComponent<Image>();
        img.color = new Color(0f, 0f, 0f, 0.5f);
        var panelRect = panelGO.GetComponent<RectTransform>();
        SetRect(panelRect, new Vector2(0f, -80f), new Vector2(400f, 240f));

        // Memory prompt title "Please memorize" (child of the panel, shown/hidden together with it)
        var hint = CreateTMPText("MemoryPromptHint", panelGO.transform, "请记忆", 32f, Color.white, TextAlignmentOptions.Center);
        SetRect(hint.rectTransform, new Vector2(0f, 70f), new Vector2(400f, 50f));

        // Memory prompt shape (centered, slightly lower)
        var prompt = CreateTMPText("MemoryPromptUI", canvasGO.transform, "▲", 110f, Color.white, TextAlignmentOptions.Center);
        SetRect(prompt.rectTransform, new Vector2(0f, -120f), new Vector2(300f, 180f));

        // Left/right candidates for the memory test
        var left = CreateTMPText("MemoryTestLeft", canvasGO.transform, "▲", 120f, Color.white, TextAlignmentOptions.Center);
        SetRect(left.rectTransform, new Vector2(-180f, -40f), new Vector2(250f, 250f));
        var leftCol = left.gameObject.AddComponent<BoxCollider>();
        leftCol.size = new Vector3(250f, 250f, 10f);
        left.gameObject.layer = uiLayer;

        var right = CreateTMPText("MemoryTestRight", canvasGO.transform, "●", 120f, Color.white, TextAlignmentOptions.Center);
        SetRect(right.rectTransform, new Vector2(180f, -40f), new Vector2(250f, 250f));
        var rightCol = right.gameObject.AddComponent<BoxCollider>();
        rightCol.size = new Vector3(250f, 250f, 10f);
        right.gameObject.layer = uiLayer;

        // "Left/Right" button hint under the candidates (child of the candidate, shown/hidden together with it)
        var leftLabel = CreateTMPText("LeftLabel", left.transform, "左", 40f, Color.white, TextAlignmentOptions.Center);
        SetRect(leftLabel.rectTransform, new Vector2(0f, -160f), new Vector2(120f, 60f));
        var rightLabel = CreateTMPText("RightLabel", right.transform, "右", 40f, Color.white, TextAlignmentOptions.Center);
        SetRect(rightLabel.rectTransform, new Vector2(0f, -160f), new Vector2(120f, 60f));

        // Fixation cross
        var cross = CreateTMPText("FixationCross", canvasGO.transform, "+", 100f, Color.white, TextAlignmentOptions.Center);
        SetRect(cross.rectTransform, Vector2.zero, new Vector2(200f, 200f));

        // Rest text
        var rest = CreateTMPText("RestText", canvasGO.transform, "休息", 60f, Color.white, TextAlignmentOptions.Center);
        SetRect(rest.rectTransform, Vector2.zero, new Vector2(500f, 200f));

        // Feedback (green check / red cross)
        var feedback = CreateTMPText("Feedback", canvasGO.transform, "", 80f, Color.green, TextAlignmentOptions.Center);
        SetRect(feedback.rectTransform, new Vector2(0f, 120f), new Vector2(200f, 200f));

        return canvasGO;
    }

    private static TMP_FontAsset chineseFontAsset;

    /// <summary>Prefer the project's existing Chinese TMP font (Microsoft YaHei MSYH); otherwise fall back to the default font.</summary>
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
        if (font != null)
            tmp.font = font;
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
                Debug.Log("[Builder] XR Origin 候选: " + p);
                if (path == null) path = p;
            }
        }

        if (path == null)
        {
            Debug.LogError("[Builder] 未找到 XR Origin 预制件，已中止生成。请手动把 XR Origin 拖入场景后重跑，或手动连线。");
            return null;
        }

        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        instance.name = "XR Origin";
        Debug.Log("[Builder] 已实例化 XR Origin: " + path);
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
            Debug.LogWarning($"[Builder] 字段 {target.GetType().Name}.{field} 未找到");
            return;
        }
        if (value is UnityEngine.Object o) prop.objectReferenceValue = o;
        else if (value is int i) prop.intValue = i;
        else if (value is float f) prop.floatValue = f;
        so.ApplyModifiedProperties();
    }

    // ==================== Apply Scene Parameters (different content for real vs demo) ====================

    private static void ApplyConfig(CoreTaskManager coreTask, BallSpawner ballSpawner, DepthPlaneManager depthPlane, DepthSceneConfig cfg)
    {
        SetInt(coreTask, "totalTrials", cfg.totalTrials);
        SetStringArray(coreTask, "shapeGlyphs", cfg.shapeGlyphs);
        SetColorArray(coreTask, "memoryColors", cfg.memoryColors);

        SetInt(ballSpawner, "ballCount", cfg.ballCount);
        SetFloat(ballSpawner, "ballSpeed", cfg.ballSpeed);
        SetFloat(ballSpawner, "distractorDepthMin", cfg.distractorDepthMin);
        SetFloat(ballSpawner, "distractorDepthMax", cfg.distractorDepthMax);
        SetColorArray(ballSpawner, "ballColors", cfg.ballColors);

        SetFloatArray(depthPlane, "depthPlanes", cfg.depthPlanes);
    }

    private static void SetInt(UnityEngine.Object target, string field, int value)
    {
        var so = new SerializedObject(target);
        var p = so.FindProperty(field);
        if (p == null) { WarnMissing(target, field); return; }
        p.intValue = value;
        so.ApplyModifiedProperties();
    }

    private static void SetFloat(UnityEngine.Object target, string field, float value)
    {
        var so = new SerializedObject(target);
        var p = so.FindProperty(field);
        if (p == null) { WarnMissing(target, field); return; }
        p.floatValue = value;
        so.ApplyModifiedProperties();
    }

    private static void SetStringArray(UnityEngine.Object target, string field, string[] values)
    {
        var so = new SerializedObject(target);
        var p = so.FindProperty(field);
        if (p == null) { WarnMissing(target, field); return; }
        p.arraySize = values.Length;
        for (int i = 0; i < values.Length; i++)
            p.GetArrayElementAtIndex(i).stringValue = values[i];
        so.ApplyModifiedProperties();
    }

    private static void SetFloatArray(UnityEngine.Object target, string field, float[] values)
    {
        var so = new SerializedObject(target);
        var p = so.FindProperty(field);
        if (p == null) { WarnMissing(target, field); return; }
        p.arraySize = values.Length;
        for (int i = 0; i < values.Length; i++)
            p.GetArrayElementAtIndex(i).floatValue = values[i];
        so.ApplyModifiedProperties();
    }

    private static void SetColorArray(UnityEngine.Object target, string field, Color[] values)
    {
        var so = new SerializedObject(target);
        var p = so.FindProperty(field);
        if (p == null) { WarnMissing(target, field); return; }
        p.arraySize = values.Length;
        for (int i = 0; i < values.Length; i++)
            p.GetArrayElementAtIndex(i).colorValue = values[i];
        so.ApplyModifiedProperties();
    }

    private static void WarnMissing(UnityEngine.Object target, string field)
    {
        Debug.LogWarning($"[Builder] 字段 {target.GetType().Name}.{field} 未找到");
    }

    private static Material CreateMaterial(string path, string[] shaderNames, Color color)
    {
        // Reuse the existing material on regeneration, to avoid CreateAsset reporting "already exists"
        var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (existing != null) return existing;

        Shader shader = FindShader(shaderNames);
        if (shader == null)
        {
            Debug.LogError("[Builder] 找不到可用着色器: " + string.Join(", ", shaderNames));
            return null;
        }
        var mat = new Material(shader);
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
        if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
        AssetDatabase.CreateAsset(mat, path);
        return mat;
    }

    private static Shader FindShader(string[] names)
    {
        foreach (var n in names)
        {
            var s = Shader.Find(n);
            if (s != null) return s;
        }
        return null;
    }

    /// <summary>Prefills VoicePromptManager's voice prompt texts (clips left empty; user drags .mp3 manually).</summary>
    private static void PrepopulateVoiceClips(VoicePromptManager vpm)
    {
        string[] texts =
        {
            "请注视中央十字",
            "请找到闪烁的目标球，找到后按扳机键确认",
            "请用眼睛追踪目标球",
            "请记住这个形状",
            "请用手柄射线追踪目标球",
            "请看向闪烁球的相反方向",
            "请选择刚才记住的形状",
            "休息一下",
        };

        var so = new SerializedObject(vpm);
        var clips = so.FindProperty("voiceClips");
        clips.arraySize = texts.Length;
        for (int i = 0; i < texts.Length; i++)
        {
            var entry = clips.GetArrayElementAtIndex(i);
            entry.FindPropertyRelative("text").stringValue = texts[i];
            // clip left empty; the user drags .mp3 into it in the Inspector
        }
        so.ApplyModifiedProperties();
    }

    private static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = Path.GetDirectoryName(path).Replace('\\', '/');
        string leaf = Path.GetFileName(path);
        AssetDatabase.CreateFolder(parent, leaf);
    }
}
