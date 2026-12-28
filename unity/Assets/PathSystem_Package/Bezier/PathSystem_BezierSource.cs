using UnityEngine;

namespace PathSystem
{
    /// <summary>
    /// Path System - main component for bezier curves on pathes
    /// Written by Matej Vanco in 2020, last update in July 2022
    /// </summary>
    public class PathSystem_BezierSource
    {
        public int bezierQuality = 32; // Quality can be changed anytime, 32 is default.
        private int bezierIndex = 0;

        public struct BezierParams
        {
            public Transform p1;
            public Transform p2;
            public Transform b;
        }

        /// <summary>
        /// Get point from bezier branch
        /// </summary>
        public Vector3 GetPoint(BezierParams bezierParams, ref bool pointBranchisDone)
        {
            float t = bezierIndex / (float)bezierQuality;
            if (bezierIndex > bezierQuality)
            {
                pointBranchisDone = true;
                bezierIndex = 0;
            }
            return BezierFormula(bezierParams.p1.position, bezierParams.b.position, bezierParams.p2.position, t);
        }

        /// <summary>
        /// Get point from bezier branch
        /// </summary>
        public Vector3 GetPoint(BezierParams BezierParams, int index)
        {
            float t = index / (float)bezierQuality;
            return BezierFormula(BezierParams.p1.position, BezierParams.b.position, BezierParams.p2.position, t);
        }

        /// <summary>
        /// Move current bezier index upwards
        /// </summary>
        public void NextIndex()
        {
            bezierIndex++;
        }

        /// <summary>
        /// Well-known bezier formula (Quadratic)
        /// </summary>
        private static Vector3 BezierFormula(Vector3 p1, Vector3 b, Vector3 p2, float t)
        {
            float u = 1 - t;
            float tt = t * t;
            float uu = u * u;
            Vector3 p = uu * p1;
            p += 2 * u * t * b;
            p += tt * p2;
            return p;
        }
    }
}