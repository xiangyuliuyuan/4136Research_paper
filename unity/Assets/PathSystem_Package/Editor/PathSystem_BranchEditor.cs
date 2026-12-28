using UnityEngine;
using UnityEditor;
using System.Collections.Generic;

namespace PathSystem
{
    /// <summary>
    /// Main editor window for the Branch component
    /// </summary>
    [CanEditMultipleObjects]
    [CustomEditor(typeof(PathSystem_Branch))]
    public class PathSystem_BranchEditor : Editor
    {
        private PathSystem_Branch targetBranch;

        private void OnEnable()
        {
            targetBranch = (PathSystem_Branch)target;
        }

        private void CreatePoint(int insert = -1)
        {
            GameObject newNode = new GameObject("Point" + (targetBranch.transform.childCount+1));
            newNode.transform.parent = targetBranch.transform;
            GameObject newNodeBezier = new GameObject("PointBezier" + (targetBranch.transform.childCount+1));
            newNodeBezier.transform.parent = newNode.transform;
            newNodeBezier.transform.localPosition = Vector3.zero;

            if(insert!=-1)
            {
                newNode.transform.position = targetBranch.transform.GetChild(insert).position + Vector3.forward * 4;
                newNode.transform.SetSiblingIndex(insert);
            }
            else
            {
                if (targetBranch.transform.childCount > 0)
                    newNode.transform.position = targetBranch.transform.GetChild(targetBranch.transform.childCount - 1).position + Vector3.forward * targetBranch.transform.childCount;
                else
                    newNode.transform.position = targetBranch.transform.position + Vector3.forward * targetBranch.transform.childCount;
            }
        }

        private void RemovePoint(int atIndex = -1)
        {
            if (atIndex != -1)
            {
                try
                {
                    DestroyImmediate(targetBranch.transform.GetChild(atIndex).gameObject);
                }
                catch { }
            }
            else
            {
                if(targetBranch.transform.childCount>0)
                    DestroyImmediate(targetBranch.transform.GetChild(targetBranch.transform.childCount-1).gameObject);
            }
        }

