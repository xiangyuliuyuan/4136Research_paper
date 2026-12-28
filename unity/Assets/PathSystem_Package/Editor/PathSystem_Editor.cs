using UnityEngine;
using UnityEditor;

namespace PathSystem
{
    /// <summary>
    /// Main editor script for PathSystem
    /// No commentary nor description
    /// </summary>
    public class PathSystem_Editor : EditorWindow
    {
        public static string fullname = "Path System Editor";
        public static PathSystem_Editor win;

        private static Texture2D iconDrawFree;
        private static Texture2D iconDrawLines;

        private static Transform drawGraphic;

        public static void PseAddToEditor()
        {
            SceneView.duringSceneGui += OnScene;
        }
        public static void PseRemoveFromEditor()
        {
            SceneView.duringSceneGui -= OnScene;
        }

        [MenuItem("Window/Path System - Path Creator")]
        public static void PseInitialize()
        {
            PathSystem_Editor pth = (PathSystem_Editor)GetWindow(typeof(PathSystem_Editor));
            pth.minSize = new Vector2(350, 300);
            pth.maxSize = new Vector2(350, 300);
            win = pth;
            pth.Show();

            iconDrawFree = (Texture2D)Resources.Load("iconFreeDraw", typeof(Texture2D));
            iconDrawLines = (Texture2D)Resources.Load("iconLineDraw", typeof(Texture2D));

            pseMinimumDistancestr = pseMinimumDistance.ToString();

            if(drawGraphic != null)
                DestroyImmediate(drawGraphic.gameObject);

            drawGraphic = GameObject.CreatePrimitive(PrimitiveType.Sphere).transform;
            Material graphicMaterial = new Material(Shader.Find("Unlit/Color"));
            graphicMaterial.SetColor("_Color", Color.green);
            drawGraphic.GetComponent<Renderer>().sharedMaterial = graphicMaterial;
            DestroyImmediate(drawGraphic.GetComponent<Collider>());
            drawGraphic.name = "InternalPathDrawingGraphic";
            drawGraphic.hideFlags = HideFlags.HideInHierarchy;

            SceneView.duringSceneGui += OnScene;
        }

        [MenuItem("GameObject/Create Other/Path System/Create Line")]
        public static void PseCreateLine()
        {
            GameObject newLine = new GameObject("PathBranch_Line");
            newLine.AddComponent<PathSystem_Branch>();
            newLine.transform.position = SceneView.lastActiveSceneView.camera.transform.position + SceneView.lastActiveSceneView.camera.transform.forward * 8f;

            GameObject n = new GameObject("Point0");
            n.transform.parent = newLine.transform;
            n.transform.localPosition = Vector3.zero;
            GameObject n1 = new GameObject("Bezier");
            n1.transform.parent = n.transform;
            n1.transform.localPosition = Vector3.zero + Vector3.forward * 6f + Vector3.left * 6f;
            n = new GameObject("Point1");
            n.transform.parent = newLine.transform;
            n.transform.localPosition = Vector3.zero + Vector3.forward * 12f;
            n1 = new GameObject("Bezier");
            n1.transform.parent = n.transform;
            n1.transform.localPosition = Vector3.zero + -Vector3.forward * 6f + Vector3.right * 6f;
        }

