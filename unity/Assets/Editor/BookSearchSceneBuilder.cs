using System.IO;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// One-click generation of the "Book Search" scene (Scene 4, standalone scene).
/// Menu: Tools/PDEyeTracking/Generate Book Search Scene
/// Generates: XR Origin + procedural bookshelf (3x4 cells, 36 books, book-spine titles as TextMeshProUGUI) +
/// instruction/target/feedback text + hand ray + BookSearchTaskManager + resident managers.
/// Background uses a uniform solid color + shadowless directional light (good for eye tracking); no external environment prefabs.
/// </summary>
public static class BookSearchSceneBuilder
{
    private const string MenuPath = "Tools/PDEyeTracking/生成 书籍搜索场景";
    private const string ScenePath = "Assets/Scenes/BookSearchScene.unity";
    private const string MaterialsFolder = "Assets/Materials";

    // Book-specific layer (user layer 8), matching BookSearchTaskManager.bookLayer, so rays are not intercepted by the floor, capsules, etc.
    private const int BookLayer = 8;

    // ---- Bookshelf geometry (units: meters; participant at origin, bookshelf in front along +Z) ----
    private const float EyeHeight = 1.5f;       // Eye height (reference)
    private const float ShelfCenterY = 0.9f;    // Bookshelf center height (below eye height, to avoid looking up)
    private const float ShelfDistance = 1.7f;   // Distance from the front plane of the book spines to the participant (moved back a bit)
    private const int Rows = 3;
    private const int Cols = 4;
    private const int BooksPerCell = 3;
    private const float CellWidth = 0.40f;
    private const float CellHeight = 0.30f;
    private const float CellDepth = 0.20f;
    private const float Board = 0.02f;          // Board thickness
    private const float BookSpineWidth = 0.12f; // Book spine width
    private const float BookHeight = 0.26f;     // Book height
    private const float BookDepth = 0.15f;      // Book depth

    private static readonly Color WoodColor = new Color(0.45f, 0.33f, 0.22f);
    private static readonly Color BackPanelColor = new Color(0.30f, 0.26f, 0.22f);

    [MenuItem(MenuPath)]
    public static void BuildScene()
    {
        if (Application.isPlaying)
        {
            Debug.LogError("[BookSearchBuilder] 请先退出播放模式再生成场景。");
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
            var cam = mainCamera.GetComponent<Camera>();
            if (cam != null)
            {
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0.36f, 0.34f, 0.31f); // Warm gray, library interior feel
            }
        }

        // 2. Uniform lighting (shadowless directional light)
        var lightGO = new GameObject("KeyLight");
        var light = lightGO.AddComponent<Light>();
        light.type = LightType.Directional;
        light.color = Color.white;
        light.intensity = 1.0f;
        light.shadows = LightShadows.None;
        lightGO.transform.rotation = Quaternion.Euler(50f, -30f, 0f);

        // 3. Bookshelf (procedural)
        Transform booksRoot = BuildBookshelf(out Material bookBaseMat);

        // 4. Book-spine title canvas + UI canvas
        Transform titleTextsRoot = BuildTitleCanvas();
        (TextMeshProUGUI instruction, TextMeshProUGUI prompt, TextMeshProUGUI feedback, TextMeshProUGUI debug) = BuildUICanvas();

        // 5. Hand ray
        LineRenderer ray = BuildRay();

        // 6. Task manager
        GameObject managers = new GameObject("BookSearchManager");
        var task = managers.AddComponent<BookSearchTaskManager>();

        // 7. Resident managers
        new GameObject("EyeTrackingManager").AddComponent<EyeTrackingManager>();
        new GameObject("DataStorageManager").AddComponent<DataStorageManager>();
        new GameObject("VoicePromptManager").AddComponent<VoicePromptManager>();
        new GameObject("StatusUpdateManager").AddComponent<StatusUpdateManager>();

        // 8. Wire-up
        SetField(task, "instructionText", instruction);
        SetField(task, "promptText", prompt);
        SetField(task, "feedbackText", feedback);
        SetField(task, "debugText", debug);
        SetField(task, "rayVisual", ray);
        SetField(task, "booksRoot", booksRoot);
        SetField(task, "titleTextsRoot", titleTextsRoot);
        SetField(task, "rightController", FindChild(xrOrigin.transform, "Right Controller"));

        // Initially hide the texts
        instruction.gameObject.SetActive(false);
        prompt.gameObject.SetActive(false);
        feedback.gameObject.SetActive(false);
        debug.gameObject.SetActive(false);