        public override void OnInspectorGUI()
        {
            S();

            BV();
            DrawProperty("psRootNode", "Root Node", "Leave this field empty if the root node is THIS object [Default]");
            EV();
            if (targetBranch.psGetNodesOption == PathSystem_Branch.GetNodesOption.GetAllChildren)
            {
                BH();
                if (GUILayout.Button("Add a New Node", GUILayout.MaxWidth(240)))
                    CreatePoint();
                if (GUILayout.Button("Remove a Last Node", GUILayout.MaxWidth(240)))
                    RemovePoint();
                EH();
                S(5);
                if (targetBranch.transform.childCount > 0)
                {
                    BV();
                    string sel = "";
                    if (selIndex >= 0 && selIndex < targetBranch.transform.childCount)
                        sel = targetBranch.transform.GetChild(selIndex).name;
                    if (!string.IsNullOrEmpty(sel))
                    {
                        L("Selected: " + sel);
                        BH();
                        if (GUILayout.Button("Insert a New Node"))
                            CreatePoint(selIndex);
                        if (GUILayout.Button("Remove the Selected Node"))
                            RemovePoint(selIndex);
                        EH();
                    }
                    EV();
                }
                if (GUILayout.Button("Clear All Nodes"))
                {
                    if (!EditorUtility.DisplayDialog("Warning", "This will clear all your nodes & you won't be able to undo. Are you sure?", "Yes", "No"))
                        return;
                    for (int i = targetBranch.transform.childCount - 1; i >= 0; i--)
                        DestroyImmediate(targetBranch.transform.GetChild(i).gameObject);
                    Repaint();
                    return;
                }
            }
            S();

            BV();
            DrawProperty("psAdjustNodesRotation", "Adjust Nodes Rotation", "If enabled, the nodes will adjust their rotations toward each other");
            S(5);
            DrawProperty("psSetToBezier", "Use Bezier Curve", "If enabled, the path nodes will be set to the bezier curves");
            if (targetBranch.psSetToBezier)
                DrawProperty("psBezierQuality", "Bezier Quality", "Bezier Quality value [The higher the value is, the more performance it takes. Default - 60]");
            EV();

            S();
            BV();
            DrawProperty("psGetNodesOption", "Get Nodes Option", "Select the option of receiving the nodes on start");
            S(5);
            BV();
            switch (targetBranch.psGetNodesOption)
            {
                case PathSystem_Branch.GetNodesOption.GetAllChildrenByTag:
                    HB("Nodes will be received right after startup - you will not see anything in the editor");
                    L("Nodes will be received from the root's children by tag");
                    DrawProperty("psGetByTag", "Tag");
;                    break;
                case PathSystem_Branch.GetNodesOption.GetAllChildrenByScript:
                    HB("Nodes will be received right after startup - you will not see anything in the editor");
                    L("Nodes will be received from the root's children by the included monobehaviour");
                    DrawProperty("psGetByScript", "Mono Behaviour");
                    break;
                case PathSystem_Branch.GetNodesOption.SpecificObjects:
                    L("Select specific nodes");
                    DrawProperty("psNodes", "Specific Objects","",true);
                    break;

                default:
                    L("Nodes will be received from the root's children");
                    L("Current children count: " + targetBranch.transform.childCount.ToString());
                    break;
            }
            EV();
            EV();

            BV();
            DrawProperty("psGenerateLineRenderer", "Generate Line Renderer");
            if (targetBranch.psGenerateLineRenderer)
            {
                S(5);
                BV();
                DrawProperty("psUpdateLineRendererEveryFrame", "Update Line Every Frame");
                DrawProperty("psCustomLineRenderer", "Get Line From Prefab");
                if(targetBranch.psCustomLineRenderer)
                    DrawProperty("psCustomLineRendererObj", "Line Prefab");
                else
                {
                    DrawProperty("psLineRendererWidth", "Line Width");
                    DrawProperty("psLineRendererColor", "Line Color");
                }
                DrawProperty("psLoopLine", "Loop Line");
                HB("Line renderer is generated only at runtime", MessageType.None);
                EV();
            }
            EV();

            BV();
            DrawProperty("psEnableGizmos", "Enable Gizmos");
            if (targetBranch.psEnableGizmos)
            {
                S(5);
                BV();
                DrawProperty("psPathColor", "Path Color");
                DrawProperty("psLabelColor", "Label Color");
                S(5);
                DrawProperty("psLabelSize", "Label Size");
                DrawProperty("psLabelOffsetSize", "Label Offset");
                DrawProperty("psPathHandlesSize", "Path Handles Size");
                EV();
            }
            EV();
        }

        private List<Transform> ndsCache = new List<Transform>();

        // Handles processor (nonbezier-bezier) in Scene Window