        [MenuItem("GameObject/Create Other/Path System/Create Triangle")]
        public static void PseCreateTriangle()
        {
            GameObject newLine = new GameObject("PathBranch_Triangle");
            newLine.AddComponent<PathSystem_Branch>();
            newLine.transform.position = SceneView.lastActiveSceneView.camera.transform.position + SceneView.lastActiveSceneView.camera.transform.forward * 8f;

            GameObject n = new GameObject("Point0");
            n.transform.parent = newLine.transform;
            n.transform.localPosition = Vector3.zero;
            GameObject n1 = new GameObject("Bezier");
            n1.transform.parent = n.transform;
            n1.transform.localPosition = Vector3.zero + Vector3.right * 12f;
            n = new GameObject("Point1");
            n.transform.parent = newLine.transform;
            n.transform.localPosition = Vector3.zero + Vector3.forward * 12f + Vector3.right * 12f;
            n1 = new GameObject("Bezier");
            n1.transform.parent = n.transform;
            n1.transform.localPosition = Vector3.zero + -Vector3.right * 12f + Vector3.forward * 6f;
            n = new GameObject("Point2");
            n.transform.parent = newLine.transform;
            n.transform.localPosition = Vector3.zero + Vector3.forward * 12f + -Vector3.right * 12f;
            n1 = new GameObject("Bezier");
            n1.transform.parent = n.transform;
            n1.transform.localPosition = Vector3.zero + -Vector3.forward * 12f;
        }

        [MenuItem("GameObject/Create Other/Path System/Create Square")]
        public static void PseCreateSquare()
        {
            GameObject newLine = new GameObject("PathBranch_Square");
            newLine.AddComponent<PathSystem_Branch>();
            newLine.transform.position = SceneView.lastActiveSceneView.camera.transform.position + SceneView.lastActiveSceneView.camera.transform.forward * 8f;

            GameObject n = new GameObject("Point0");
            n.transform.parent = newLine.transform;
            n.transform.localPosition = Vector3.zero;
            GameObject n1 = new GameObject("Bezier");
            n1.transform.parent = n.transform;
            n1.transform.localPosition = Vector3.zero + Vector3.right * 6f + -Vector3.forward * 6f;
            n = new GameObject("Point1");
            n.transform.parent = newLine.transform;
            n.transform.localPosition = Vector3.zero + Vector3.right * 12f;
            n1 = new GameObject("Bezier");
            n1.transform.parent = n.transform;
            n1.transform.localPosition = Vector3.zero + Vector3.right * 6f + Vector3.forward * 6f;
            n = new GameObject("Point2");
            n.transform.parent = newLine.transform;
            n.transform.localPosition = Vector3.zero + Vector3.forward * 12f + Vector3.right * 12f;
            n1 = new GameObject("Bezier");
            n1.transform.parent = n.transform;
            n1.transform.localPosition = Vector3.zero + Vector3.forward * 6f + -Vector3.right * 6;
            n = new GameObject("Point3");
            n.transform.parent = newLine.transform;
            n.transform.localPosition = Vector3.zero + Vector3.forward * 12f;
            n1 = new GameObject("Bezier");
            n1.transform.parent = n.transform;
            n1.transform.localPosition = Vector3.zero + -Vector3.right * 6f + -Vector3.forward * 6f;
        }

        private void OnDestroy()
        {
            DestroyImmediate(drawGraphic.gameObject);
            drawGraphic = null;
            SceneView.duringSceneGui -= OnScene;
        }

        private void OnGUI()
        {
            S();
            L(fullname, 18, TextAnchor.MiddleCenter);
            P();
            L("Select a Drawing tool below...");
            BH();
            if(B("", iconDrawFree))
                drawType = DrawType.Free;
            S(5);
            if (B("", iconDrawLines))
                drawType = DrawType.Lines;
            EH();
            L(drawType.ToString(), 9, TextAnchor.MiddleCenter);
            P();
            if (drawType == DrawType.Free)
            {
                L("Minimum Drawing Distance");
                pseMinimumDistancestr = GUILayout.TextField(pseMinimumDistancestr);
                if (B("Apply Distance Value", null, false))
                {
                    float.TryParse(pseMinimumDistancestr, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out pseMinimumDistance);
                    if (pseMinimumDistance < 1.0f)
                    {
                        EditorUtility.DisplayDialog("Warning", "Minimum distance value is 1.0!", "OK");
                        pseMinimumDistance = 1.0f;
                    }
                }
            }
            P();
            pseCurrentBranch = EditorGUILayout.ObjectField("Draw Into Branch", pseCurrentBranch, typeof(PathSystem_Branch), true) as PathSystem_Branch;
            if (drawType == DrawType.Free)
                pseCreateNewBranchOnRelease = GUILayout.Toggle(pseCreateNewBranchOnRelease, "Create New Branch On Release");
            else
            {
                if(B("Create New Path Branch",null,false))
                {
                    previousPoint = null;
                    currentPoint = null;
                    pseCurrentBranch = null;
                    keyHold = false;
                    pressed = false;
                }
            }
            P();
        }

