using System.Collections.Generic;
using UnityEngine;

namespace NeonVoid.Player
{
    /// <summary>
    /// The XZ extent of each place the player can stand in (the hub, the motherboard, a built
    /// area), so the look-ahead camera keeps its focus inside the place the player is in.
    /// <para>
    /// [확정] docs/00 section 3: 카메라는 … 맵 경계 준수. The loop scene used to open the
    /// camera's bounds to ±4000 because its places are hundreds of units apart and one fixed
    /// rectangle could not fit all of them; that left no boundary at all. Places register here
    /// when they are built and leave when they are taken away.
    /// </para>
    /// </summary>
    public static class CameraPlaceBounds
    {
        private static readonly List<KeyValuePair<Object, Rect>> Places = new List<KeyValuePair<Object, Rect>>();

        public static int Count => Places.Count;

        /// <summary>Registers or replaces the extent owned by <paramref name="owner"/>.</summary>
        public static void Set(Object owner, Rect xz)
        {
            if (owner == null) return;
            Remove(owner);
            Places.Add(new KeyValuePair<Object, Rect>(owner, xz));
        }

        /// <summary>The XZ footprint of every renderer under <paramref name="root"/>, or false when there is none.</summary>
        public static bool TryMeasure(GameObject root, out Rect xz)
        {
            xz = default;
            if (root == null) return false;
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>();
            bool any = false;
            Bounds bounds = default;
            foreach (Renderer renderer in renderers)
            {
                if (renderer is LineRenderer) continue;
                // Machinery under the void is not somewhere the player can be.
                if (renderer.GetComponentInParent<NeonVoid.Presentation.AreaSceneryVisual>() != null) continue;
                if (!any) { bounds = renderer.bounds; any = true; }
                else bounds.Encapsulate(renderer.bounds);
            }
            if (!any) return false;
            xz = Rect.MinMaxRect(bounds.min.x, bounds.min.z, bounds.max.x, bounds.max.z);
            return true;
        }

        public static void Remove(Object owner)
        {
            for (int i = Places.Count - 1; i >= 0; --i)
                if (Places[i].Key == owner || Places[i].Key == null)
                    Places.RemoveAt(i);
        }

        /// <summary>
        /// The smallest registered place containing <paramref name="pointXZ"/> (with a little
        /// slack for standing on an edge), or false when the point is in none of them.
        /// </summary>
        public static bool TryFind(Vector2 pointXZ, out Rect xz, float slackUnits = 2f)
        {
            xz = default;
            float best = float.MaxValue;
            bool found = false;
            for (int i = Places.Count - 1; i >= 0; --i)
            {
                if (Places[i].Key == null) { Places.RemoveAt(i); continue; }
                Rect r = Places[i].Value;
                if (pointXZ.x < r.xMin - slackUnits || pointXZ.x > r.xMax + slackUnits ||
                    pointXZ.y < r.yMin - slackUnits || pointXZ.y > r.yMax + slackUnits)
                    continue;
                float area = r.width * r.height;
                if (area < best) { best = area; xz = r; found = true; }
            }
            return found;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetForPlaySession() => Places.Clear();
    }
}
