using System.Collections.Generic;
using UnityEngine;

/// <summary>Bounds helpers shared by the anchor adapters and the placer. All directions are unit axis vectors.</summary>
public static class LevelPopulationGeometry
{
    static readonly List<Renderer> s_renderers = new List<Renderer>();
    static readonly List<Collider> s_colliders = new List<Collider>();
    static readonly List<Collider2D> s_colliders2D = new List<Collider2D>();

    /// <summary>Largest coordinate of <paramref name="b"/> along <paramref name="dir"/>.</summary>
    public static float MaxAlong(Bounds b, Vector3 dir) => Vector3.Dot(b.center, dir) + HalfAlong(b, dir);

    /// <summary>Smallest coordinate of <paramref name="b"/> along <paramref name="dir"/>.</summary>
    public static float MinAlong(Bounds b, Vector3 dir) => Vector3.Dot(b.center, dir) - HalfAlong(b, dir);

    public static float HalfAlong(Bounds b, Vector3 dir)
    {
        Vector3 e = b.extents;
        return Mathf.Abs(e.x * dir.x) + Mathf.Abs(e.y * dir.y) + Mathf.Abs(e.z * dir.z);
    }

    /// <summary>Two orthonormal vectors spanning the floor plane perpendicular to <paramref name="up"/>.</summary>
    public static void PlaneAxes(Vector3 up, out Vector3 right, out Vector3 forward)
    {
        right = Mathf.Abs(Vector3.Dot(up, Vector3.right)) > 0.9f ? Vector3.up : Vector3.right;
        forward = Vector3.Cross(right, up).normalized;
        right = Vector3.Cross(up, forward).normalized;
    }

    /// <summary>Moves <paramref name="point"/> along <paramref name="up"/> so its height equals <paramref name="height"/>.</summary>
    public static Vector3 WithHeight(Vector3 point, Vector3 up, float height)
    {
        return point + up * (height - Vector3.Dot(point, up));
    }

    /// <summary>
    /// Surface point and planar half size of a floor tile. BoundsTop uses the top of the tile's active renderers
    /// (ignoring population content, legacy spawned content and portals under it); without renderers, or with
    /// TransformPosition, the transform position is used.
    /// </summary>
    public static void GetSurface(Transform tile, Vector3 up, LevelPopulationSurface mode, float fallbackFootprint,
        out Vector3 point, out float footprint)
    {
        point = tile.position;
        footprint = Mathf.Max(0f, fallbackFootprint);
        if (mode == LevelPopulationSurface.TransformPosition) return;
        if (!TryGetRendererBounds(tile, true, out Bounds b)) return;

        Vector3 center = b.center;
        point = WithHeight(center, up, MaxAlong(b, up));
        PlaneAxes(up, out Vector3 right, out Vector3 forward);
        float half = Mathf.Min(HalfAlong(b, right), HalfAlong(b, forward));
        if (half > 0.0001f) footprint = half;
    }

    /// <summary>
    /// Combined bounds of enabled renderers under <paramref name="root"/> (particles/trails ignored). When
    /// <paramref name="skipForeignContent"/> is true, renderers below a child that carries a
    /// <see cref="LevelPopulationMarker"/> or a TeleportPlayer are ignored.
    /// </summary>
    public static bool TryGetRendererBounds(Transform root, bool skipForeignContent, out Bounds bounds)
    {
        bounds = default;
        if (root == null) return false;
        bool any = false;
        s_renderers.Clear();
        root.GetComponentsInChildren(false, s_renderers);
        foreach (Renderer r in s_renderers)
        {
            if (r == null || !r.enabled) continue;
            if (r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer) continue;
            if (skipForeignContent && IsUnderForeignContent(r.transform, root)) continue;
            Bounds rb = r.bounds;
            if (!any) { bounds = rb; any = true; }
            else bounds.Encapsulate(rb);
        }
        s_renderers.Clear();
        return any;
    }

    /// <summary>Combined bounds of enabled, non-trigger 3D and 2D colliders under <paramref name="root"/>.</summary>
    public static bool TryGetColliderBounds(Transform root, out Bounds bounds)
    {
        bounds = default;
        if (root == null) return false;
        bool any = false;
        s_colliders.Clear();
        root.GetComponentsInChildren(false, s_colliders);
        foreach (Collider c in s_colliders)
        {
            if (c == null || !c.enabled || c.isTrigger) continue;
            if (!any) { bounds = c.bounds; any = true; }
            else bounds.Encapsulate(c.bounds);
        }
        s_colliders.Clear();
        s_colliders2D.Clear();
        root.GetComponentsInChildren(false, s_colliders2D);
        foreach (Collider2D c in s_colliders2D)
        {
            if (c == null || !c.enabled || c.isTrigger) continue;
            if (!any) { bounds = c.bounds; any = true; }
            else bounds.Encapsulate(c.bounds);
        }
        s_colliders2D.Clear();
        return any;
    }

    static readonly List<MeshFilter> s_meshFilters = new List<MeshFilter>();
    static readonly List<SkinnedMeshRenderer> s_skinned = new List<SkinnedMeshRenderer>();
    static readonly List<SpriteRenderer> s_sprites = new List<SpriteRenderer>();