        #region GUI Internal & Editor Methods

        private static bool B(string t, Texture2D i, bool Rectangular = true)
        {
            if(Rectangular)
                return GUILayout.Button(new GUIContent(t, i), GUILayout.Width(60), GUILayout.Height(60));
            else
                return GUILayout.Button(new GUIContent(t, i));
        }
        private static void BV()
        {
            GUILayout.BeginVertical("Box");
        }
        private static void EV()
        {
            GUILayout.EndVertical();
        }
        private static void BH()
        {
            GUILayout.BeginHorizontal("Box");
            GUILayout.FlexibleSpace();
        }
        private static void EH()
        {
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
        }
        private static void S(float v = 10)
        {
            GUILayout.Space(v);
        }
        private static void L(string t, int fontSize = 10, TextAnchor align = TextAnchor.MiddleLeft)
        {
            GUIStyle style = new GUIStyle();
            style.normal.textColor = Color.white;
            style.fontSize = fontSize;
            style.alignment = align;
            try
            {
                GUILayout.Label("   " + t, style);
            }
            catch { }
        }
        private static void P()
        {
            S(5);
            GUILayout.Box("", GUILayout.Height(5),GUILayout.Width(win.position.width));
            S(5);
        }

        #endregion

        public enum DrawType { Free, Lines};
        public static DrawType drawType;

        public static PathSystem_Branch pseCurrentBranch;
        public static float pseMinimumDistance = 2.5f;
        private static string pseMinimumDistancestr;
        private static bool pseCreateNewBranchOnRelease = true;

        private static Transform previousPoint;
        private static Transform currentPoint;

        private static bool keyHold = false;
        private static bool pressed = false;