        private void OnSceneGUI()
        {
            if (!targetBranch.psEnableGizmos)
                return;

            if (!Application.isPlaying)
            {
                if (targetBranch.psGetNodesOption == PathSystem_Branch.GetNodesOption.GetAllChildrenByTag || targetBranch.psGetNodesOption == PathSystem_Branch.GetNodesOption.GetAllChildrenByScript)
                    return;
                if (targetBranch.psGetNodesOption == PathSystem_Branch.GetNodesOption.SpecificObjects)
                {
                    if (targetBranch.psNodes == null || targetBranch.psNodes.Count == 0) return;
                    if (ndsCache.Count != targetBranch.psNodes.Count)
                    {
                        ndsCache.Clear();
                        ndsCache.AddRange(targetBranch.psNodes);
                    }
                }
                else if (targetBranch.psGetNodesOption == PathSystem_Branch.GetNodesOption.GetAllChildren)
                {
                    if (ndsCache.Count != targetBranch.transform.childCount)
                    {
                        ndsCache.Clear();
                        for (int i = 0; i < targetBranch.transform.childCount; i++)
                            ndsCache.Add(targetBranch.transform.GetChild(i));
                    }
                }
            }
            else
            {
                if (targetBranch.psNodes == null || targetBranch.psNodes.Count == 0) return;
                if (ndsCache.Count != targetBranch.psNodes.Count)
                {
                    ndsCache.Clear();
                    ndsCache.AddRange(targetBranch.psNodes);
                }
            }

            if (ndsCache == null || ndsCache.Count < 1)
                return;

            if (targetBranch.psBezierBase == null && targetBranch.psSetToBezier)
                targetBranch.psBezierBase = new PathSystem_BezierSource();

            Handles.color = targetBranch.psPathColor;

            for (int i = 0; i < ndsCache.Count; i++)
            {
                Transform node0 = ndsCache[i];
                if (node0 == null) continue;

                node0.position = ReturnHandlePoint(node0, i);

                if (targetBranch.psSetToBezier)
                {
                    Transform node1;
                    if (i + 1 < ndsCache.Count)
                        node1 = ndsCache[i + 1];
                    else
                        node1 = ndsCache[0];

                    if (node1 == null) continue;

                    PathSystem_BezierSource.BezierParams bp = new PathSystem_BezierSource.BezierParams();
                    bp.p1 = node0;
                    bp.p2 = node1;
                    bp.b = node0.GetChild(0);

                    bp.b.position = ReturnHandlePoint(bp.b, i, false);

                    targetBranch.psBezierBase.bezierQuality = targetBranch.psBezierQuality;
                    targetBranch.psBezierBase.bezierQuality = (targetBranch.psBezierBase.bezierQuality <= 0) ? 1 : targetBranch.psBezierBase.bezierQuality;
                    for (int x = 0; x < targetBranch.psBezierBase.bezierQuality; x++)
                    {
                        Vector3 vec1 = targetBranch.psBezierBase.GetPoint(bp, x);
                        Vector3 vec2 = targetBranch.psBezierBase.GetPoint(bp, x + 1);
                        Handles.DrawLine(vec1, vec2);
                    }

                    Handles.DrawLine(node0.position, bp.b.position);
                }
                else if (i + 1 < ndsCache.Count)
                    Handles.DrawLine(node0.position, ndsCache[i + 1].position);
                else
                    Handles.DrawLine(node0.position, ndsCache[0].position);
            }
        }

        private Quaternion hRot;
        private int selIndex;
        private Vector3 ReturnHandlePoint(Transform point, int indx, bool isRootPoint = true)
        {
            hRot = Tools.pivotRotation == PivotRotation.Local ? targetBranch.transform.rotation : Quaternion.identity;
            float size = targetBranch.psPathHandlesSize;
            if (isRootPoint == false)
                size /= 2;

            GUIStyle style = new GUIStyle();
            style.normal.textColor = targetBranch.psLabelColor;
            style.fontSize = targetBranch.psLabelSize;

            if (Handles.Button(point.position, hRot, size, size, Handles.DotHandleCap))
            {
                selIndex = indx;
                Repaint();
            }

            if (selIndex == indx)
            {
                EditorGUI.BeginChangeCheck();
                point.position = Handles.DoPositionHandle(point.position, hRot);
                if (EditorGUI.EndChangeCheck())
                {
                    Undo.RegisterCompleteObjectUndo(point, "Point Moved");
                    EditorUtility.SetDirty(targetBranch);
                }
            }

            if (isRootPoint)
                Handles.Label(point.position + Vector3.up * targetBranch.psLabelOffsetSize + Vector3.right * targetBranch.psLabelOffsetSize, indx.ToString(), style);

            return point.position;
        }

        // Editor helpers - begin/end vertical/horizontal, space, label & draw property

        private void BV()
        {
            EditorGUI.indentLevel += 1;
            GUILayout.BeginVertical("Box");
        }
        private void EV()
        {
            GUILayout.EndVertical();
            EditorGUI.indentLevel -= 1;
        }
        private void BH()
        {
            GUILayout.BeginHorizontal("Box");
        }
        private void EH()
        {
            GUILayout.EndHorizontal();
        }
        private void HB(string txt, MessageType msgtp = MessageType.Warning)
        {
            EditorGUILayout.HelpBox(txt, msgtp);
        }
        private void S(float siz = 10)
        {
            GUILayout.Space(siz);
        }
        private void L(string t)
        {
            EditorGUILayout.LabelField(t);
        }
        private void DrawProperty(string propName, string propText = "", string toolTip = "", bool _list = false)
        {
            if (string.IsNullOrEmpty(propText))
                propText = propName;
            SerializedProperty s = serializedObject.FindProperty(propName);
            EditorGUILayout.PropertyField(s, new GUIContent(propText, toolTip), _list);
            serializedObject.ApplyModifiedProperties();
        }
    }
}