    /// <summary>
    /// World bounds computed from authored data (mesh / sprite bounds, then primitive collider shapes), so it also works
    /// on objects that are still inactive (Renderer.bounds is empty there). Objects disabled themselves (activeSelf
    /// false, relative to <paramref name="root"/>) and disabled renderers are ignored.
    /// </summary>
    public static bool TryGetAuthoredBounds(Transform root, out Bounds bounds)
    {
        bounds = default;
        if (root == null) return false;
        bool any = false;

        s_meshFilters.Clear();
        root.GetComponentsInChildren(true, s_meshFilters);
        foreach (MeshFilter mf in s_meshFilters)
        {
            if (mf == null || mf.sharedMesh == null || !ActiveRelativeTo(mf.transform, root)) continue;
            MeshRenderer mr = mf.GetComponent<MeshRenderer>();
            if (mr == null || !mr.enabled) continue;
            Encapsulate(ref bounds, ref any, mf.sharedMesh.bounds, mf.transform.localToWorldMatrix);
        }
        s_meshFilters.Clear();

        s_skinned.Clear();
        root.GetComponentsInChildren(true, s_skinned);
        foreach (SkinnedMeshRenderer sk in s_skinned)
        {
            if (sk == null || !sk.enabled || !ActiveRelativeTo(sk.transform, root)) continue;
            Transform space = sk.rootBone != null ? sk.rootBone : sk.transform;
            Encapsulate(ref bounds, ref any, sk.localBounds, space.localToWorldMatrix);
        }
        s_skinned.Clear();

        s_sprites.Clear();
        root.GetComponentsInChildren(true, s_sprites);
        foreach (SpriteRenderer sr in s_sprites)
        {
            if (sr == null || sr.sprite == null || !sr.enabled || !ActiveRelativeTo(sr.transform, root)) continue;
            Encapsulate(ref bounds, ref any, sr.sprite.bounds, sr.transform.localToWorldMatrix);
        }
        s_sprites.Clear();

        if (any) return true;

        // No visuals: fall back to primitive colliders (non-trigger).
        s_colliders.Clear();
        root.GetComponentsInChildren(true, s_colliders);
        foreach (Collider c in s_colliders)
        {
            if (c == null || !c.enabled || c.isTrigger || !ActiveRelativeTo(c.transform, root)) continue;
            Matrix4x4 m = c.transform.localToWorldMatrix;
            switch (c)
            {
                case BoxCollider b: Encapsulate(ref bounds, ref any, new Bounds(b.center, b.size), m); break;
                case SphereCollider s: Encapsulate(ref bounds, ref any, new Bounds(s.center, Vector3.one * (2f * s.radius)), m); break;
                case CapsuleCollider cap:
                {
                    Vector3 size = Vector3.one * (2f * cap.radius);
                    size[Mathf.Clamp(cap.direction, 0, 2)] = Mathf.Max(cap.height, 2f * cap.radius);
                    Encapsulate(ref bounds, ref any, new Bounds(cap.center, size), m);
                    break;
                }
                case CharacterController cc:
                    Encapsulate(ref bounds, ref any, new Bounds(cc.center, new Vector3(2f * cc.radius, Mathf.Max(cc.height, 2f * cc.radius), 2f * cc.radius)), m);
                    break;
            }
        }
        s_colliders.Clear();

        s_colliders2D.Clear();
        root.GetComponentsInChildren(true, s_colliders2D);
        foreach (Collider2D c in s_colliders2D)
        {
            if (c == null || !c.enabled || c.isTrigger || !ActiveRelativeTo(c.transform, root)) continue;
            Matrix4x4 m = c.transform.localToWorldMatrix;
            switch (c)
            {
                case BoxCollider2D b: Encapsulate(ref bounds, ref any, new Bounds(b.offset, new Vector3(b.size.x, b.size.y, 0f)), m); break;
                case CircleCollider2D ci: Encapsulate(ref bounds, ref any, new Bounds(ci.offset, new Vector3(2f * ci.radius, 2f * ci.radius, 0f)), m); break;
                case CapsuleCollider2D cp: Encapsulate(ref bounds, ref any, new Bounds(cp.offset, new Vector3(cp.size.x, cp.size.y, 0f)), m); break;
            }
        }
        s_colliders2D.Clear();
        return any;
    }

    static bool ActiveRelativeTo(Transform t, Transform root)
    {
        while (t != null)
        {
            if (!t.gameObject.activeSelf) return false;
            if (t == root) return true;
            t = t.parent;
        }
        return true;
    }

    static void Encapsulate(ref Bounds bounds, ref bool any, Bounds local, Matrix4x4 m)
    {
        Vector3 c = local.center, e = local.extents;
        for (int i = 0; i < 8; i++)
        {
            Vector3 corner = c + new Vector3((i & 1) == 0 ? -e.x : e.x, (i & 2) == 0 ? -e.y : e.y, (i & 4) == 0 ? -e.z : e.z);
            Vector3 w = m.MultiplyPoint3x4(corner);
            if (!any) { bounds = new Bounds(w, Vector3.zero); any = true; }
            else bounds.Encapsulate(w);
        }
    }

    static bool IsUnderForeignContent(Transform t, Transform root)
    {
        while (t != null && t != root)
        {
            if (t.GetComponent<LevelPopulationMarker>() != null) return true;
            if (t.GetComponent<TeleportPlayer>() != null) return true;
            t = t.parent;
        }
        return false;
    }
}