        private static void OnScene(SceneView sceneview)
        {
            Handles.BeginGUI();
            GUILayout.BeginArea(new Rect(20, 10, SceneView.lastActiveSceneView.position.width-40, SceneView.lastActiveSceneView.position.height-30));

            BH();
            if (drawType == DrawType.Free)
            {
                GUILayout.Box(iconDrawFree, GUILayout.Width(30), GUILayout.Height(30));
                BV();
                L("Locate cursor on object with collider, hold Left-Shift to draw and move with the cursor");
                if(pseCurrentBranch)
                    L("Branch Points: "+pseCurrentBranch.transform.childCount.ToString());
                EV();
            }
            else
            { 
                GUILayout.Box(iconDrawLines, GUILayout.Width(30), GUILayout.Height(30));
                BV();
                L("Locate cursor on object with collider & press Left-Shift to create line");
                if (pseCurrentBranch)
                    L("Branch Points: " + pseCurrentBranch.transform.childCount.ToString());
                EV();
            }
            EH();

            GUILayout.EndArea();
            Handles.EndGUI();

            Ray ray = HandleUtility.GUIPointToWorldRay(Event.current.mousePosition);
            bool raying = Physics.Raycast(ray, out RaycastHit hit);
            bool hitcol = hit.collider;

            if(raying && hitcol)
                drawGraphic.position = hit.point;

            if (!Event.current.shift && keyHold)
            {
                previousPoint = null;
                currentPoint = null;
                if (pseCreateNewBranchOnRelease && drawType != DrawType.Lines)
                    pseCurrentBranch = null;
                keyHold = false;
                pressed = false;
                return;
            }
            else if (Event.current.shift && !keyHold)
                keyHold = true;
            else if (!Event.current.shift)
                return;

            if (!raying || !hitcol)
                return;

            if (pseCurrentBranch == null)
            {
                pseCurrentBranch = new GameObject("PathBranch").AddComponent<PathSystem_Branch>();
                Undo.RegisterCreatedObjectUndo(pseCurrentBranch.gameObject, "Branch drawn");

                Transform newPoint = new GameObject("Point0").transform;
                Transform newPoint2 = new GameObject("PointBezier" + pseCurrentBranch.transform.childCount.ToString()).transform;
                newPoint2.parent = newPoint;
                newPoint2.localPosition = Vector3.zero;
                newPoint.position = hit.point;
                previousPoint = newPoint;
                previousPoint.parent = pseCurrentBranch.transform;

                Undo.RegisterCreatedObjectUndo(newPoint.gameObject, "Branch drawn");
                Undo.RegisterCreatedObjectUndo(newPoint2.gameObject, "Branch drawn");
            }
            else
            {
                if (drawType == DrawType.Free)
                {
                    if (previousPoint == null && pseCurrentBranch.transform.childCount > 0)
                        previousPoint = pseCurrentBranch.transform.GetChild(pseCurrentBranch.transform.childCount - 1);
                    if (currentPoint != null)
                    {
                        currentPoint.position = hit.point;
                        if (Vector3.Distance(previousPoint.position, currentPoint.position) > pseMinimumDistance)
                        {
                            previousPoint = currentPoint;
                            Transform newPoint = new GameObject("Point" + pseCurrentBranch.transform.childCount.ToString()).transform;
                            Transform newPoint2 = new GameObject("PointBezier" + pseCurrentBranch.transform.childCount.ToString()).transform;
                            Undo.RegisterCreatedObjectUndo(newPoint.gameObject, "Branch drawn");
                            Undo.RegisterCreatedObjectUndo(newPoint2.gameObject, "Branch drawn");
                            newPoint2.parent = newPoint;
                            newPoint2.localPosition = Vector3.zero;
                            currentPoint = newPoint;
                            currentPoint.parent = pseCurrentBranch.transform;
                        }
                    }
                    else
                    {
                        Transform newPoint = new GameObject("Point" + pseCurrentBranch.transform.childCount.ToString()).transform;
                        Transform newPoint2 = new GameObject("PointBezier" + pseCurrentBranch.transform.childCount.ToString()).transform;
                        Undo.RegisterCreatedObjectUndo(newPoint.gameObject, "Branch drawn");
                        Undo.RegisterCreatedObjectUndo(newPoint2.gameObject, "Branch drawn");
                        newPoint2.parent = newPoint;
                        newPoint2.localPosition = Vector3.zero;
                        newPoint.position = hit.point;
                        currentPoint = newPoint;
                        currentPoint.parent = pseCurrentBranch.transform;
                    }
                }
                else
                {
                    if (previousPoint == null && pseCurrentBranch.transform.childCount > 0)
                        previousPoint = pseCurrentBranch.transform.GetChild(pseCurrentBranch.transform.childCount - 1);

                    if (pressed)
                        return;
                   
                    Transform newPoint = new GameObject("Point" + pseCurrentBranch.transform.childCount.ToString()).transform;
                    Transform newPoint2 = new GameObject("PointBezier" + pseCurrentBranch.transform.childCount.ToString()).transform;
                    Undo.RegisterCreatedObjectUndo(newPoint.gameObject, "Branch drawn");
                    Undo.RegisterCreatedObjectUndo(newPoint2.gameObject, "Branch drawn");
                    newPoint2.parent = newPoint;
                    newPoint2.localPosition = Vector3.zero;
                    newPoint.position = hit.point;
                    currentPoint = newPoint;
                    currentPoint.parent = pseCurrentBranch.transform;
                    pressed = true;
                }
            }
        }
    }
}
