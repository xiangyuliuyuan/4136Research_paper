using UnityEngine;
using UnityEditor;

namespace PathSystem
{
    /// <summary>
    /// Main editor script for PathSystem Object.
    /// No commentary nor description
    /// </summary>
    [CanEditMultipleObjects]
    [CustomEditor(typeof(PathSystem_Object))]
    public class PathSystem_ObjectEditor : Editor
    {
        public override void OnInspectorGUI()
        {
            PathSystem_Object pathSysSrc = (PathSystem_Object)target;

            S();

            BV();
            S(5);
            DrawProperty("psSimulateOnStart", "Simulate On Start", "If enabled, the object will start following the path branch");
            DrawProperty("psUpdateMovement", "Update Movement", "If enabled, the object will move along the path right after the start");
            DrawProperty("psContinueInPath", "Continue In Path", "If disabled, the object will be teleported to the very first path node on Start. Otherwise the object will smoothly continue from the current position to the nearest node");
            S(5);
            BV();
            if (pathSysSrc.psCurrentBranch == null)
                GUI.color = new Color(2.0f, 1, 1);
            DrawProperty("psCurrentBranch", "Target Path Branch");
            GUI.color = Color.white;
            EV();
            S();
            if (!pathSysSrc.psUpdateMovement)
                GUI.color = Color.gray;
            else
                GUI.color = Color.white;
            L("Essential Parameters");
            BV();
            DrawProperty("psRadialType", "• Radial Type", "If enabled, the node will be set to radial-path system");
            DrawProperty("psUseGravity", "• Use Gravity", "If enabled, the node will accelerate by it's angle & apply true laws of physics");
            DrawProperty("psCopyPathRotation", "• Copy Path Rotation", "If enabled, the object will rotate along the path direction");
            if (pathSysSrc.psCopyPathRotation)
            {
                DrawProperty("psUseNaturalAngularRotation", "   • Use Angular Rotation", "If enabled, the node will rotate by the impact of the upcoming angle");
                pathSysSrc.psCopyNodeRotation = false;
                pathSysSrc.psLookAt = false;
            }
            else
            {
                DrawProperty("psCopyNodeRotation", "• Copy Node Rotation", "If enabled, the object will copy the current node rotation");
                if (!pathSysSrc.psCopyNodeRotation)
                    DrawProperty("psLookAt", "• Look At", "If enabled, the object will be able to 'look at' the specific object");
                else pathSysSrc.psLookAt = false;
            }
            S(3);
            DrawProperty("psMinimumNodeDistance", "Min Node Distance", "Minimum node distance - the less number is, the more time it takes to travel to the node");
            EV();
            
            S();

            L("Object Additional Offsets");
            BV();
            if (pathSysSrc.psRadialType)
            {
                BV();
                DrawProperty("psRadius", "Radius", "Positional-radius of the object on nodes");
                EV();
            }
            if(pathSysSrc.psLookAt && !pathSysSrc.psCopyPathRotation)
            {
                BV();
                DrawProperty("psLookAtSource", "Look At Target");
                EV();
            }
            DrawProperty("psPositionOffset", "Position Offset", "Object position offset on the path");
            DrawProperty("psRotationOffset", "Rotation Offset", "Object rotation offset on the path");
            EV();
            S();

            L("Value Transitions");
            BV();
            DrawProperty("psMovementSmooth", "Movement Smooth");
            DrawProperty("psRotationSmooth", "Rotation Smooth");
            S(3);
            DrawProperty("psSpeedTransition", "Speed Transition","The value of the speed transition");
            DrawProperty("psSpeedBreak", "Speed Break","Initial speed breaker");
            DrawProperty("psTurnTransition", "Turn Transition","The value of the turning transition");
            EV();

            S(5);

            L("Speed Parameters");
            BV();
            if(!pathSysSrc.psUseGravity)
                DrawProperty("psDefaultSpeed", "Default Speed");
            S(2);
            DrawProperty("psMaxSpeed", "Max Speed");
            DrawProperty("psMinSpeed", "Min Speed");
            EV();

            S(5);

            if (pathSysSrc.psCopyPathRotation && pathSysSrc.psUseNaturalAngularRotation)
            {
                L("Turning Parameters");
                BV();
                DrawProperty("psTurnSwingBias", "Turn Swing Bias","Turning bias breaker");
                DrawProperty("psTurnSwingMaxAngle", "Max Turn Angle");
                EV();

                S(5);
            }

            L("Current Essential Parameters (Read-only)");
            BV();
            DrawProperty("psCurrentSpeed", "Current Speed");
            DrawProperty("psCurrentBoost", "Current Boost");
            DrawProperty("psCurrentTurn", "Current Turn");
            DrawProperty("psInternalTotalRounds", "Total Rounds");
            EV();

            S();

            L("Audio & Sounds");
            BV();
            DrawProperty("psUseAudioEffect", "Use Audio Effect");
            if(pathSysSrc.psUseAudioEffect)
                DrawProperty("psAudioEffect", "Audio Source");
            EV();

            S();

            L("Path Options");
            BV();
            DrawProperty("psLoopPath", "Loop Path");
            if (pathSysSrc.psLoopPath == false)
                DrawProperty("psRounds", "Count Of Rounds");
            DrawProperty("psAdaptToUpcomingNode", "Adapt To Upcoming Node", "If disabled, the object after the end of the path will reset it's position & rotation to the first node in branch");
            DrawProperty("psOnPathEnd", "On Path End");
            EV();

            S();

            EV();

            serializedObject.Update();
            serializedObject.ApplyModifiedProperties();
        }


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

        private void S(float v = 10)
        {
            GUILayout.Space(v);
        }

        private void L(string t)
        {
            GUILayout.Label(t);
        }

        private void DrawProperty(string propName, string propText = "", string toolTip = "")
        {
            if (string.IsNullOrEmpty(propText))
                propText = propName;
            SerializedProperty s = serializedObject.FindProperty(propName);
            EditorGUILayout.PropertyField(s, new GUIContent(propText, toolTip));
            serializedObject.ApplyModifiedProperties();
        }
    }
}
