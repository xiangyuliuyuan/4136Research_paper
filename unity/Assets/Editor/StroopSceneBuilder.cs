using System.IO;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// One-click generation of the Stroop color-word interference test scene.
/// Menu: Tools/PDEyeTracking/Generate Stroop Scene
/// Generates: XR Origin + solid dark-gray background + front screen (fixation + / color word / instruction) + red/green/blue buttons + task manager.
/// </summary>
public static class StroopSceneBuilder
{
    private const string MenuPath = "Tools/PDEyeTracking/生成 Stroop 场景";
    private const string ScenePath = "Assets/Scenes/StroopScene.unity";
    private const string MaterialsFolder = "Assets/Materials";

    [MenuItem(MenuPath)]
    public static void BuildScene()
    {
        if (Application.isPlaying)
        {
            Debug.LogError("[StroopBuilder] 请先退出播放模式再生成场景。");
            return;
        }

        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        // 1. XR Origin
        GameObject xrOrigin = InstantiateXROrigin();
        if (xrOrigin == null) return;
        Transform mainCamera = FindChild(xrOrigin.transform, "Main Camera");
        if (mainCamera == null) mainCamera = FindChild(xrOrigin.transform, "MainCamera");
        if (mainCamera != null)
        {
            mainCamera.gameObject.tag = "MainCamera";
            if (mainCamera.GetComponent<AudioListener>() == null)
                mainCamera.gameObject.AddComponent<AudioListener>();

            // Solid dark-gray background (no distractors)
            var cam = mainCamera.GetComponent<Camera>();
            if (cam != null)
            {
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0.25f, 0.25f, 0.25f); // RGB 64,64,64
            }
        }

        // 2. Screen (world-space Canvas showing fixation + / color word / instruction)
        GameObject ui = BuildScreen();

        // 3. Three-color buttons
        Transform redBtn, greenBtn, blueBtn;
        BuildButtons(out redBtn, out greenBtn, out blueBtn);

        // 4. Hand ray (LineRenderer)
        Transform rightController = FindChild(xrOrigin.transform, "Right Controller");
        LineRenderer ray = BuildRay();

        // 5. Task manager
        GameObject managers = new GameObject("StroopManager");
        var task = managers.AddComponent<StroopTaskManager>();

        // 5. Resident managers
        new GameObject("EyeTrackingManager").AddComponent<EyeTrackingManager>();
        new GameObject("DataStorageManager").AddComponent<DataStorageManager>();
        new GameObject("VoicePromptManager").AddComponent<VoicePromptManager>();
        new GameObject("StatusUpdateManager").AddComponent<StatusUpdateManager>();

        // 6. Wire-up
        SetField(task, "fixationText", ui.transform.Find("FixationText").GetComponent<TextMeshProUGUI>());
        SetField(task, "wordText", ui.transform.Find("WordText").GetComponent<TextMeshProUGUI>());
        SetField(task, "instructionText", ui.transform.Find("InstructionText").GetComponent<TextMeshProUGUI>());
        SetField(task, "redButton", redBtn);
        SetField(task, "greenButton", greenBtn);
        SetField(task, "blueButton", blueBtn);
        SetField(task, "rayVisual", ray);

        ui.transform.Find("FixationText").gameObject.SetActive(false);
        ui.transform.Find("WordText").gameObject.SetActive(false);
        ui.transform.Find("InstructionText").gameObject.SetActive(false);

        // 7. Save
        EditorSceneManager.SaveScene(scene, ScenePath);
        Debug.Log($"[StroopBuilder] 场景已保存到 {ScenePath}");
    }

    // ==================== Screen ====================

    private static GameObject BuildScreen()
    {
        var canvasGO = new GameObject("Canvas", typeof(RectTransform));
        var canvas = canvasGO.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.GetComponent<RectTransform>().sizeDelta = new Vector2(2000f, 1000f);
        canvasGO.transform.localScale = Vector3.one * 0.001f; // 1 unit = 1mm
        canvasGO.transform.position = new Vector3(0f, 1.5f, 2.0f);
        canvasGO.transform.rotation = Quaternion.LookRotation(canvasGO.transform.position - new Vector3(0f, 1.5f, 0f));

        // Fixation "+"
        var fixation = CreateTMPText("FixationText", canvasGO.transform, "+", 120f, Color.white, TextAlignmentOptions.Center);
        SetRect(fixation.rectTransform, Vector2.zero, new Vector2(300f, 300f));

        // Color word (large centered text, color changes at runtime)
        var word = CreateTMPText("WordText", canvasGO.transform, "", 200f, Color.white, TextAlignmentOptions.Center);
        SetRect(word.rectTransform, Vector2.zero, new Vector2(1400f, 500f));

        // Instruction (below)
        var instruction = CreateTMPText("InstructionText", canvasGO.transform, "", 100f, Color.white, TextAlignmentOptions.Center);
        SetRect(instruction.rectTransform, new Vector2(0f, -300f), new Vector2(1800f, 220f));

        return canvasGO;
    }

    // ==================== Three-Color Buttons ====================

    private static void BuildButtons(out Transform redBtn, out Transform greenBtn, out Transform blueBtn)
    {
        var holder = new GameObject("Buttons");
        redBtn = CreateButton(holder.transform, "RedButton", new Vector3(-0.45f, 0.75f, 1.7f),
            "RedBtnMat", new Color(1f, 0f, 0f));
        greenBtn = CreateButton(holder.transform, "GreenButton", new Vector3(0f, 0.75f, 1.7f),
            "GreenBtnMat", new Color(0f, 0.784f, 0f));
        blueBtn = CreateButton(holder.transform, "BlueButton", new Vector3(0.45f, 0.75f, 1.7f),
            "BlueBtnMat", new Color(0f, 0f, 1f));
    }

    private static Transform CreateButton(Transform parent, string name, Vector3 pos, string matName, Color color)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        go.transform.SetParent(parent);
        go.transform.localScale = new Vector3(0.25f, 0.25f, 0.05f);
        go.transform.position = pos;
        go.GetComponent<Renderer>().sharedMaterial = CreateColorMaterial(matName, color);
        return go.transform;
    }

    // ==================== Utilities ====================

    private static LineRenderer BuildRay()
    {
        var go = new GameObject("HandRay");
        var line = go.AddComponent<LineRenderer>();
        line.positionCount = 2;
        line.startWidth = 0.004f;
        line.endWidth = 0.004f;
        line.useWorldSpace = true;
        Shader shader = Shader.Find("Sprites/Default");
        if (shader == null) shader = Shader.Find("Unlit/Color");
        var mat = new Material(shader);
        mat.color = Color.white;
        line.material = mat;
        line.startColor = Color.white;
        line.endColor = Color.white;
        return line;
    }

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
            Debug.LogError("[StroopBuilder] 未找到 XR Origin 预制件，已中止生成。");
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
            Debug.LogWarning($"[StroopBuilder] 字段 {target.GetType().Name}.{field} 未找到");
            return;
        }
        if (value is UnityEngine.Object o) prop.objectReferenceValue = o;
        else if (value is int i) prop.intValue = i;
        else if (value is float f) prop.floatValue = f;
        so.ApplyModifiedProperties();
    }
}