        // 9. Save
        EditorSceneManager.SaveScene(scene, ScenePath);
        Debug.Log($"[BookSearchBuilder] 场景已保存到 {ScenePath}");
        Debug.Log("[BookSearchBuilder] 完成。检查：Bookshelf/Books(36)/TitleCanvas/UICanvas/HandRay/BookSearchManager/常驻管理器。");
    }

    // ==================== Bookshelf + Books ====================

    private static Transform BuildBookshelf(out Material bookBaseMat)
    {
        var root = new GameObject("Bookshelf");
        root.transform.position = new Vector3(0f, ShelfCenterY, ShelfDistance);
        // No rotation: local coordinates equal world coordinates; +Z points inward (away from the participant), and the front plane of the book spines faces the participant at local z=0
        root.transform.rotation = Quaternion.identity;

        Material wood = CreateColorMaterial("ShelfWoodMat", WoodColor);
        Material back = CreateColorMaterial("ShelfBackMat", BackPanelColor);
        bookBaseMat = CreateColorMaterial("BookBaseMat", Color.white);

        float W = Cols * CellWidth + (Cols + 1) * Board; // Total width 1.70
        float H = Rows * CellHeight + (Rows + 1) * Board; // Total height 0.98

        // Back panel (+Z inward, at the deepest point)
        CreateBox("BackPanel", root.transform,
            new Vector3(0f, 0f, CellDepth),
            new Vector3(W, H, Board), back);

        // Top/bottom/left/right frame (depth centered)
        CreateBox("Top", root.transform, new Vector3(0f, H / 2f, CellDepth / 2f), new Vector3(W, Board, CellDepth), wood);
        CreateBox("Bottom", root.transform, new Vector3(0f, -H / 2f, CellDepth / 2f), new Vector3(W, Board, CellDepth), wood);
        CreateBox("Left", root.transform, new Vector3(-W / 2f + Board / 2f, 0f, CellDepth / 2f), new Vector3(Board, H, CellDepth), wood);
        CreateBox("Right", root.transform, new Vector3(W / 2f - Board / 2f, 0f, CellDepth / 2f), new Vector3(Board, H, CellDepth), wood);

        // Horizontal shelves (between rows, 2 pieces)
        for (int r = 1; r < Rows; r++)
        {
            float y = CellY(r) + CellHeight / 2f + Board / 2f;
            CreateBox($"HShelf_{r}", root.transform, new Vector3(0f, y, CellDepth / 2f), new Vector3(W, Board, CellDepth), wood);
        }
        // Vertical shelves (between columns, 3 pieces)
        for (int c = 1; c < Cols; c++)
        {
            float x = CellX(c) + CellWidth / 2f + Board / 2f;
            CreateBox($"VShelf_{c}", root.transform, new Vector3(x, 0f, CellDepth / 2f), new Vector3(Board, H, CellDepth), wood);
        }

        // Books (36 physical slots, direct children, in (row, col, slot) order)
        var books = new GameObject("Books");
        books.transform.SetParent(root.transform, false);
        books.transform.localPosition = Vector3.zero;
        books.transform.localRotation = Quaternion.identity;

        for (int r = 1; r <= Rows; r++)
            for (int c = 1; c <= Cols; c++)
                for (int i = 0; i < BooksPerCell; i++)
                {
                    float x = CellX(c) + (i - 1) * (BookSpineWidth + 0.02f);
                    float y = CellY(r);
                    float z = BookDepth / 2f; // Book center; the front surface of the spine is at local z=0 (facing the participant)
                    var book = CreateBox($"Book_r{r}_c{c}_{i}", books.transform,
                        new Vector3(x, y, z),
                        new Vector3(BookSpineWidth, BookHeight, BookDepth), bookBaseMat);
                    book.layer = BookLayer; // Book-specific layer, so eye/hand rays hit only books
                    var item = book.AddComponent<BookItem>();
                    item.SetGridPosition(r, c);
                }

        return books.transform;
    }

    private static float CellX(int col) => (col - (Cols + 1) / 2f) * (CellWidth + Board);
    private static float CellY(int row) => (row - (Rows + 1) / 2f) * (CellHeight + Board);

    // ==================== Book-Spine Title Canvas ====================

    private static Transform BuildTitleCanvas()
    {
        var canvasGO = new GameObject("TitleCanvas", typeof(RectTransform));
        var canvas = canvasGO.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.sortingOrder = 5;
        var rect = canvasGO.GetComponent<RectTransform>();
        float W = Cols * CellWidth + (Cols + 1) * Board;
        float H = Rows * CellHeight + (Rows + 1) * Board;
        rect.sizeDelta = new Vector2(W * 1000f, H * 1000f); // mm
        canvasGO.transform.localScale = Vector3.one * 0.001f; // 1 unit = 1mm
        canvasGO.transform.position = new Vector3(0f, ShelfCenterY, ShelfDistance - 0.006f);
        // Faces +Z (UGUI text is on the -Z side, facing the participant)
        canvasGO.transform.rotation = Quaternion.identity;

        // 36 title texts (matching the book slot order)
        var titleRoot = new GameObject("TitleTexts", typeof(RectTransform));
        titleRoot.transform.SetParent(canvasGO.transform, false);
        var titleRootRect = titleRoot.GetComponent<RectTransform>();
        titleRootRect.anchorMin = titleRootRect.anchorMax = new Vector2(0.5f, 0.5f);
        titleRootRect.pivot = new Vector2(0.5f, 0.5f);
        titleRootRect.anchoredPosition = Vector2.zero;
        titleRootRect.sizeDelta = rect.sizeDelta;

        var font = ResolveFont();
        for (int r = 1; r <= Rows; r++)
            for (int c = 1; c <= Cols; c++)
                for (int i = 0; i < BooksPerCell; i++)
                {
                    float x = (CellX(c) + (i - 1) * (BookSpineWidth + 0.02f)) * 1000f;
                    float y = CellY(r) * 1000f;
                    var t = CreateTitleText(titleRoot.transform, new Vector2(x, y), font);
                }

        return titleRoot.transform;
    }

    private static TextMeshProUGUI CreateTitleText(Transform parent, Vector2 anchoredPos, TMP_FontAsset font)
    {
        var go = new GameObject("Title", typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var tmp = go.AddComponent<TextMeshProUGUI>();
        tmp.text = "";
        tmp.fontSize = 22f;
        tmp.enableAutoSizing = true;
        tmp.fontSizeMin = 12f;
        tmp.fontSizeMax = 30f;
        tmp.enableWordWrapping = true;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.color = new Color(0.07f, 0.07f, 0.07f);
        tmp.raycastTarget = false;
        if (font != null) tmp.font = font;
        var rt = tmp.rectTransform;
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = anchoredPos;
        rt.sizeDelta = new Vector2(BookSpineWidth * 1000f, BookHeight * 1000f);
        return tmp;
    }

    // ==================== UI Canvas (Instruction/Target/Feedback) ====================

    private static (TextMeshProUGUI, TextMeshProUGUI, TextMeshProUGUI, TextMeshProUGUI) BuildUICanvas()
    {
        var canvasGO = new GameObject("UICanvas", typeof(RectTransform));
        var canvas = canvasGO.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.sortingOrder = 10;
        var rect = canvasGO.GetComponent<RectTransform>();
        rect.sizeDelta = new Vector2(2000f, 1000f);
        canvasGO.transform.localScale = Vector3.one * 0.001f;
        canvasGO.transform.position = new Vector3(0f, ShelfCenterY, ShelfDistance - 0.3f);
        canvasGO.transform.rotation = Quaternion.identity;

        var font = ResolveFont();

        var instruction = CreateTMPText("InstructionText", canvasGO.transform, "", 44f, Color.white, TextAlignmentOptions.Center);
        SetRect(instruction.rectTransform, new Vector2(0f, 500f), new Vector2(1800f, 260f), font);

        var prompt = CreateTMPText("PromptText", canvasGO.transform, "", 96f, new Color(1f, 0.92f, 0.4f), TextAlignmentOptions.Center);
        SetRect(prompt.rectTransform, new Vector2(0f, 600f), new Vector2(1800f, 360f), font);

        var feedback = CreateTMPText("FeedbackText", canvasGO.transform, "", 72f, Color.green, TextAlignmentOptions.Center);
        SetRect(feedback.rectTransform, new Vector2(0f, 0f), new Vector2(1800f, 260f), font);

        var debug = CreateTMPText("DebugText", canvasGO.transform, "", 40f, Color.white, TextAlignmentOptions.Left);
        SetRect(debug.rectTransform, new Vector2(-880f, -430f), new Vector2(1000f, 220f), font);

        return (instruction, prompt, feedback, debug);
    }

    // ==================== Utilities ====================

    private static GameObject CreateBox(string name, Transform parent, Vector3 localPos, Vector3 localScale, Material mat)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localScale = localScale;
        if (mat != null) go.GetComponent<Renderer>().sharedMaterial = mat;
        return go;
    }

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

    private static TextMeshProUGUI CreateTMPText(string name, Transform parent, string text, float fontSize, Color color, TextAlignmentOptions align)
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

    private static void SetRect(RectTransform rt, Vector2 anchoredPos, Vector2 size, TMP_FontAsset font)
    {
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = anchoredPos;
        rt.sizeDelta = size;
        var tmp = rt.GetComponent<TextMeshProUGUI>();
        if (tmp != null && font != null) tmp.font = font;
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
            Debug.LogError("[BookSearchBuilder] 未找到 XR Origin 预制件，已中止生成。");
            return null;
        }
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        instance.name = "XR Origin";
        Debug.Log("[BookSearchBuilder] 已实例化 XR Origin: " + path);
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
            Debug.LogWarning($"[BookSearchBuilder] 字段 {target.GetType().Name}.{field} 未找到");
            return;
        }
        if (value is UnityEngine.Object o) prop.objectReferenceValue = o;
        else if (value is int i) prop.intValue = i;
        else if (value is float f) prop.floatValue = f;
        so.ApplyModifiedProperties();
    }
}
